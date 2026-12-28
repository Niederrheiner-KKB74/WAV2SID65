using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wav2Sid65
{
    // One common timeline. Derive pitches from tonal stems only, then check
    // the actual audio in all four stems for leakage at each candidate pitch.
    public sealed class Arrangement
    {
        static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        // In the order of Separation.Names (vocals, bass, drums, other).
        static readonly int[] Channels = { 1, 2, 10, 3 };
        public readonly List<Note> Notes = new List<Note>();
        public readonly double Duration;
        public readonly string Summary;
        public readonly int Removed, Joined;
        public readonly int Harmonics, Fragments, Sustains;

        public string CleanupSummary
        {
            get
            {
                return string.Format(German,
                    "Begleitung   |   Obertöne entfernt {0}   |   Fragmente entfernt {1}   |   Noten verbunden {2}",
                    Harmonics, Fragments, Sustains);
            }
        }

        public static string Resolve(string source)
        {
            if (Directory.Exists(source)) return Path.GetFullPath(source);
            if (!File.Exists(source) || !source.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("Bitte einen Spurordner oder die ursprüngliche WAV-Datei angeben.");
            string folder = Separation.DefaultTarget(source);
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("Zuerst mit --separate trennen oder den vorhandenen Spurordner angeben.");
            foreach (string name in Separation.Names)
            {
                string file = Path.Combine(folder, name + ".wav");
                if (File.Exists(file) && File.GetLastWriteTimeUtc(file) < File.GetLastWriteTimeUtc(source))
                    throw new InvalidDataException("Die Spuren sind älter als das Original. Bitte erneut trennen.");
            }
            return folder;
        }

        public Arrangement(string directory, bool clean = true)
        {
            string[] paths = Array.ConvertAll(Separation.Names, n => Path.Combine(directory, n + ".wav"));
            foreach (string path in paths)
                if (!File.Exists(path)) throw new FileNotFoundException("Im Spurordner fehlt " + Path.GetFileName(path) + ".");

            // Load one stem at a time. Use the same mid/side choice as the
            // single-track detector, then compare both channels in a second pass.
            int rate = 0;
            var candidates = new List<Note>();
            for (int i = 0; i < paths.Length; i++)
            {
                Wave wave = Wave.Load(paths[i], true);
                if (i == 0) { Duration = wave.Seconds; rate = wave.SampleRate; }
                if (wave.SampleRate != rate || wave.Seconds != Duration)
                    throw new InvalidDataException("Alle vier Spuren müssen dieselbe Abtastrate und Länge haben.");
                if (i == 2)
                {
                    Notes.AddRange(Drums.Detect(wave));
                    continue;
                }
                bool poly = i == 3;
                List<Note> notes = poly ? PolyPitch.Detect(wave) : Pitch.Detect(wave.Mono());
                if (poly) Joined = JoinSustains(wave, notes);
                foreach (Note note in notes)
                {
                    note.Channel = Channels[i];
                    if (!poly) note.LevelDb = MonoLevel(wave, note);
                    // Use a common level scale. A quiet stem must stay quiet!
                    note.Velocity = Math.Max(18, Math.Min(116, (int)Math.Round(132 + 2*note.LevelDb)));
                    candidates.Add(note);
                }
            }

            var profiles = new Profile[paths.Length][];
            Wave accompaniment = null;
            for (int i = 0; i < paths.Length && candidates.Count > 0; i++)
            {
                Wave wave = Wave.Load(paths[i], true);
                if (wave.SampleRate != rate || wave.Seconds != Duration)
                    throw new InvalidDataException("Spur während der Analyse geändert.");
                profiles[i] = new Profile[candidates.Count];
                for (int j = 0; j < candidates.Count; j++)
                    profiles[i][j] = new Profile(wave, candidates[j]);
                if (clean && i == 3) accompaniment = wave;
            }
            int[] counts = new int[4];
            counts[2] = Notes.Count;
            var other = new List<Note>();
            for (int j = 0; j < candidates.Count; j++)
            {
                Note note = candidates[j];
                int own = Array.IndexOf(Channels, note.Channel);
                bool leak = false;
                for (int i = 0; i < paths.Length && !leak; i++)
                    if (i != own) leak = profiles[own][j].IsLeakOf(profiles[i][j], i == 2);
                if (leak) { Removed++; continue; }
                counts[own]++;
                if (own == 3) other.Add(note);
                else Notes.Add(note);
            }
            // Work only on surviving accompaniment candidates. Leakage must
            // never suppress an independent note or fill a gap on another stem.
            if (clean && other.Count > 0)
            {
                Accompaniment.Filter(accompaniment, other, out Harmonics, out Fragments);
                Sustains = JoinSustains(accompaniment, other, true);
                counts[3] = other.Count;
            }
            Notes.AddRange(other);
            Notes.Sort(delegate(Note a, Note b) {
                if (a.Start != b.Start) return a.Start.CompareTo(b.Start);
                if (a.Channel != b.Channel) return a.Channel.CompareTo(b.Channel);
                return a.Midi.CompareTo(b.Midi);
            });
            Summary = string.Format(German,
                "{0:F3} s   |   Gesang {1}   |   Bass {2}   |   Begleitung {3}   |   Schlagzeug {4}   |   {5} Ereignisse",
                Duration, counts[0], counts[1], counts[3], counts[2], Notes.Count);
        }

        // Approximate peak level of the strongest 40 ms block of a mono note.
        // Include harmonics so a weak fundamental does not make a pluck inaudible.
        static double MonoLevel(Wave wave, Note note)
        {
            int start = (int)Math.Round(note.Start * wave.AnalysisRate);
            int end = Math.Min(wave.Samples.Length, (int)Math.Round(note.End * wave.AnalysisRate));
            int width = (int)Math.Round(0.04 * wave.AnalysisRate);
            double best = 1e-12;
            for (int i = start; i+width <= end; i += width/2)
            {
                double m = 0, s = 0, power = 0;
                for (int j = i; j < i+width; j++)
                {
                    double x = wave.Samples[j], y = wave.Side == null ? 0 : wave.Side[j];
                    m += x; s += y; power += x*x + y*y;
                }
                best = Math.Max(best, (power - (m*m+s*s)/width)/width);
            }
            return 10*Math.Log10(2*best);
        }

        // Complex projection onto the candidate frequency, separately for mid
        // and side. Preserve phase and stereo placement when comparing stems.
        internal struct Band
        {
            double mr, mi, sr, si;
            public double Dot(Band b) { return mr*b.mr + mi*b.mi + sr*b.sr + si*b.si; }
            public double Power { get { return Dot(this); } }
            public double Balance { get { return 2*(mr*sr+mi*si); } }
            public double SidePower { get { return sr*sr+si*si; } }

            public static Band Measure(Wave wave, double hz, double center, double width)
            {
                double rate = wave.AnalysisRate;
                int size = (int)Math.Round(width*rate), start = (int)Math.Round(center*rate)-size/2;
                double angle = 2*Math.PI*hz/rate, cos = Math.Cos(angle), sin = Math.Sin(angle);
                double re = 1, im = 0;
                var band = new Band();
                for (int j = 0; j < size; j++)
                {
                    int i = start+j;
                    if (i >= 0 && i < wave.Samples.Length)
                    {
                        double u = (j+0.5)/size;
                        double w = 4*u*(1-u);
                        double m = wave.Samples[i]*w*w;
                        band.mr += re*m; band.mi += im*m;
                        if (wave.Side != null)
                        {
                            double s = wave.Side[i]*w*w;
                            band.sr += re*s; band.si += im*s;
                        }
                    }
                    double next = re*cos-im*sin;
                    im = im*cos+re*sin; re = next;
                }
                return band;
            }
        }

        struct Profile
        {
            readonly Band attack, body, tail;
            public Profile(Wave wave, Note note)
            {
                double width = Math.Max(0.06, Math.Min(0.120, 7/note.Hz));
                attack = Band.Measure(wave, note.Hz, note.Start+0.015, width);
                body = Band.Measure(wave, note.Hz, (note.Start+note.End)/2, width);
                tail = Band.Measure(wave, note.Hz, note.End-0.015, width);
            }
            double Dot(Profile b) { return attack.Dot(b.attack)+body.Dot(b.body)+tail.Dot(b.tail); }
            public bool IsLeakOf(Profile source, bool percussion)
            {
                double own = Dot(this), other = source.Dot(source);
                if (own <= 0 || other < own*(percussion ? 8 : 16)) return false;
                // Require matching phase and envelope, not just simultaneous keys.
                // A reversed copy after source separation is leakage as well.
                double cross = Dot(source);
                return cross*cross > 0.81 * own*other;
            }
        }

        // Only bridge brief polyphonic dropouts where the same partial is
        // actually sustained in the waveform and a voice is available.
        internal static int JoinSustains(Wave wave, List<Note> notes, bool extend = false)
        {
            const double hop = 0.02;
            var occupied = new int[(int)Math.Ceiling(wave.Seconds/hop)];
            foreach (Note n in notes)
                for (int j = (int)Math.Round(n.Start/hop); j < (int)Math.Round(n.End/hop); j++) occupied[j]++;
            int joined = 0;
            var last = new Note[128];
            var kept = new List<Note>();
            foreach (Note n in notes)
            {
                Note prev = last[n.Midi];
                if (prev != null && n.Start-prev.End <= (extend ? 0.060001 : 0.040001)
                    && Math.Abs(prev.Cents-n.Cents) < 20)
                {
                    int a = (int)Math.Round(prev.End/hop), b = (int)Math.Round(n.Start/hop);
                    bool room = true;
                    for (int j = a; j < b; j++) if (occupied[j] >= 6) room = false;
                    if (room && (extend ? Accompaniment.Continuous(wave, prev, n) : Sustained(wave, prev, n)))
                    {
                        for (int j = a; j < b; j++) occupied[j]++;
                        prev.Hz = (prev.Hz*prev.Duration+n.Hz*n.Duration)/(prev.Duration+n.Duration);
                        prev.End = n.End;
                        prev.LevelDb = Math.Max(prev.LevelDb, n.LevelDb);
                        prev.Velocity = Math.Max(prev.Velocity, n.Velocity);
                        joined++;
                        continue;
                    }
                }
                kept.Add(n);
                last[n.Midi] = n;
            }
            notes.Clear();
            notes.AddRange(kept);
            return joined;
        }

        static bool Sustained(Wave wave, Note prev, Note n)
        {
            double gap = Band.Measure(wave, n.Hz, (n.Start+prev.End)/2, 0.04).Power;
            double left = Band.Measure(wave, n.Hz, prev.End-0.03, 0.04).Power;
            double right = Band.Measure(wave, n.Hz, n.Start+0.03, 0.04).Power;
            return gap > 0.25*Math.Max(left,right);
        }

        public void WriteCsv(TextWriter writer)
        {
            writer.WriteLine("Start_s;Ende_s;Dauer_s;Spur;Kanal;Note;MIDI;Velocity;Frequenz_Hz;Cent");
            foreach (Note n in Notes)
                writer.WriteLine(string.Format(German, "{0:F3};{1:F3};{2:F3};{3};{4};{5};{6};{7};{8};{9}",
                    n.Start, n.End, n.Duration, n.Track, n.Channel, n.DisplayName, n.Midi, n.Velocity,
                    n.Channel == 10 ? "" : n.Hz.ToString("F2", German),
                    n.Channel == 10 ? "" : n.Cents.ToString("F1", German)));
        }

        public void Save(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".mid" && ext != ".midi" && ext != ".csv")
                throw new ArgumentException("Bitte .mid, .midi oder .csv als Ausgabeformat wählen.");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                if (ext == ".csv")
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(true))) WriteCsv(writer);
                }
                else Midi.WriteMulti(stream, Notes, Duration);
        }
    }
}
