using System;
using System.Collections.Generic;
using Band = Wav2Sid65.Arrangement.Band;

namespace Wav2Sid65
{
    // Conservative post-processing of the polyphonic stem. No assumed key,
    // chord dictionary, metrical grid or fixed recording level.
    internal static class Accompaniment
    {
        const double Short = 0.240001;
        const double Stable = 0.279999;
        const double Width = 0.100;

        struct Evidence
        {
            public readonly double Peak, Pan, Side;

            public Evidence(Wave wave, Note span, double hz)
            {
                Band a = Band.Measure(wave, hz, span.Start+0.020, Width);
                Band b = Band.Measure(wave, hz, (span.Start+span.End)/2, Width);
                Band c = Band.Measure(wave, hz, span.End-0.020, Width);
                double power = a.Power+b.Power+c.Power+1e-30;
                Peak = Math.Max(a.Power, Math.Max(b.Power, c.Power));
                Pan = (a.Balance+b.Balance+c.Balance)/power;
                Side = (a.SidePower+b.SidePower+c.SidePower)/power;
            }

            public bool SeparateFrom(Evidence other)
            {
                return Math.Abs(Pan-other.Pan) > 1.0 || Math.Abs(Side-other.Side) > 0.55;
            }
        }

        static bool Partial(double hz, double root)
        {
            double multiple = Math.Round(hz/root);
            return multiple >= 2 && multiple <= 6 &&
                Math.Abs(1200*Math.Log(hz/(multiple*root), 2)) <= 25;
        }

        static bool NewAttack(Wave wave, Note n)
        {
            // A previous note on the same key can dominate the longer window.
            // Also check for a short rest followed by a rise of at least 12 dB.
            double before = Math.Min(Band.Measure(wave, n.Hz, n.Start-0.040, 0.04).Power,
                                     Band.Measure(wave, n.Hz, n.Start-0.020, 0.04).Power);
            double after = Math.Max(Band.Measure(wave, n.Hz, n.Start+0.020, 0.04).Power,
                                    Band.Measure(wave, n.Hz, n.Start+0.040, 0.04).Power);
            return after > 16*before;
        }

        internal static void Filter(Wave wave, List<Note> notes, out int harmonics, out int fragments)
        {
            harmonics = fragments = 0;
            var context = new List<Note>();
            var kept = new List<Note>();
            int next = 0;
            foreach (Note n in notes)
            {
                // Only longer notes can vote. A transient can never eliminate
                // another transient, and an isolated melody needs no clean-up.
                if (n.Duration > Short || n.Start < Width) { kept.Add(n); continue; }
                context.RemoveAll(m => m.End <= n.Start);
                while (next < notes.Count && notes[next].Start < n.End)
                {
                    Note m = notes[next++];
                    if (m.Duration >= Stable && m.End > n.Start) context.Add(m);
                }
                if (context.Count == 0) { kept.Add(n); continue; }

                var tone = new Evidence(wave, n, n.Hz);
                double prior = Math.Max(Band.Measure(wave, n.Hz, n.Start-0.050, Width).Power,
                                        Band.Measure(wave, n.Hz, n.Start-0.095, Width).Power);
                // A new attack (> 8 dB) protects even a very quiet octave.
                if (prior <= 0 || tone.Peak > 6.31*prior || NewAttack(wave, n)) { kept.Add(n); continue; }
                int stronger = 0;
                double contrast = 0;
                bool harmonic = false, neighbour = false, distinct = false;
                foreach (Note m in context)
                {
                    double overlap = Math.Min(n.End, m.End)-Math.Max(n.Start, m.Start);
                    double db = m.LevelDb-n.LevelDb;
                    if (overlap < n.Duration*0.75-1e-9 || db < 6) continue;
                    stronger++;
                    contrast = Math.Max(contrast, db);
                    bool partial = Partial(n.Hz, m.Hz);
                    bool adjacent = Math.Abs(m.Midi-n.Midi) == 1;
                    if ((!partial && !adjacent) || db < 8) continue;
                    var root = new Evidence(wave, n, m.Hz);
                    if (tone.SeparateFrom(root)) { distinct = true; continue; }
                    if (root.Peak < 2*tone.Peak) continue;
                    if (partial) harmonic = true;
                    if (adjacent) neighbour = true;
                }
                // A fleeting semitone or weak change inside a sustained chord
                // also needs a nearly flat onset (at most 3 dB of local rise).
                if (harmonic) harmonics++;
                else if (!distinct && n.Duration <= 0.180001 && stronger >= 2 && tone.Peak <= 2*prior &&
                         (neighbour || (stronger >= 3 && contrast >= 13))) fragments++;
                else kept.Add(n);
            }
            notes.Clear();
            notes.AddRange(kept);
        }

        // After filtering, a formerly saturated frame may have room for a
        // sustain. Check the entire gap, not just its midpoint. Do not treat
        // the attack of a new note after a dip as a continuation.
        internal static bool Continuous(Wave wave, Note prev, Note next)
        {
            double hz = (prev.Hz+next.Hz)/2;
            const double width = 0.030;
            Band left = Band.Measure(wave, hz, prev.End-0.03, width);
            Band right = Band.Measure(wave, hz, next.Start+0.03, width);
            if (left.Power <= 0 || right.Power <= 0 ||
                Math.Abs(left.Balance/left.Power-right.Balance/right.Power) > 1.0 ||
                Math.Abs(left.SidePower/left.Power-right.SidePower/right.Power) > 0.55) return false;
            double floor = Math.Max(0.10*left.Power, 0.40*right.Power);
            int steps = (int)Math.Round((next.Start-prev.End)/0.01);
            for (int i = 0; i <= steps; i++)
                if (Band.Measure(wave, hz, prev.End+0.01*i, width).Power < floor) return false;
            return true;
        }
    }
}
