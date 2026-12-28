"""Windows integration check with overlapping calibration signals, no recordings."""
import csv
from pathlib import Path
import subprocess
import tempfile

import numpy as np
import soundfile as sf

ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / "bin" / "WAV2SID65-CLI.exe"


def calibration(path):
    rate = 48000
    t = np.arange(9 * rate) / rate
    rng = np.random.default_rng(42)
    # Continuous low reference, a higher line and independent noise bursts.
    bass = 0.22 * np.sin(2 * np.pi * 110 * t)
    high = 0.10 * np.sin(2 * np.pi * 660 * t)
    noise = rng.uniform(-0.3, 0.3, size=t.size) * np.exp(-35 * (t % 0.43))
    sf.write(path, np.column_stack((bass + high + noise, bass + high*0.4 + noise)), rate)


def main():
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "Test ü.wav"
        calibration(path)
        subprocess.run([CLI, "--separate", path], check=True)
        stems = path.with_suffix(".spuren")
        for name in ("bass", "drums", "vocals", "other"):
            data, rate = sf.read(stems / (name + ".wav"))
            assert rate == 44100 and data.shape == (9*rate, 2), name
            assert np.isfinite(data).all(), name
            signal = data.mean(axis=1)
            freq = np.fft.rfftfreq(len(signal), 1 / rate)
            amplitude = np.abs(np.fft.rfft(signal)) * 2 / len(signal)
            low = amplitude[np.argmin(abs(freq-110))]
            high = amplitude[np.argmin(abs(freq-660))]
            print(f"{name}: 110 Hz = {low:.5f}, 660 Hz = {high:.5f}")
            if name == "bass":
                assert low > 0.01 and low > high, "Low reference lost"
                # A continuous reference should remain audible across the join.
                rms = np.sqrt(np.mean(signal.reshape(-1, 4410)**2, axis=1))
                assert rms[70:80].min() > 0.1 * np.median(rms), "Dropout in overlap"
        midi = Path(tmp) / "test.mid"
        subprocess.run([CLI, stems / "bass.wav", midi], check=True)
        assert midi.read_bytes().startswith(b"MThd") and midi.stat().st_size > 40
        multi = Path(tmp) / "all.mid"
        subprocess.run([CLI, "--multi", path, multi], check=True)
        data = multi.read_bytes()
        assert data[:14] == bytes.fromhex("4D546864 00000006 0001 0005 01E0")
        for name in (b"Gesang", b"Bass", b"Begleitung", b"Schlagzeug"):
            assert name in data, name
        # Compare full events, including timing and velocity, through both
        # paths for resolving stems. Only channel 3 is eligible for cleanup.
        versions = []
        for mode, source in [("--multi-raw", stems), ("--multi", path)]:
            target = Path(tmp) / (mode + ".csv")
            subprocess.run([CLI, mode, source, target], check=True)
            with target.open(encoding="utf-8-sig", newline="") as stream:
                rows = list(csv.DictReader(stream, delimiter=";"))
            assert {"2", "3", "10"} <= {row["Kanal"] for row in rows}
            versions.append([row for row in rows if row["Kanal"] != "3"])
        assert versions[0] == versions[1], "Changes outside the accompaniment"


if __name__ == "__main__":
    main()
