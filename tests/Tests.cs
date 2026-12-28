using System;
using System.IO;
using System.Text;
using Wav2Sid65;

static class Tests
{
    static int checks;
    static string path;
    static void Check(bool success, string what)
    {
        if (!success) throw new Exception(what);
        checks++;
    }

    static void Tag(BinaryWriter w, string text) { w.Write(Encoding.ASCII.GetBytes(text)); }

    static void Sample(BinaryWriter w, double x, int bits, bool fp)
    {
        if (fp) { w.Write((float)x); return; }
        if (bits == 8) { w.Write((byte)Math.Round(128 + 128*x)); return; }
        int value = (int)Math.Round(x * (1L << (bits - 1)));
        for (int b = 0; b < bits; b += 8) w.Write((byte)(value >> b));
    }

    static void Make(Func<double, double> signal, double seconds = 0.6, int rate = 44100,
                     int bits = 16, bool fp = false, int stereo = 0, bool extensible = false,
                     Func<double, double> right = null)
    {
        int n = (int)Math.Round(seconds * rate);
        int channels = stereo == 0 ? 1 : 2;
        int align = channels * bits / 8;
        using (var w = new BinaryWriter(File.Create(path)))
        {
            Tag(w, "RIFF"); w.Write(0); Tag(w, "WAVE");
            Tag(w, "JUNK"); w.Write(3); w.Write(0); // odd chunk with pad byte
            Tag(w, "fmt "); w.Write(extensible ? 40 : 16);
            w.Write((ushort)(extensible ? 0xfffe : fp ? 3 : 1));
            w.Write((short)channels); w.Write(rate); w.Write(rate*align);
            w.Write((short)align); w.Write((short)bits);
            if (extensible)
            {
                w.Write((short)22); w.Write((short)bits); w.Write(0);
                w.Write(new Guid(fp ? "00000003-0000-0010-8000-00aa00389b71" :
                                      "00000001-0000-0010-8000-00aa00389b71").ToByteArray());
            }
            Tag(w, "data"); w.Write(n*align);
            for (int i = 0; i < n; i++)
            {
                double x = signal(i / (double)rate);
                Sample(w, x, bits, fp);
                if (channels == 2) Sample(w, right == null ? stereo*x : right(i / (double)rate), bits, fp);
            }
            if ((n*align & 1) != 0) w.Write((byte)0);
            w.Seek(4, SeekOrigin.Begin);
            w.Write((int)w.BaseStream.Length - 8);
        }
    }

    static double Tone(double t, double hz) { return 0.6 * Math.Sin(2*Math.PI*hz*t); }

    static void Single(double frequency)
    {
        var notes = new Analysis(path).Notes;
        string label = frequency + " Hz";
        Check(notes.Count == 1, label + ", events: " + notes.Count);
        var note = notes[0];
        Check(Math.Abs(note.Hz / frequency - 1) < 0.01, label + ", found " + note.Hz);
        Check(note.Periodicity > 0.7 && note.Periodicity <= 1, label + " periodicity");
        Check(note.Start == 0 && Math.Abs(note.End - 0.6) < 0.001, label + " boundaries");
    }

    static void Reject()
    {
        try { Wave.Load(path); }
        catch (InvalidDataException) { checks++; return; }
        throw new Exception("Invalid WAV accepted");
    }

    static double Key(double t, int key)
    {
        return Tone(t, 440 * Math.Pow(2, (key - 69) / 12.0));
    }

    static void ExpectKeys(Analysis result, params int[] keys)
    {
        Check(result.Notes.Count == keys.Length, "Expected " + keys.Length + " tones, got " + result.Notes.Count);
        foreach (int key in keys)
        {
            Note note = result.Notes.Find(n => n.Midi == key);
            Check(note != null && Math.Abs(note.Cents) < 10, "Missing or inaccurate key " + key);
            Check(note.Start <= 0.045 && note.End >= result.Duration-0.045, "Shortened key " + key);
        }
    }

    static int ReadDelta(BinaryReader reader)
    {
        int ticks = 0;
        for (int i = 0; i < 4; i++)
        {
            byte b = reader.ReadByte();
            ticks = ticks * 128 + (b & 127);
            if (b < 128) return ticks;
        }
        throw new Exception("Invalid MIDI delta");
    }

