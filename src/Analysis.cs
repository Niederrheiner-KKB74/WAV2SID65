using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wav2Sid65
{
    public sealed class Analysis
    {
        public readonly List<Note> Notes;
        public readonly string Summary;

        public readonly bool Polyphonic;
        public readonly double Duration;

        public Analysis(string path, bool polyphonic = false)
        {
            Polyphonic = polyphonic;
            Wave wave = Wave.Load(path, polyphonic);
            Duration = wave.Seconds;
            Notes = polyphonic ? PolyPitch.Detect(wave) : Pitch.Detect(wave);
            Summary = string.Format(CultureInfo.GetCultureInfo("de-DE"),
                "{0:F3} s   |   {1} Hz   |   {2} Bit {3}   |   {4}   |   {5}",
                wave.Seconds, wave.SampleRate, wave.Bits, wave.FloatingPoint ? "Float" : "PCM",
                wave.ChannelMode, Notes.Count == 0 ? "Keine stabile Note erkannt" :
                Notes.Count == 1 ? "1 Note" : Notes.Count + " Noten");
        }

        public void WriteCsv(TextWriter writer)
        {
            writer.WriteLine("Start_s;Ende_s;Dauer_s;Note;MIDI;Frequenz_Hz;Cent;" +
                (Polyphonic ? "Pegel_dBFS" : "Periodizitaet"));
            foreach (Note note in Notes)
                writer.WriteLine(string.Format(CultureInfo.GetCultureInfo("de-DE"),
                    "{0:F3};{1:F3};{2:F3};{3};{4};{5:F2};{6:F1};{7:F3}",
                    note.Start, note.End, note.Duration, note.Name, note.Midi,
                    note.Hz, note.Cents, Polyphonic ? note.LevelDb : note.Periodicity));
        }

        public void Save(string path)
        {
            // CreateNew protects existing exports and the input even for identical paths.
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".mid" || extension == ".midi")
                    Midi.Write(stream, Notes, Duration, Polyphonic);
                else
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                        WriteCsv(writer);
            }
        }
    }
}
