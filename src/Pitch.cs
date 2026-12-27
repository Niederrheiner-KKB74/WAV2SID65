using System;
using System.Collections.Generic;

namespace Wav2Sid65
{
    public sealed class Note
    {
        static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        public int Midi { get; set; }
        public string Name { get { return Names[Midi % 12] + (Midi / 12 - 1); } }
        public double Start { get; set; }
        public double End { get; set; }
        public double Duration { get { return End - Start; } }
        public double Hz { get; set; }
        public double Cents { get { return Hz > 0 ? 1200 * Math.Log(Hz / 440, 2) - 100 * (Midi - 69) : 0; } }
        public double Periodicity { get; set; }
        public double LevelDb { get; set; }
        // Channel and velocity are assigned only for a multi-track arrangement.
        public int Channel { get; set; }
        public int Velocity { get; set; }
        public string Track { get { return Wav2Sid65.Midi.TrackName(Channel); } }
        public string DisplayName
        {
            get
            {
                if (Channel != 10) return Name;
                switch (Midi)
                {
                    case 36: return "Kick";
                    case 38: return "Snare";
                    case 42: return "Hi-Hat";
                    default: return "Drum " + Midi;
                }
            }
        }
    }

    public static class Pitch
    {
        const double Hop = 0.010;
        const int MinimumFrames = 6;
        const int MaxGap = 2;

        struct Frame
        {
            public double Hz, Quality;
            public int Key;
        }

        // YIN difference function. Center each pair of windows on the requested time
        // so that different candidate periods refer to the same part of the recording.
        static Frame Estimate(float[] signal, int center, double rate, int width, double[] diff)
        {
            int maxLag = diff.Length - 2;
            int first = Math.Max(2, (int)Math.Floor(rate / 1800));
            int begin = center - width / 2;
            double sum = 0, power = 0;
            for (int i = begin; i < begin + width; i++)
            {
                double x = signal[i];
                sum += x;
                power += x * x;
            }
            // AC RMS gate at -60 dBFS also rejects a constant DC offset.
            if (power - sum * sum / width < width * 1e-6) return new Frame();

            double cumulative = 0, best = 1, previous = 1, before = 1;
            int lag = 0;
            for (int t = 1; t <= maxLag + 1; t++)
            {
                double d = 0;
                int left = begin - t / 2;
                for (int i = left; i < left + width; i++)
                {
                    double delta = signal[i] - signal[i + t];
                    d += delta * delta;
                }
                diff[t] = d;
                cumulative += d;
                double normalized = cumulative > 0 ? t * d / cumulative : 1;
                if (t > first && previous < before && normalized >= previous)
                {
                    // A treble note at a low sample rate can have its true minimum
                    // halfway between two lags. Evaluate the fitted dip before
                    // accepting a later minimum at twice the period.
                    double slope = normalized - before;
                    double dip = previous - slope * slope / (8 * (before + normalized - 2*previous));
                    if (dip < 0.15)
                    {
                        lag = t - 1;
                        best = Math.Max(0, dip);
                        break;
                    }
                }
                if (t >= first && t <= maxLag && normalized < best)
                {
                    best = normalized;
                    lag = t;
                }
                before = previous;
                previous = normalized;
            }
            if (lag == 0 || best > 0.30) return new Frame();
            // Refine the period below one sample using the raw local minimum.
            double a = diff[lag - 1], b = diff[lag], c = diff[lag + 1];
            double curvature = a - 2 * b + c;
            double offset = curvature > 0 ? 0.5 * (a - c) / curvature : 0;
            double hz = rate / (lag + Math.Max(-0.5, Math.Min(0.5, offset)));
            if (hz < 54 || hz > 1800) return new Frame();
            int key = (int)Math.Round(69 + 12 * Math.Log(hz / 440, 2));
            return new Frame { Hz = hz, Key = key, Quality = 1 - best };
        }