    static void CheckMidi(byte[] bytes, Analysis result)
    {
        using (var r = new BinaryReader(new MemoryStream(bytes)))
        {
            Check(BitConverter.ToString(r.ReadBytes(18)) ==
                "4D-54-68-64-00-00-00-06-00-00-00-01-01-E0-4D-54-72-6B", "MIDI header");
            int length = 0;
            for (int i = 0; i < 4; i++) length = length*256 + r.ReadByte();
            Check(length == bytes.Length - 22, "Track size");
            Check(BitConverter.ToString(r.ReadBytes(7)) == "00-FF-51-03-07-A1-20", "Tempo");
            int tick = 0, started = 0;
            var active = new Note[128];
            for (int i = 0; i < 2*result.Notes.Count; i++)
            {
                tick += ReadDelta(r);
                int status = r.ReadByte(), key = r.ReadByte(), velocity = r.ReadByte();
                if (status == 0x90)
                {
                    var n = result.Notes[started++];
                    Check(active[key] == null && velocity > 0 && velocity < 128, "MIDI onset");
                    Check(n.Midi == key && Math.Abs(n.Start*960 - tick) <= 0.5, "Start tick");
                    active[key] = n;
                }
                else
                {
                    Check(status == 0x80 && active[key] != null && velocity == 0, "MIDI release");
                    Check(Math.Abs(active[key].End*960 - tick) <= 0.5, "End tick");
                    active[key] = null;
                }
            }
            tick += ReadDelta(r);
            Check(started == result.Notes.Count && Math.Abs(tick-result.Duration*960) <= 0.5, "Total time");
            Check(BitConverter.ToString(r.ReadBytes(3)) == "FF-2F-00" && r.BaseStream.Position == bytes.Length,
                  "End of track");
        }
    }

    static void Stage1b()
    {
        foreach (int rate in new[] {8000, 11025, 16000, 22050, 44100, 48000, 96000, 192000})
        {
            Make(t => (Key(t,60) + Key(t,64) + Key(t,67)) / 3, rate: rate);
            ExpectKeys(new Analysis(path, true), 60,64,67);
        }
        Make(t => (Key(t,48)+Key(t,55)+Key(t,60)+Key(t,64)+Key(t,67)+Key(t,70))/6);
        ExpectKeys(new Analysis(path, true), 48,55,60,64,67,70);
        Make(t => (Key(t,60) + 0.15*Key(t,64) + Key(t,67))/3);
        ExpectKeys(new Analysis(path, true), 60,64,67);
        Make(t => (Key(t,60)+Key(t,64))/2, stereo: 1, right: t => (Key(t,60)-Key(t,64))/2);
        ExpectKeys(new Analysis(path, true), 60,64);
        Make(t => (Key(t,57) + 0.4*Key(t,69) + 0.2*Tone(t,660))*Math.Exp(-t));
        ExpectKeys(new Analysis(path, true), 57);
        Make(t => (Key(t,57)+Key(t,69))/2);
        ExpectKeys(new Analysis(path, true), 57,69);
        Make(t => 0);
        ExpectKeys(new Analysis(path, true));
        var noise = new Random(651);
        Make(t => noise.NextDouble()-0.5);
        ExpectKeys(new Analysis(path, true));

        Make(t => ((t >= 0.2 && t < 1.2 ? Key(t,60) : 0)
                 + (t >= 0.4 && t < 1.4 ? Key(t,64) : 0)
                 + (t >= 0.6 && t < 1.0 ? Key(t,67) : 0))/3, seconds: 1.6);
        var chord = new Analysis(path, true);
        Check(chord.Notes.Count == 3, "Overlap count");
        int[] keys = {60,64,67};
        double[] ends = {1.2,1.4,1.0};
        for (int i = 0; i < keys.Length; i++)
        {
            Note n = chord.Notes[i];
            Check(n.Midi == keys[i] && Math.Abs(n.Start-0.2*(i+1)) <= 0.025, "Overlap start");
            Check(Math.Abs(n.End-ends[i]) <= 0.025, "Overlap end");
        }
        var csv = new StringWriter();
        chord.WriteCsv(csv);
        Check(csv.ToString().Contains("Pegel_dBFS") && csv.ToString().Contains(";G4;67;"), "Poly CSV");
        chord.Save(path + ".MID");
        CheckMidi(File.ReadAllBytes(path + ".MID"), chord);
        try { chord.Save(path + ".MID"); throw new Exception("Overwrote MIDI"); }
        catch (IOException) { checks++; }

        Make(t => t < 0.3 || (t > 0.5 && t < 0.9) ? Key(t,69) : 0, seconds: 1.2);
        var repeat = new Analysis(path, true);
        Check(repeat.Notes.Count == 2 && repeat.Notes[0].End < repeat.Notes[1].Start, "Replayed key");
        repeat.Save(path + ".midi");
        CheckMidi(File.ReadAllBytes(path + ".midi"), repeat);
        Make(t => t < 18.1 ? 0 : Key(t,69), seconds: 18.6, rate: 8000);
        var mono = new Analysis(path);
        Check(mono.Notes.Count == 1, "Long leading silence");
        using (var buffer = new MemoryStream())
        {
            Midi.Write(buffer, mono.Notes, mono.Duration, false);
            CheckMidi(buffer.ToArray(), mono);
        }
    }

