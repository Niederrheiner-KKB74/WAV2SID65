using System;
using System.Collections.Generic;

namespace Wav2Sid65
{
    // Onset estimates for an isolated drum stem. No tempo or grid is assumed.
    public static class Drums
    {
        const double Hop = 0.005;

        // Second-order Butterworth section. Each channel has independent state.
        sealed class Filter
        {
            readonly double b0, b1, a1, a2;
            double z1, z2;

            public Filter(double rate, double hz, bool high)
            {
                double k = Math.Tan(Math.PI*hz/rate);
                double d = 1 + Math.Sqrt(2)*k + k*k;
                b0 = (high ? 1 : k*k)/d;
                b1 = (high ? -2 : 2)*b0;
                a1 = 2*(k*k-1)/d;
                a2 = (1-Math.Sqrt(2)*k+k*k)/d;
            }

            public double Process(double x)
            {
                double y = b0*x + z1;
                z1 = b1*x - a1*y + z2;
                z2 = b0*x - a2*y;
                return y;
            }
        }

        static void Measure(float[] input, double rate, double[][] energy)
        {
            var dc = new Filter(rate, 26, true);
            var low = new Filter(rate, 125, false);
            var mid1 = new Filter(rate, 430, true);
            var mid2 = new Filter(rate, 430, true);
            var mid3 = new Filter(rate, 1950, false);
            var mid4 = new Filter(rate, 1950, false);
            var high1 = new Filter(rate, 2600, true);
            var high2 = new Filter(rate, 2600, true);
            // Initialise around the local mean so a DC offset produces no click.
            int lead = Math.Min(input.Length, (int)Math.Round(rate*0.03));
            double mean = 0;
            for (int j = 0; j < lead; j++) mean += input[j];
            if (lead > 0) mean /= lead;
            int start = 0;
            for (int i = 0; i < energy[0].Length; i++)
            {
                int end = Math.Min(input.Length, (int)Math.Round((i+1)*Hop*rate));
                if (end <= start) break;
                double l = 0, m = 0, h = 0;
                for (int j = start; j < end; j++)
                {
                    double x = input[j] - mean;
                    double bass = low.Process(dc.Process(x));
                    double body = mid4.Process(mid3.Process(mid2.Process(mid1.Process(x))));
                    double treble = high2.Process(high1.Process(x));
                    l += bass*bass;
                    m += body*body;
                    h += treble*treble;
                }
                energy[0][i] += l/(end-start);
                energy[1][i] += m/(end-start);
                energy[2][i] += h/(end-start);
                start = end;
            }
        }

        static double Mean(double[] band, int start, int count)
        {
            int a = Math.Max(0, start), b = Math.Min(band.Length, start+count);
            double sum = 0;
            for (int i = a; i < b; i++) sum += band[i];
            return b > a ? sum/(b-a) : 0;
        }

        static void Add(List<Note> notes, int key, double time, double seconds, double power)
        {
            notes.Add(new Note { Midi = key, Channel = 10, Start = time,
                End = Math.Min(seconds, time + (key == 42 ? 0.04 : 0.06)),
                LevelDb = 10*Math.Log10(power) });
        }

        public static List<Note> Detect(Wave wave)
        {
            int count = (int)Math.Ceiling(wave.Seconds/Hop);
            var energy = new[] { new double[count], new double[count], new double[count] };
            Measure(wave.Samples, wave.AnalysisRate, energy);
            if (wave.Side != null) Measure(wave.Side, wave.AnalysisRate, energy);
            var notes = new List<Note>();
            var onset = new bool[count];
            var rise = new double[count];
            foreach (double[] band in energy)
            {
                // A 6 dB jump in 20 ms. Keep only the strongest edge within 60 ms.
                double peak = 0;
                for (int i = 0; i < count; i++)
                {
                    rise[i] = Mean(band, i, 4) - 4*Mean(band, i-5, 5);
                    peak = Math.Max(peak, rise[i]);
                }
                double floor = Math.Max(1e-6, peak*0.001);
                for (int i = 0; i < count; i++)
                {
                    if (rise[i] < floor) continue;
                    int best = i;
                    for (int j = Math.Max(0,i-12); j <= Math.Min(count-1,i+12); j++)
                        if (rise[j] > rise[best]) best = j;
                    if (best == i) onset[i] = true;
                }
            }
            for (int i = 0; i+6 < count; i++)
            {
                if (!onset[i]) continue;
                double lo = Mean(energy[0], i, 6), mid = Mean(energy[1], i, 6), hi = Mean(energy[2], i, 6);
                // Use a shorter, non-overlapping decay window near the right edge.
                int tail = Math.Min(i+18, Math.Max(i+5, count-5));
                double time = i*Hop;
                int before = notes.Count;
                // Require a decay. Ignore brief filter startup noise over a held tone.
                if (i == 0 && lo+mid+hi < 1.5*(Mean(energy[0], tail, 5) +
                    Mean(energy[1], tail, 5) + Mean(energy[2], tail, 5))) continue;
                if (lo > 6*mid && lo > 2*hi && Mean(energy[0], tail, 5) < lo*0.6)
                    Add(notes, 36, time, wave.Seconds, lo);
                // Broadband noise fills more treble bins at higher analysis rates.
                double bright = Math.Max(2, (wave.AnalysisRate/2-2600)/600);
                double sustain = Mean(energy[2], i+7, 6);
                bool hat = hi > bright*mid || (hi > mid && sustain > 0.2*hi);
                if (!hat && mid > 0.1*lo && Mean(energy[1], tail, 5) < mid*0.4)
                    Add(notes, 38, time, wave.Seconds, mid);
                // A hat can outlast the initial broadband crack of a snare.
                bool layered = hi > 0.08*mid && sustain > 0.15*hi &&
                               Mean(energy[1], i+7, 6) < 0.2*mid;
                if (hi > 0.02*lo && (hat || layered) && Mean(energy[2], tail, 5) < hi*0.6)
                    Add(notes, 42, time, wave.Seconds, hi);
                if (before != notes.Count) i += 12;
            }
            // Relative dynamics per instrument: a quiet hat need not compete with the kick.
            foreach (int key in new[] { 36, 38, 42 })
            {
                double peak = -120;
                foreach (Note n in notes) if (n.Midi == key) peak = Math.Max(peak, n.LevelDb);
                foreach (Note n in notes) if (n.Midi == key)
                    n.Velocity = Math.Max(24, 108 + (int)Math.Round(2*(n.LevelDb-peak)));
            }
            return notes;
        }
    }
}
