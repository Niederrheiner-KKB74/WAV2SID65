"""Streaming/format tests use known predictions. Real inference runs in --check."""
import sys
import tempfile
import unittest
import wave
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "ai"))
import separate as s


def known(x):
    return np.stack([x * gain for gain in (0.25, 0.5, 0.125, 0.125)])


class StreamingTests(unittest.TestCase):
    def test_overlap_lengths_and_channels(self):
        for size in (1, 7, 8, 63, 64, 65, 120, 121, 177, 655):
            with self.subTest(size=size):
                x = np.random.default_rng(42).uniform(-1, 1, (size, 2)).astype("float32")
                blocks = [x[i:i+17] for i in range(0, size, 17)]
                y = np.concatenate(list(s.chunks(blocks, known, 64, 8)), axis=1)
                np.testing.assert_allclose(y, known(x), atol=1e-6)

    def test_crossfade(self):
        calls = iter((1, 2))
        def prediction(x):
            return np.full((4, len(x), 2), next(calls), dtype="float32")
        result = np.concatenate(list(s.chunks([np.ones((20, 2))], prediction, 16, 4)), axis=1)
        np.testing.assert_allclose(result[0, 12:16, 0], np.linspace(1, 2, 4))

    def test_silence(self):
        data = np.zeros((121, 2), dtype="float32")
        result = list(s.chunks([data], lambda _: self.fail("Inference on silence"), 64, 8))
        self.assertFalse(np.any(np.concatenate(result, axis=1)))

    def test_bad_output(self):
        for invalid in (np.zeros((3, 64, 2)), np.full((4, 64, 2), np.nan)):
            with self.assertRaises(RuntimeError):
                list(s.chunks([np.ones((64, 2))], lambda _: invalid, 64, 8))

    def test_export(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            data = np.tile([0.75, -0.5], (311, 1)).astype("float32")
            s.write_tracks(out, s.chunks([data], known, 64, 8), len(data))
            for name, gain in zip(s.SOURCES, [0.25, 0.5, 0.125, 0.125]):
                with wave.open(str(out / (name + ".wav")), "rb") as track:
                    self.assertEqual(track.getparams()[:4], (2, 2, 44100, len(data)))
                    samples = np.frombuffer(track.readframes(len(data)), "<i2").reshape(-1, 2)
                    np.testing.assert_array_equal(samples, data * gain * 32768)
            with self.assertRaises(FileExistsError):
                s.write_tracks(out, [known(data)], len(data))


if __name__ == "__main__":
    unittest.main()