    static void Stage1c()
    {
        string destination = path + " Spuren ä";
        Check(Separation.DefaultTarget(path + ".wav") == path + ".spuren", "Default stem directory");
        Make(t => Key(t,57), rate: 44100, stereo: 1);
        // Build a canonical PCM fixture without the extra JUNK block from Make().
        byte[] raw = File.ReadAllBytes(path);
        byte[] pcm = new byte[raw.Length-12];
        Array.Copy(raw, pcm, 12);
        Array.Copy(raw, 24, pcm, 12, raw.Length-24);
        BitConverter.GetBytes(pcm.Length-8).CopyTo(pcm, 4);
        string partial = null;
        try
        {
            Separation.Publish(destination, temp => {
                partial = temp;
                Directory.CreateDirectory(temp);
                foreach (string name in Separation.Names)
                    File.WriteAllBytes(Path.Combine(temp, name+".wav"), name == "other" ? new byte[1] : pcm);
            });
            throw new Exception("Invalid stem published");
        }
        catch (InvalidDataException) { Check(!Directory.Exists(destination) && !Directory.Exists(partial), "Failed output cleanup"); }
        try
        {
            Separation.Publish(destination, temp => {
                partial = temp;
                Directory.CreateDirectory(temp);
                File.WriteAllBytes(Path.Combine(temp, "bass.wav"), pcm);
                throw new OperationCanceledException();
            });
        }
        catch (OperationCanceledException) { Check(!Directory.Exists(partial), "Cancelled output cleanup"); }
        string published = Separation.Publish(destination, temp => {
            Directory.CreateDirectory(temp);
            foreach (string name in Separation.Names) File.WriteAllBytes(Path.Combine(temp, name+".wav"), pcm);
        });
        try
        {
            Check(published == destination && Directory.GetFiles(destination).Length == 4, "Four stems");
            var bass = new Analysis(Path.Combine(destination, "bass.wav"));
            Check(bass.Notes.Count == 1 && bass.Notes[0].Midi == 57, "Stem analysis");
            try { Separation.Publish(destination, temp => { throw new Exception("Overwrote stems"); }); }
            catch (IOException) { checks++; }
        }
        finally
        {
            foreach (string name in Separation.Names) File.Delete(Path.Combine(published, name+".wav"));
            Directory.Delete(published, false);
        }
    }

    static void BassSegmentation()
    {
        foreach (int rate in new[] { 8000, 44100, 48000 })
        {
            foreach (double offset in new[] { 0.0, 0.003, 0.005 })
            {
                double onset = 0.3 + offset;
                // Two quiet G2 notes, 20 ms apart, with a DC offset.
                Make(t => 0.03 + (t < onset-0.02 || t >= onset ? 0.07*Tone(t,98) : 0), rate: rate);
                var notes = new Analysis(path).Notes;
                Check(notes.Count == 2 && notes[0].Midi == 43 && notes[1].Midi == 43,
                    "Repeated bass at " + rate + " Hz, offset " + offset);
                Check(notes[0].End < notes[1].Start && Math.Abs(notes[1].Start-onset) < 0.025,
                    "Short pause timing");

                // Pluck the string again as it decays, without a silent sample block.
                Make(t => Tone(t,110) * Math.Exp(-12 * (t < onset ? t : t-onset)), rate: rate);
                notes = new Analysis(path).Notes;
                Check(notes.Count == 2 && notes[0].Midi == 45 && notes[1].Midi == 45 &&
                    Math.Abs(notes[1].Start-onset) < 0.025, "Bass reattack");
            }

            // The second harmonic briefly dominates, but neither pitch nor attack changes.
            Make(t => 0.6*Tone(t,196) + (t > 0.26 && t < 0.31 ? 0.06 : 0.4)*Tone(t,98), rate: rate);
            Single(98);
            Make(t => (0.55 + 0.45*Math.Cos(2*Math.PI*5*t))*Tone(t+0.005,55), rate: rate);
            Single(55);

            // A sustained octave change must remain three separate notes.
            Make(t => Tone(t + Math.Min(0.2, Math.Max(0, t-0.2)),110), rate: rate);
            var octave = new Analysis(path).Notes;
            Check(octave.Count == 3 && octave[0].Midi == 45 && octave[1].Midi == 57 &&
                octave[2].Midi == 45 && octave[1].Duration >= 0.15, "Real bass octave");
        }
    }

