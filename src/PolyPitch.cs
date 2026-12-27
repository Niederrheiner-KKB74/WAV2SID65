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
            public int Key, Parent;
            public double Hz, Level;
            public float Pan, Side;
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
                // Inspect a further 3 dB below the normal relative threshold only
                // for a quiet fundamental supported by several strong partials.
                double floor = Math.Max(1e-6, Math.Max(strongest * 0.005, 12 * background / bins));
                for (int k = first; k <= last; k++)
                {
                    if (power[k] < floor || power[k] <= power[k-1] || power[k] < power[k+1]) continue;
                    double a = Math.Log(power[k-1] + 1e-30), b = Math.Log(power[k]), c = Math.Log(power[k+1] + 1e-30);
                    double offset = 0.5 * (a-c) / (a-2*b+c);
                    double hz = (k + offset) * binHz;
                    int key = (int)Math.Round(69 + 12*Math.Log(hz/440, 2));
                    if (key < Low || key > High) continue;
                    var peak = new Peak { Key = key, Hz = hz, Level = Math.Sqrt(power[k]) };
                    if (wave.Side != null)
                    {
                        // Recover M and S from the packed transform. Different stereo
                        // placement is evidence for two independent instruments.
                        int mirror = Size - k;
                        double mr = (real[k]+real[mirror])/2, mi = (imag[k]-imag[mirror])/2;
                        double sr = (imag[k]+imag[mirror])/2, si = (real[mirror]-real[k])/2;
                        peak.Pan = (float)(2*(mr*sr+mi*si)/power[k]);
                        peak.Side = (float)((sr*sr+si*si)/power[k]);
                    }
                    peaks.Add(peak);
                }
                MarkHarmonics(peaks, Math.Sqrt(strongest)*0.1);
                return peaks;
            }
        }

        static int Partial(Peak root, Peak upper)
        {
            int n = (int)Math.Round(upper.Hz / root.Hz);
            // Allow low-frequency interpolation error, but never let it grow
            // unchecked for distant harmonics. Reject unrelated stereo sources.
            double tolerance = Math.Max(Math.Min(n, 5) * 0.9, upper.Hz * 0.008);
            if (n < 2 || Math.Abs(upper.Hz - n*root.Hz) > tolerance) return 0;
            if (Math.Abs(upper.Pan-root.Pan) > 1.1 || Math.Abs(upper.Side-root.Side) > 0.35) return 0;
            return n;
        }

        // Peaks are still ordered by frequency. A loud octave alone is ambiguous.
        // A series with both even and odd partials above a weaker fundamental
        // is much stronger evidence. Leave balanced octave chords intact.
        static void MarkHarmonics(List<Peak> peaks, double threshold)
        {
            for (int i = 0; i < peaks.Count; i++)
            {
                Peak root = peaks[i];
                if (root.Parent != 0) continue;
                bool even = false, odd = false;
                double loudest = 0;
                for (int j = i+1; j < peaks.Count; j++)
                {
                    int n = Partial(root, peaks[j]);
                    if (n == 0 || n > 6 || peaks[j].Level < threshold) continue;
                    if (n % 2 == 0) even = true; else odd = true;
                    if (n <= 3) loudest = Math.Max(loudest, peaks[j].Level);
                }
                bool series = even && odd && loudest > 1.25 * root.Level;
                if (root.Level < threshold && !series)
                {
                    peaks.RemoveAt(i--);
                    continue;
                }
                for (int j = i+1; j < peaks.Count; j++)
                {
                    Peak p = peaks[j];
                    int n = Partial(root, p);
                    if (p.Parent != 0 || n == 0 || p.Level < threshold) continue;
                    // A mixed partial may support a series while also carrying
                    // a second instrument. Preserve it when its width diverges.
                    if (Math.Abs(p.Side-root.Side) > 0.15) continue;
                    // A prominent high line can be a separate voice above the series.
                    if (n >= 4 && p.Level > 1.1*loudest && p.Level > root.Level) continue;
                    if (p.Level < root.Level * 0.72 || (series && n <= 6))
                    {
                        p.Parent = root.Key;
                        peaks[j] = p;
                    }
                }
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
                foreach (Peak peak in spectrum.Measure(wave, center))
                {
                    int index = peak.Key - Low;
                    if (lines[index] == null) lines[index] = new Peak[count];
                    if (peak.Level > lines[index][i].Level) lines[index][i] = peak;
                }
            }
            // Work from high to low so the lower line still has its original timing.
            for (int k = lines.Length-1; k >= 0; k--)
                if (lines[k] != null) RemoveHarmonics(lines[k], lines);
            LimitVoices(lines, count);
            var notes = new List<Note>();
            foreach (Peak[] line in lines)
                if (line != null) Segment(line, wave.Seconds, notes);
            notes.Sort((a,b) => a.Start == b.Start ? a.Midi.CompareTo(b.Midi) : a.Start.CompareTo(b.Start));
            return notes;
        }

        static void RemoveHarmonics(Peak[] line, Peak[][] lines)
        {
            for (int i = 0; i < line.Length;)
            {
                if (line[i].Level == 0) { i++; continue; }
                int start = i;
                while (i < line.Length && line[i].Level > 0) i++;
                // Keep independently timed upper notes. Otherwise remove only
                // the frames explained by a lower note, since a separate voice
                // may briefly play over the very same harmonic.
                for (int j = start; j < i; )
                {
                    int parent = line[j].Parent;
                    int first = j++;
                    while (j < i && line[j].Parent == parent) j++;
                    // Do not split a stable voice when a later chord tone joins.
                    // Exclude the faint leading shoulder of the analysis window.
                    if (first == start && parent == 0)
                    {
                        int onset = start;
                        while (onset < j && !Present(line, onset)) onset++;
                        if (j-onset >= MinimumFrames) break;
                    }
                    // One frame of coincidence must not cut a held note in two.
                    if (parent == 0 || j-first < 2) continue;
                    if (!AlreadyPlaying(lines[parent-Low], start))
                        Array.Clear(line, first, j-first);
                }
            }
        }

        static bool AlreadyPlaying(Peak[] lower, int start)
        {
            // A quiet upper note that starts later may be a separate voice.
            if (start < MinimumFrames) return false;
            for (int i = start-MinimumFrames; i < start; i++)
                if (lower[i].Level == 0) return false;
            return true;
        }

        static void LimitVoices(Peak[][] lines, int count)
        {
            var active = new List<Peak>();
            for (int i = 0; i < count; i++)
            {
                active.Clear();
                foreach (Peak[] line in lines)
                    if (line != null && line[i].Level > 0)
                    {
                        Peak entry = line[i];
                        // Give a held note a small advantage when several candidates
                        // repeatedly trade places at the six-voice limit.
                        if (i > 0 && line[i-1].Level > 0) entry.Level *= 1.26;
                        active.Add(entry);
                    }
                if (active.Count <= Voices) continue;
                active.Sort((a,b) => b.Level.CompareTo(a.Level));
                for (int j = Voices; j < active.Count; j++)
                    lines[active[j].Key-Low][i] = new Peak();
            }
        }

        // Trim spectral bleed at note edges while following slow decays.
        static bool Present(Peak[] line, int index)
        {
            double level = line[index].Level;
            if (level == 0) return false;
            for (int j = Math.Max(0,index-3); j <= Math.Min(line.Length-1,index+3); j++)
                if (level < 0.49 * line[j].Level) return false;
            return true;
        }

        static void Segment(Peak[] line, double seconds, List<Note> notes)
        {
            var values = new List<double>();
            for (int i = 0; i < line.Length;)
            {
                if (!Present(line, i)) { i++; continue; }
                int start = i;
                double peak = 0;
                values.Clear();
                while (i < line.Length && Present(line, i))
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
