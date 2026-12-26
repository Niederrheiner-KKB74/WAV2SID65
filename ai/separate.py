"""Local Hybrid Demucs worker. No audio is sent to the model provider."""
import os
import sys
import tempfile
import wave
from contextlib import ExitStack
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / ".ki" / "torch"
RATE = 44100
SOURCES = ("vocals", "bass", "drums", "other")
WINDOW = 8 * RATE
OVERLAP = RATE


def load_model():
    os.environ["TORCH_HOME"] = str(CACHE)
    import torch
    from torchaudio.pipelines import HDEMUCS_HIGH_MUSDB_PLUS as bundle

    torch.set_num_threads(max(1, min(8, (os.cpu_count() or 2) - 1)))
    model = bundle.get_model().eval()
    if bundle.sample_rate != RATE or set(model.sources) != set(SOURCES):
        raise RuntimeError("Unerwartete Demucs-Modellversion.")
    order = [model.sources.index(name) for name in SOURCES]

    @torch.inference_mode()
    def predict(audio):
        # Input [time, stereo], output [source, time, stereo].
        x = torch.from_numpy(np.ascontiguousarray(audio.T))
        ref = x.mean(dim=0)
        mean = ref.mean()
        scale = max(ref.std().item(), 0.1 * x.std().item(), 1e-6)
        result = model(((x - mean) / scale).unsqueeze(0))[0]
        return (result[order].transpose(1, 2) * scale).numpy()

    return predict


def frames(source):
    """Resample once, with one continuous filter state across block boundaries."""
    import soxr

    converter = None
    if source.samplerate != RATE:
        converter = soxr.ResampleStream(source.samplerate, RATE, 2, dtype="float32")
    while source.tell() < len(source):
        data = source.read(source.samplerate, dtype="float32", always_2d=True)
        if not len(data) or not np.isfinite(data).all():
            raise ValueError("Unvollständige oder ungültige WAV-Daten.")
        if data.shape[1] == 1:
            data = np.repeat(data, 2, axis=1)
        if converter is not None:
            data = converter.resample_chunk(data, last=source.tell() == len(source))
        yield data


def chunks(blocks, predict, window=WINDOW, overlap=OVERLAP):
    """Crossfade adjacent predictions without duplicating or losing samples."""
    buf = np.empty((0, 2), dtype=np.float32)
    tail = None
    fade = np.linspace(0, 1, overlap, dtype=np.float32)[None, :, None]

    def render(data):
        size = len(data)
        if size < window:
            data = np.pad(data, ((0, window - size), (0, 0)))
        if np.max(np.abs(data)) < 1e-7:
            output = np.zeros((4, size, 2), dtype=np.float32)
        else:
            output = predict(data)[:, :size]
        if output.shape != (4, size, 2) or not np.isfinite(output).all():
            raise RuntimeError("Ungültige Modellausgabe.")
        if tail is not None:
            output[:, :overlap] = tail * (1 - fade) + output[:, :overlap] * fade
        return output

    for block in blocks:
        buf = np.concatenate((buf, block))
        # One sample of lookahead prevents an overlap-only final inference.
        while len(buf) > window:
            output = render(buf[:window])
            tail = output[:, -overlap:].copy()
            yield output[:, :-overlap]
            buf = buf[window - overlap:]
    if len(buf):
        yield render(buf)


def write_tracks(directory, outputs, total):
    written = 0
    with ExitStack() as stack:
        tracks = []
        for name in SOURCES:
            raw = stack.enter_context((directory / (name + ".wav")).open("xb"))
            track = stack.enter_context(wave.open(raw, "wb"))
            track.setparams((2, 2, RATE, 0, "NONE", "not compressed"))
            tracks.append(track)
        for group in outputs:
            for track, data in zip(tracks, group, strict=True):
                pcm = np.rint(np.clip(data * 32768, -32768, 32767)).astype("<i2")
                track.writeframesraw(pcm.tobytes())
            written += group.shape[1]
            print("PROGRESS", min(99, 100 * written // total), flush=True)
    if not written or abs(written - total) > 1:
        raise ValueError("Die Spurlänge stimmt nicht mit der Aufnahme überein.")


def separate(path, directory, predict):
    import soundfile as sf

    with sf.SoundFile(path) as source:
        if source.format not in ("WAV", "WAVEX") or source.channels not in (1, 2):
            raise ValueError("Bitte eine Mono- oder Stereo-WAV-Datei wählen.")
        if not 8000 <= source.samplerate <= 192000 or not 0 < len(source) <= 1800 * source.samplerate:
            raise ValueError("Erwartet werden 8 bis 192 kHz und maximal 30 Minuten.")
        total = max(1, round(len(source) * RATE / source.samplerate))
        write_tracks(directory, chunks(frames(source), predict), total)


def self_test(predict):
    # Exercise non-native rate, mono expansion, real model, and all four WAVs.
    with tempfile.TemporaryDirectory() as temp:
        dest = Path(temp)
        path = dest / "test.wav"
        with wave.open(str(path), "wb") as track:
            track.setparams((1, 2, 48000, 0, "NONE", "not compressed"))
            t = np.arange(48000) / 48000
            track.writeframes((8000 * np.sin(2 * np.pi * 110 * t)).astype("<i2").tobytes())
        separate(path, dest, predict)
        peak = 0
        for name in SOURCES:
            with wave.open(str(dest / (name + ".wav")), "rb") as track:
                if track.getnchannels() != 2 or track.getframerate() != RATE or track.getnframes() != RATE:
                    raise RuntimeError("Selbsttest: Falsches WAV-Format.")
                peak = max(peak, np.max(np.abs(np.frombuffer(track.readframes(RATE), "<i2").astype(int))))
        if peak < 10:
            raise RuntimeError("Selbsttest: Keine Signale in den Ausgabespuren.")
    print("Hybrid Demucs: Modelltest erfolgreich.")


def main():
    if sys.argv[1:] == ["--check"]:
        self_test(load_model())
    elif len(sys.argv) == 3:
        source, target = map(Path, sys.argv[1:])
        if target.exists():
            raise FileExistsError("Ziel existiert bereits.")
        predict = load_model()
        def cancellable(data):
            if Path(str(target) + ".stop").exists():
                raise InterruptedError("Abgebrochen.")
            return predict(data)

        # The C# caller publishes only a completed set of four files.
        target.mkdir()
        separate(source, target, cancellable)
        print("PROGRESS 100", flush=True)
    else:
        raise ValueError("separate.py Aufnahme.wav NeuerOrdner")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"Demucs: {exc}", file=sys.stderr)
        sys.exit(1)