    static void HarmonicSeparation()
    {
        foreach (int rate in new[] { 8000, 44100, 48000, 96000 })
        {
            foreach (int key in new[] { 34, 43, 50, 57 })
            {
                double hz = 440 * Math.Pow(2, (key - 69) / 12.0);
                // Fundamental up to 16.5 dB below the strongest partial.
                Make(t => Math.Exp(-1.5*t) * (0.15*Tone(t,hz) + 0.55*Tone(t,2*hz) +
                    Tone(t,3*hz) + 0.45*Tone(t,4*hz)) / 3, rate: rate);
                ExpectKeys(new Analysis(path, true), key);
                Make(t => (0.33*Tone(t,hz) + Tone(t,2*hz) + 0.44*Tone(t,3*hz) +
                    0.31*Tone(t,4*hz)) / 3, rate: rate);
                ExpectKeys(new Analysis(path, true), key);
            }

            // Balanced, independent notes at nearly the same frequency ratios.
            Make(t => (Key(t,43)+Key(t,55)+Key(t,62)+Key(t,67))/4, rate: rate);
            ExpectKeys(new Analysis(path, true), 43,55,62,67);
            Make(t => Key(t,43), rate: rate, stereo: 1, right: t => 0.4*Key(t,55));
            ExpectKeys(new Analysis(path, true), 43,55);
            Make(t => 0.5*Key(t,43) + 0.2*Key(t,55), rate: rate, stereo: 1,
                right: t => 0.5*Key(t,43) - 0.2*Key(t,55));
            ExpectKeys(new Analysis(path, true), 43,55);
        }

        // A quiet octave should survive in either order of attack.
        foreach (bool highFirst in new[] { true, false })
        {
            Make(t => (highFirst || t >= 0.3 ? 0.4*Key(t,55) : 0) +
                (!highFirst || t >= 0.3 ? Key(t,43) : 0), seconds: 0.9);
            var pair = new Analysis(path, true).Notes;
            Check(pair.Count == 2 && pair[0].Midi == (highFirst ? 55 : 43) &&
                pair[1].Midi == (highFirst ? 43 : 55), "Independent octave");
            Check(pair[0].Start < 0.04 && Math.Abs(pair[1].Start-0.3) < 0.04 &&
                pair[0].End > 0.86 && pair[1].End > 0.86, "Independent octave timing");
        }

        // A note on the opposite channel must not turn a played octave into a series.
        Make(t => (0.6*Key(t,43)+Key(t,55))/2, stereo: 1, right: t => Key(t,62)/2);
        ExpectKeys(new Analysis(path, true), 43,55,62);

        // The same coincidence partway through a held octave must not split it.
        Make(t => (0.6*Key(t,43)+Key(t,55)+(t >= 0.4 && t < 0.6 ? Key(t,62) : 0))/3,
            seconds: 1);
        var held = new Analysis(path, true).Notes;
        Check(held.Count == 3 && held.Exists(n => n.Midi == 55 && n.Start < 0.04 && n.End > 0.96)
            && held.Exists(n => n.Midi == 62 && Math.Abs(n.Start-0.4) < 0.04 &&
                Math.Abs(n.End-0.6) < 0.04), "Held octave interrupted by later fifth");

        // A separate stereo voice enters and leaves a fundamental's second partial.
        Func<double, double> bass = t => (0.15*Tone(t,98) + 0.7*Tone(t,196) + Tone(t,294))/3;
        Make(bass, seconds: 1, stereo: 1, right: t =>
            bass(t) + (t >= 0.25 && t < 0.75 ? 0.5*Tone(t,196) : 0));
        var compound = new Analysis(path, true);
        Note upper = compound.Notes.Find(n => n.Midi == 55);
        Check(compound.Notes.Count == 2 && compound.Notes[0].Midi == 43 && upper != null &&
            Math.Abs(upper.Start-0.25) < 0.06 && Math.Abs(upper.End-0.75) < 0.06,
            "Octave superimposed on a partial");
        using (var buffer = new MemoryStream())
        {
            Midi.Write(buffer, compound.Notes, compound.Duration, true);
            CheckMidi(buffer.ToArray(), compound);
        }

        Make(t => (Key(t,48)+Key(t,52)+Key(t,55)+Key(t,58)+Key(t,62)+
            Key(t,65)+Key(t,69))/7);
        var dense = new Analysis(path, true).Notes;
        Check(dense.FindAll(n => n.Start < 0.3 && n.End > 0.3).Count == 6, "Voice limit");
    }

    // Each expected event is an absolute tick, a MIDI key and a velocity (0 = release).
    static void CheckMultiTrack(BinaryReader r, int endTick, string name, int channel, int program,
                                params int[] events)
    {
        Check(Encoding.ASCII.GetString(r.ReadBytes(4)) == "MTrk", "Type 1 track header");
        int length = 0;
        for (int i = 0; i < 4; i++) length = length*256 + r.ReadByte();
        long end = r.BaseStream.Position + length;
        if (name == null)
            Check(BitConverter.ToString(r.ReadBytes(7)) == "00-FF-51-03-07-A1-20", "Tempo track");
        else
        {
            Check(BitConverter.ToString(r.ReadBytes(3)) == "00-FF-03" &&
                Encoding.ASCII.GetString(r.ReadBytes(ReadDelta(r))) == name, "Track name " + name);
            if (program >= 0)
                Check(ReadDelta(r) == 0 && r.ReadByte() == 0xc0 + channel-1 && r.ReadByte() == program,
                    "GM program " + name);
        }
        int tick = 0;
        for (int i = 0; i < events.Length; i += 3)
        {
            tick += ReadDelta(r);
            int status = (events[i+2] == 0 ? 0x80 : 0x90) + channel-1;
            Check(tick == events[i] && r.ReadByte() == status && r.ReadByte() == events[i+1] &&
                r.ReadByte() == events[i+2], "Event " + (i/3) + " in " + name);
        }
        Check(tick + ReadDelta(r) == endTick && BitConverter.ToString(r.ReadBytes(3)) == "FF-2F-00",
            "Track duration " + name);
        Check(r.BaseStream.Position == end, "Track size " + name);
    }

