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
                     int bits = 16, bool fp = false, int stereo = 0, bool extensible = false)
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
                if (channels == 2) Sample(w, stereo * x, bits, fp);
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
    }

    static int Main()
    {
        path = Path.GetTempFileName();
        try { Run(); Console.WriteLine("OK: {0} checks", checks); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { File.Delete(path); File.Delete(path + ".csv"); }
    }
}
