using System;
using System.Collections.Generic;

namespace Wav2Sid65
{
    // One local spectrum per 20 ms. Each MIDI key has its own independent timeline.
    public static class PolyPitch
    {
        const int Low = 33, High = 93, Voices = 6;
        const double Hop = 0.020;
        const int MinimumFrames = 5;

        struct Peak
        {
            public int Key;
            public double Hz, Level;
        }

        sealed class Spectrum
        {
            const int Size = 4096;
            readonly double[] real = new double[Size], imag = new double[Size];
            readonly double[] cos = new double[Size/2], sin = new double[Size/2];
            readonly double[] power = new double[Size/2];
            readonly int[] reversed = new int[Size];
            readonly double[] window;
            readonly double binHz;

            public Spectrum(double rate)
            {
                binHz = rate / Size;
                int width = (int)Math.Round(rate * 0.18);
                window = new double[width];
                for (int i = 0; i < width; i++)
                    window[i] = 2.0 * (1 - Math.Cos(2*Math.PI*i/width)) / width;
                for (int i = 0; i < Size/2; i++)
                {
                    cos[i] = Math.Cos(2*Math.PI*i/Size);
                    sin[i] = -Math.Sin(2*Math.PI*i/Size);
                }
                for (int i = 1; i < Size; i++)
                    reversed[i] = (reversed[i/2] >> 1) | ((i & 1) * (Size/2));
            }

            void Transform()
            {
                for (int half = 1; half < Size; half *= 2)
                {
                    int stride = Size / (half * 2);
                    for (int block = 0; block < Size; block += 2 * half)
                        for (int j = 0; j < half; j++)
                        {
                            int a = block + j, b = a + half, k = j * stride;
                            double x = cos[k]*real[b] - sin[k]*imag[b];
                            double y = sin[k]*real[b] + cos[k]*imag[b];
                            real[b] = real[a] - x;
                            imag[b] = imag[a] - y;
                            real[a] += x;
                            imag[a] += y;
                        }
                }
            }

            public List<Peak> Measure(Wave wave, int center)
            {
                var peaks = new List<Peak>();
                int start = center - window.Length/2;
                Array.Clear(real, 0, Size);
                Array.Clear(imag, 0, Size);
                // Pack mid and side in one complex FFT. Averaging power at +k
                // and -k cancels cross terms and preserves out-of-phase voices.
                for (int i = Math.Max(0, -start); i < window.Length && start+i < wave.Samples.Length; i++)
                {
                    int k = reversed[i];
                    real[k] = wave.Samples[start+i] * window[i];
                    if (wave.Side != null) imag[k] = wave.Side[start+i] * window[i];
                }
                Transform();
                int first = (int)(53/binHz), last = (int)Math.Ceiling(1810/binHz);
                double strongest = 0, sum = 0;
                for (int k = first-1; k <= last+1; k++)
                {
                    int mirror = Size - k;
                    power[k] = (real[k]*real[k] + imag[k]*imag[k] +
                                real[mirror]*real[mirror] + imag[mirror]*imag[mirror]) * 0.5;
                    sum += power[k];
                    strongest = Math.Max(strongest, power[k]);
                }
                // Exclude the strongest lines from the background estimate so a
                // loud note does not raise the threshold above a softer neighbour.
                int bins = last-first+3;
                if (strongest < 12 * sum / bins || strongest < 1e-6) return peaks;
                double background = 0;
                for (int k = first-1; k <= last+1; k++)
                    background += Math.Min(power[k], strongest * 0.008);
                double floor = Math.Max(1e-6, Math.Max(strongest * 0.01, 12 * background / bins));
                for (int k = first; k <= last; k++)
                {
                    if (power[k] < floor || power[k] <= power[k-1] || power[k] < power[k+1]) continue;
                    double a = Math.Log(power[k-1] + 1e-30), b = Math.Log(power[k]), c = Math.Log(power[k+1] + 1e-30);
                    double offset = 0.5 * (a-c) / (a-2*b+c);
                    double hz = (k + offset) * binHz;
                    int key = (int)Math.Round(69 + 12*Math.Log(hz/440, 2));
                    if (key < Low || key > High) continue;
                    double level = Math.Sqrt(power[k]);
                    bool harmonic = false;
                    foreach (Peak lower in peaks)
                    {
                        int n = (int)Math.Round(hz / lower.Hz);
                        if (n >= 2 && level < lower.Level * 0.72 &&
                            Math.Abs(hz - n*lower.Hz) < Math.Max(1.6, hz * 0.007))
                        {
                            harmonic = true;
                            break;
                        }
                    }
                    if (!harmonic) peaks.Add(new Peak { Key = key, Hz = hz, Level = level });
                }
                peaks.Sort((a,b) => b.Level.CompareTo(a.Level));
                return peaks;
            }
        }

        public static List<Note> Detect(Wave wave)
        {
            var spectrum = new Spectrum(wave.AnalysisRate);
            int count = (int)Math.Ceiling(wave.Seconds / Hop);
            var lines = new Peak[High-Low+1][];
            for (int i = 0; i < count; i++)
            {
                int center = (int)Math.Round((i+0.5)*Hop*wave.AnalysisRate);
                int active = 0;
                foreach (Peak peak in spectrum.Measure(wave, center))
                {
                    int index = peak.Key - Low;
                    if (lines[index] == null) lines[index] = new Peak[count];
                    if (lines[index][i].Level > 0) continue;
                    lines[index][i] = peak;
                    if (++active == Voices) break;
                }
            }
            var notes = new List<Note>();
            foreach (Peak[] line in lines)
                if (line != null) Segment(line, wave.Seconds, notes);
            notes.Sort((a,b) => a.Start == b.Start ? a.Midi.CompareTo(b.Midi) : a.Start.CompareTo(b.Start));
            return notes;
        }

        static void Segment(Peak[] line, double seconds, List<Note> notes)
        {
            // Suppress spectral bleed into rests near note edges, but follow slow decays.
            var present = new bool[line.Length];
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i].Level == 0) continue;
                double local = line[i].Level;
                for (int j = Math.Max(0,i-3); j <= Math.Min(line.Length-1,i+3); j++)
                    local = Math.Max(local, line[j].Level);
                present[i] = line[i].Level >= 0.49 * local;
            }
            var values = new List<double>();
            for (int i = 0; i < line.Length;)
            {
                if (!present[i]) { i++; continue; }
                int start = i;
                double peak = 0;
                values.Clear();
                while (i < line.Length && present[i])
                {
                    values.Add(line[i].Hz);
                    peak = Math.Max(peak, line[i].Level);
                    i++;
                }
                if (values.Count < MinimumFrames || seconds - start*Hop < MinimumFrames*Hop - 1e-9) continue;
                values.Sort();
                int n = values.Count;
                notes.Add(new Note {
                    Midi = line[start].Key, Start = start*Hop, End = Math.Min(i*Hop, seconds),
                    Hz = (values[n/2] + values[(n-1)/2]) * 0.5,
                    LevelDb = 20 * Math.Log10(peak)
                });
            }
        }
    }
}