    static void MultiMidi()
    {
        // Unsorted input, sustained chord, two retriggers and a sub-tick final hit.
        var notes = new[] {
            new Note { Channel=10, Midi=42, Start=19.9999, End=20, Velocity=58 },
            new Note { Channel=2, Midi=36, Start=0.25, End=0.5, Velocity=88 },
            new Note { Channel=3, Midi=67, Start=0.1, End=0.7, Velocity=69 },
            new Note { Channel=1, Midi=60, Start=0.103, End=0.333, Velocity=1 },
            new Note { Channel=10, Midi=36, Start=18, End=18.05, Velocity=127 },
            new Note { Channel=3, Midi=60, Start=0.1, End=0.6, Velocity=77 },
            new Note { Channel=2, Midi=36, Start=0, End=0.25, Velocity=112 },
            new Note { Channel=10, Midi=36, Start=18.05, End=18.09, Velocity=60 }
        };
        foreach (bool empty in new[] { false, true })
        using (var stream = new MemoryStream())
        {
            Midi.WriteMulti(stream, empty ? new Note[0] : notes, 20);
            Check(stream.Position == stream.Length, "Type 1 stream position");
            stream.Position = 0;
            using (var r = new BinaryReader(stream))
            {
                Check(BitConverter.ToString(r.ReadBytes(14)) ==
                    "4D-54-68-64-00-00-00-06-00-01-00-05-01-E0", "Type 1, five tracks, 480 PPQ");
                CheckMultiTrack(r, 19200, null, 0, -1);
                CheckMultiTrack(r, 19200, "Gesang", 1, 53, empty ? new int[0] :
                    new[] { 99,60,1, 320,60,0 });
                CheckMultiTrack(r, 19200, "Bass", 2, 33, empty ? new int[0] :
                    new[] { 0,36,112, 240,36,0, 240,36,88, 480,36,0 });
                CheckMultiTrack(r, 19200, "Begleitung", 3, 4, empty ? new int[0] :
                    new[] { 96,60,77, 96,67,69, 576,60,0, 672,67,0 });
                CheckMultiTrack(r, 19200, "Schlagzeug", 10, -1, empty ? new int[0] :
                    new[] { 17280,36,127, 17328,36,0, 17328,36,60, 17366,36,0, 19199,42,58, 19200,42,0 });
                Check(stream.Position == stream.Length, "No extra tracks");
            }
        }

        // Type 0 retains its original channel, velocities, tempo and byte layout.
        var single = new Note { Channel=10, Midi=60, Velocity=127, Start=0.1, End=0.2 };
        foreach (bool poly in new[] { false, true })
        using (var stream = new MemoryStream())
        {
            Midi.Write(stream, new[] { single }, 0.3, poly);
            Check(BitConverter.ToString(stream.ToArray()) ==
                "4D-54-68-64-00-00-00-06-00-00-00-01-01-E0-4D-54-72-6B-00-00-00-13-" +
                "00-FF-51-03-07-A1-20-60-90-3C-" + (poly ? "68" : "60") + "-60-80-3C-00-60-FF-2F-00",
                "Type 0 bytes");
        }

        foreach (Note invalid in new[] {
            new Note { Channel=4, Midi=60, End=1, Velocity=96 },
            new Note { Channel=1, Midi=128, End=1, Velocity=96 },
            new Note { Channel=3, Midi=60, End=1, Velocity=0 },
            new Note { Channel=2, Midi=60, End=1, Velocity=128 },
            new Note { Channel=10, Midi=36, End=double.NaN, Velocity=78 }
        })
        using (var stream = new MemoryStream())
        {
            try { Midi.WriteMulti(stream, new[] { notes[1], invalid }, 1); throw new Exception("Invalid MIDI accepted"); }
            catch (ArgumentException) { Check(stream.Length == 0, "Invalid events must not produce partial MIDI"); }
        }
    }

    static void DrumDetection()
    {
        foreach (int rate in new[] { 8000, 44100, 48000 })
        {
            foreach (double hz in new[] { 0.0, 50.0, 110.0, 440.0, 3300.0 })
            {
                Make(t => hz == 0 ? 0 : 0.05 + Tone(t, hz), rate: rate);
                Check(Drums.Detect(Wave.Load(path, true)).Count == 0, "Held tone as drum " + hz);
            }
            // Alternating low bursts, noisy snare body and a short treble burst.
            // Opposite stereo channels exercise the side signal in isolation.
            var noise = new Random(753);
            Make(t => {
                if (t < 0.18) return Tone(t, 76)*Math.Exp(-22*t);
                if (t < 0.36) return 0.4*Tone(t, 76)*Math.Exp(-22*(t-0.18));
                if (t < 0.60) return (0.45*Tone(t, 920) + 0.6*(noise.NextDouble()-0.5))*
                    Math.Exp(-34*(t-0.36));
                return Tone(t, 3400)*Math.Exp(-44*(t-0.60));
            }, seconds: 0.8, rate: rate, stereo: -1);
            var hits = Drums.Detect(Wave.Load(path, true));
            Check(hits.Count == 4, "Drum count at " + rate + " Hz, got " + hits.Count);
            int[] keys = { 36, 36, 38, 42 };
            double[] starts = { 0, 0.18, 0.36, 0.60 };
            for (int i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                Check(hit.Channel == 10 && hit.Midi == keys[i] && Math.Abs(hit.Start-starts[i]) <= 0.02,
                    "Drum class or onset " + i);
                Check(hit.Velocity >= 1 && hit.Velocity <= 127 && hit.Duration > 0 && hit.End <= 0.8,
                    "Drum dynamics or duration");
            }
            Check(hits[0].Velocity > hits[1].Velocity, "Kick dynamics");
            Make(t => t < 0.56 ? 0 : Tone(t, 3400)*Math.Exp(-80*(t-0.56)), rate: rate);
            hits = Drums.Detect(Wave.Load(path, true));
            Check(hits.Count == 1 && hits[0].Midi == 42 && hits[0].End <= 0.6, "Late hi-hat");
            Make(t => t < 0.56 ? 0 : Tone(t, 3400), rate: rate);
            Check(Drums.Detect(Wave.Load(path, true)).Count == 0, "Held tone at the end");
        }
    }