        public static List<Note> Detect(Wave wave)
        {
            double rate = wave.AnalysisRate;
            int width = (int)Math.Round(0.024 * rate);
            var diff = new double[(int)Math.Ceiling(rate / 54) + 2];
            int margin = (width + diff.Length) / 2 + 2;
            var frames = new Frame[(int)Math.Ceiling(wave.Seconds / Hop)];
            if (wave.Samples.Length < 2 * margin) return new List<Note>();
            for (int i = 0; i < frames.Length; i++)
            {
                int center = (int)Math.Round((i + 0.5) * Hop * rate);
                center = Math.Max(margin, Math.Min(wave.Samples.Length - margin, center));
                frames[i] = Estimate(wave.Samples, center, rate, width, diff);
            }
            return Segment(frames, wave);
        }

        // AC power, measured only around a gap where the same key returns.
        // Subtracting the mean keeps a small DC offset from hiding a pause.
        static double Power(Wave wave, double from, double to)
        {
            double step = Hop * wave.AnalysisRate;
            int first = Math.Max(0, (int)Math.Round(from * step));
            int last = Math.Min(wave.Samples.Length, (int)Math.Round(to * step));
            int count = last - first;
            if (count <= 0) return 0;
            double sum = 0, power = 0;
            for (int i = first; i < last; i++)
            {
                double x = wave.Samples[i];
                sum += x;
                power += x * x;
            }
            return Math.Max(0, (power - sum * sum / count) / count);
        }

        static bool NewAttack(Wave wave, int end, int next)
        {
            // Check half-hop offsets to catch pauses between grid points.
            for (double t = end; t <= next + 1; t += 0.5)
            {
                double after = Power(wave, t, t+3);
                // Look for a 15 ms core of silence, 20 dB below both tones.
                double pause = Math.Max(1e-8, Power(wave, t-1.5, t));
                if (after >= 100 * pause && Power(wave, t-4.5, t-1.5) >= 100 * pause)
                    return true;
                // A decaying note can be struck again before it goes silent.
                // Require both a 6 dB decay and a 12 dB rebound.
                double valley = Math.Max(1e-8, Power(wave, t-3, t));
                if (after >= 16 * valley && Power(wave, t-10, t-5) >= 4 * valley)
                    return true;
            }
            return false;
        }

        // A dominant second harmonic can briefly win over the fundamental.
        // Require 30 ms of the same stable pitch on both sides of the octave.
        static bool ShortOctave(Frame[] frames, int end, int next, int key)
        {
            const int flank = 3;
            if (end < flank || next + flank > frames.Length) return false;
            for (int j = 0; j < flank; j++)
                if (frames[end-1-j].Key != key || frames[next+j].Key != key) return false;
            for (int j = end; j < next; j++)
                if (frames[j].Key != key + 12) return false;
            return true;
        }

        static List<Note> Segment(Frame[] frames, Wave wave)
        {
            double duration = wave.Seconds;
            var notes = new List<Note>();
            var frequencies = new List<double>();
            for (int start = 0; start < frames.Length;)
            {
                int key = frames[start].Key;
                if (key == 0) { start++; continue; }
                frequencies.Clear();
                double quality = 0;
                int end = start;
                // Never bridge an excursion long enough to form its own note.
                for (int j = start; j < frames.Length && j - end < MinimumFrames; j++)
                {
                    if (frames[j].Key != key) continue;
                    if (j - end > MaxGap && !ShortOctave(frames, end, j, key)) break;
                    if (j > end && NewAttack(wave, end, j)) break;
                    end = j + 1;
                    frequencies.Add(frames[j].Hz);
                    quality += frames[j].Quality;
                }
                if (frequencies.Count >= MinimumFrames && duration - start * Hop >= MinimumFrames * Hop - 1e-9)
                {
                    frequencies.Sort();
                    int n = frequencies.Count;
                    notes.Add(new Note {
                        Midi = key, Start = start * Hop, End = Math.Min(end * Hop, duration),
                        Hz = (frequencies[(n-1)/2] + frequencies[n/2]) / 2,
                        Periodicity = quality / (end - start)
                    });
                }
                start = end;
            }
            return notes;
        }
    }
}