    static void Stem(string dir, string name, Func<double,double> signal, int rate = 44100,
                     double seconds = 0.6, int stereo = 0)
    {
        Make(signal, seconds: seconds, rate: rate, stereo: stereo);
        File.Copy(path, Path.Combine(dir, name + ".wav"), true);
    }

    static void MultiAnalysis()
    {
        string original = path + ".wav", dir = Separation.DefaultTarget(original);
        Directory.CreateDirectory(dir);
        string csv = Path.Combine(dir, "all.csv"), midi = Path.Combine(dir, "all.mid");
        try
        {
            Make(t => 0);
            File.Copy(path, original);
            try { new Arrangement(dir); throw new Exception("Missing stems accepted"); }
            catch (FileNotFoundException) { checks++; }
            foreach (string name in Separation.Names) Stem(dir, name, t => 0);
            var a = new Arrangement(dir);
            Check(a.Notes.Count == 0 && a.Duration == 0.6, "Silent arrangement");
            Check(Arrangement.Resolve(original) == dir && Arrangement.Resolve(dir) == dir, "Lookup");
            File.SetLastWriteTimeUtc(original, DateTime.UtcNow.AddMinutes(2));
            try { Arrangement.Resolve(original); throw new Exception("Stale stems accepted"); }
            catch (InvalidDataException) { checks++; }
            Stem(dir, "bass", t => 0, 48000);
            try { new Arrangement(dir); throw new Exception("Different rates accepted"); }
            catch (InvalidDataException) { checks++; }
            Stem(dir, "bass", t => 0, seconds: 0.59);
            try { new Arrangement(dir); throw new Exception("Different lengths accepted"); }
            catch (InvalidDataException) { checks++; }

            // Both a quiet bass copy and inverted ringing from the drum stem.
            Stem(dir, "bass", t => Tone(t, 110));
            Stem(dir, "other", t => 0.1*Tone(t, 110));
            Stem(dir, "drums", t => Tone(t, 185));
            Stem(dir, "vocals", t => -0.2*Tone(t, 185));
            a = new Arrangement(dir);
            Check(a.Removed == 2 && a.Notes.Count == 1 && a.Notes[0].Channel == 2 &&
                  a.Notes[0].Midi == 45, "Coherent leaks");
            // Same pitch, different phase or spatial position: keep both.
            Stem(dir, "vocals", t => 0.1*Tone(t+0.25/110, 110));
            Stem(dir, "drums", t => Tone(t, 72)*Math.Exp(-22*t));
            Stem(dir, "other", t => 0.1*Tone(t, 110), stereo: -1);
            a = new Arrangement(dir);
            Check(a.Removed == 0 && a.Notes.Count == 4, "Independent unisons");
            foreach (int channel in new[] { 1, 2, 3, 10 })
                Check(a.Notes.Exists(n => n.Channel == channel && n.Midi == (channel == 10 ? 36 : 45)
                    && n.Velocity >= 1 && n.Velocity <= 127), "Part " + channel);
            Check(a.Notes.Find(n => n.Channel == 2).Velocity > a.Notes.Find(n => n.Channel == 1).Velocity,
                "Relative dynamics");
            a.Save(csv);
            string[] rows = File.ReadAllLines(csv);
            Check(rows.Length == 5 && rows[0].Contains(";Spur;Kanal;") &&
                Array.Exists(rows, x => x.Contains(";Schlagzeug;10;Kick;36;") && x.EndsWith(";;")) &&
                Array.Exists(rows, x => x.Contains(";Bass;2;A2;45;") && x.Contains("110,")), "Combined CSV");
            a.Save(midi);
            Check(File.ReadAllBytes(midi)[9] == 1, "Combined MIDI");
            try { a.Save(midi); throw new Exception("Overwrote MIDI"); }
            catch (IOException) { checks++; }
            try { a.Save(original); throw new Exception("Invalid extension accepted"); }
            catch (ArgumentException) { checks++; }

            // Same short A4 in two recordings. It either rises out of an
            // existing A3 partial or is played independently from silence.
            foreach (bool independent in new[] {true, false})
            {
                Stem(dir, "other", t => 0.6*(Tone(t,220)+Tone(t,440)*
                    (t >= 0.24 && t < 0.42 ? 0.14 : independent ? 0 : 0.07)));
                var raw = new Arrangement(dir, false);
                var clean = new Arrangement(dir);
                Check(raw.Notes.FindAll(n => n.Channel == 3).Count == 2 &&
                      raw.Harmonics+raw.Fragments+raw.Sustains == 0, "Original arrangement");
                Check(clean.Harmonics == (independent ? 0 : 1) &&
                      clean.Notes.Exists(n => n.Channel == 3 && n.Midi == 69) == independent &&
                      clean.Notes.Exists(n => n.Channel == 3 && n.Midi == 57), "Cleaned arrangement");
                Check(clean.Notes.Count == raw.Notes.Count-clean.Harmonics, "Event accounting");
                foreach (Note n in raw.Notes)
                    if (n.Channel != 3)
                        Check(clean.Notes.Exists(m => m.Channel == n.Channel && m.Midi == n.Midi &&
                              m.Start == n.Start && m.End == n.End && m.Velocity == n.Velocity &&
                              m.Hz == n.Hz), "Unchanged stem " + n.Track);
            }
        }
        finally
        {
            File.Delete(original);
            File.Delete(csv);
            File.Delete(midi);
            foreach (string name in Separation.Names) File.Delete(Path.Combine(dir, name + ".wav"));
            Directory.Delete(dir);
        }

        foreach (bool pause in new[] { true, false })
        {
            Make(t => pause && t >= 0.22 && t < 0.26 ? 0 : Tone(t, 440));
            var notes = new System.Collections.Generic.List<Note> {
                new Note { Midi=69, Hz=440, Start=0, End=0.22 },
                new Note { Midi=69, Hz=440, Start=0.26, End=0.58 }
            };
            int joined = Arrangement.JoinSustains(Wave.Load(path), notes);
            Check(pause ? joined == 0 && notes.Count == 2 :
                  joined == 1 && notes.Count == 1 && notes[0].End == 0.58, "Gap and sustain");
        }
    }

    // Feed the post-processor known detector candidates. This isolates short
    // spectral fragments from changes in the first-pass FFT peak picker.
    static Note Candidate(int key, double start, double end, double level)
    {
        return new Note { Channel=3, Midi=key, Start=start, End=end, LevelDb=level,
                          Hz=440*Math.Pow(2, (key-69)/12.0), Velocity=72 };
    }

    static void Cleanup()
    {
        int harmonics, fragments;
        foreach (int rate in new[] {8000, 44100, 48000, 96000})
            foreach (double gain in new[] {1.0, 0.125})
            {
                foreach (string kind in new[] {"overtone", "attack", "repeat", "stereo", "held", "start", "balanced"})
                {
                    bool stereo = kind == "stereo";
                    Func<double,double> high = t => gain*0.1*Key(t, 69) * (
                        kind == "attack" && t<0.24 || kind == "repeat" && t>=0.20 && t<0.24 ? 0 : 1);
                    Make(t => gain*0.6*Key(t,57) + (stereo ? 0 : high(t)),
                        rate:rate, stereo:stereo ? 1 : 0, right:high);
                    var upper = Candidate(69, kind == "start" ? 0 : 0.24,
                        kind == "held" ? 0.58 : kind == "start" ? 0.12 : 0.36, kind == "balanced" ? -12 : -24);
                    var root = Candidate(57, 0, 0.6, -9);
                    var notes = new System.Collections.Generic.List<Note> { root, upper };
                    Accompaniment.Filter(Wave.Load(path,true),notes,out harmonics,out fragments);
                    bool remove = kind == "overtone";
                    Check(harmonics == (remove ? 1 : 0) && fragments == 0 &&
                          notes.Contains(root) && notes.Contains(upper) != remove, "Octave " + kind + " at " + rate);
                }

                foreach (string kind in new[] {"semitone", "passing", "isolated", "weak", "strong"})
                {
                    int key = kind == "weak" || kind == "strong" ? 76 : 70;
                    Make(t => gain*(0.42*Key(t,69) + 0.28*Key(t,62) + 0.22*Key(t,66) +
                        (kind == "passing" && t<0.24 ? 0 : 0.07*Key(t,key))), rate:rate);
                    var notes = new System.Collections.Generic.List<Note>();
                    if (kind != "isolated")
                    {
                        notes.Add(Candidate(69,0,0.6,-12));
                        notes.Add(Candidate(62,0,0.6,-16));
                        notes.Add(Candidate(66,0,0.6,-18));
                    }
                    var note = Candidate(key,0.24,0.36,kind == "strong" ? -14 : -28);
                    notes.Add(note);
                    Accompaniment.Filter(Wave.Load(path),notes,out harmonics,out fragments);
                    bool remove = kind == "semitone" || kind == "weak";
                    Check(harmonics == 0 && fragments == (remove ? 1 : 0) &&
                          notes.Contains(note) != remove, "Chord " + kind + " at " + rate);
                }
            }

        foreach (string kind in new[] {"sustain", "rest", "attack", "stereo", "full", "detuned", "long"})
        {
            double restart = kind == "long" ? 0.32 : 0.30;
            Make(t => Tone(t,440)*(kind == "rest" && t>=0.24 && t<restart ||
                kind == "stereo" && t>=0.27 ? 0 : kind == "attack" && t<restart ? 0.25 : 1),
                stereo:kind == "stereo" ? 1 : 0, right:t => t<0.27 ? 0 : Tone(t,440));
            var before = Candidate(69,0,0.24,-18);
            var after = Candidate(69,restart,0.60,-10);
            after.Velocity = 95;
            if (kind == "detuned") after.Hz = 448;
            var notes = new System.Collections.Generic.List<Note> { before };
            if (kind == "full")
                for (int i=0; i<6; i++) notes.Add(Candidate(50+i,0.24,0.4,-12));
            notes.Add(after);
            int joined = Arrangement.JoinSustains(Wave.Load(path,true),notes,true);
            Check(kind == "sustain" ? joined == 1 && notes.Count == 1 && before.Start == 0 &&
                before.End == 0.6 && before.Velocity == 95 && before.LevelDb == -10 :
                joined == 0 && before.End == 0.24 && notes.Contains(after), "Extra join " + kind);
        }
    }

    static void Run()
    {
        foreach (int rate in new[] {8000, 11025, 16000, 22050, 44100, 48000, 96000, 192000})
            for (int midi = 33; midi <= 93; midi++)
            {
                double hz = 440 * Math.Pow(2, (midi - 69) / 12.0);
                Make(t => Tone(t, hz), rate: rate);
                Single(hz);
                Check(new Analysis(path).Notes[0].Midi == midi, "Key " + midi + " at " + rate);
            }
        foreach (int bits in new[] {8, 16, 24, 32})
            foreach (int stereo in new[] {-1, 0, 1})
            {
                Make(t => Tone(t, 440), bits: bits, stereo: stereo, extensible: bits == 24);
                Single(440);
            }
        Make(t => Tone(t, 445), bits: 32, fp: true, stereo: 1, extensible: true);
        Single(445);
        var detuned = new Analysis(path).Notes[0];
        Check(detuned.Midi == 69 && detuned.Name == "A4" && Math.Abs(detuned.Cents - 19.56) < 1, "Tuning");
        Make(t => Tone(t, 220) * 0.6 + Tone(t, 440) * 0.9, bits: 32, fp: true);
        Single(220);
        Make(t => Math.Sign(Tone(t, 220)) * 0.65);
        Single(220);
        // A held note with 5 Hz vibrato and about +/-55 cents of pitch travel.
        Make(t => 0.55 * Math.Sin(2*Math.PI*440*t + 2.8 * Math.Sin(2*Math.PI*5*t)));
        Single(440);
        var noise = new Random(651);
        Make(t => 0.12 + Tone(t, 196) + 0.06*(noise.NextDouble() - 0.5));
        Single(196);
        Make(t => 0);
        Check(new Analysis(path).Notes.Count == 0, "Silence");
        Make(t => 0.25);
        Check(new Analysis(path).Notes.Count == 0, "DC");
        var random = new Random(65);
        Make(t => random.NextDouble() - 0.5);
        Check(new Analysis(path).Notes.Count == 0, "Noise");
        Make(t => Tone(t, 440), seconds: 0.04);
        Check(new Analysis(path).Notes.Count == 0, "Too short");
        Make(t => t < 0.1 || (t >= 0.4 && t < 0.52) || t >= 1.1 ? 0 : Tone(t, t < 0.8 ? 440 : 330),
             seconds: 1.2);
        var analysis = new Analysis(path);
        var notes = analysis.Notes;
        analysis.WriteCsv(Console.Out);
        Check(notes.Count == 3, "Rest and legato");
        double[] starts = {0.1, 0.52, 0.8}, ends = {0.4, 0.8, 1.1};
        for (int i = 0; i < notes.Count; i++)
        {
            Check(notes[i].Midi == (i == 2 ? 64 : 69), "MIDI note");
            Check(Math.Abs(notes[i].Start - starts[i]) <= 0.03, "Start " + i);
            Check(Math.Abs(notes[i].End - ends[i]) <= 0.03, "End " + i);
            if (i > 0) Check(notes[i-1].End <= notes[i].Start, "Overlap");
        }
        analysis.Save(path + ".csv");
        Check(File.ReadAllText(path + ".csv").Contains(";A4;69;440,"), "German CSV");
        try { analysis.Save(path); throw new Exception("Overwrote input"); }
        catch (IOException) { checks++; }
        Check(new Analysis(path).Notes.Count == 3, "Original preserved");
        byte[] data = File.ReadAllBytes(path);
        Array.Resize(ref data, data.Length - 4);
        File.WriteAllBytes(path, data); Reject();
        File.WriteAllBytes(path, new byte[24]); Reject();
        Make(t => double.NaN, bits: 32, fp: true); Reject();
        Make(t => 0, seconds: 0); Reject();
        Make(t => 0, rate: 4000); Reject();
        Stage1b();
        Stage1c();
        BassSegmentation();
        HarmonicSeparation();
        DrumDetection();
        MultiMidi();
        MultiAnalysis();
        Cleanup();
    }

    static int Main()
    {
        path = Path.GetTempFileName();
        try { Run(); Console.WriteLine("OK: {0} checks", checks); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".csv");
            File.Delete(path + ".MID");
            File.Delete(path + ".midi");
        }
    }
}
