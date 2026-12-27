using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wav2Sid65
{
    // Round absolute times before deriving deltas so rounding cannot accumulate.
    public static class Midi
    {
        const int Ppq = 480;

        struct Event
        {
            public int Tick, Key, Velocity;
        }

        sealed class Part
        {
            public readonly string Name;
            public readonly int Channel, Program;

            public Part(string name, int channel, int program = -1)
            {
                Name = name;
                Channel = channel;
                Program = program;
            }
        }

        // Channels are one-based, GM programs zero-based. Leave the drum kit alone.
        static readonly Part[] Parts = {
            new Part("Gesang", 1, 53), new Part("Bass", 2, 33),
            new Part("Begleitung", 3, 4), new Part("Schlagzeug", 10)
        };

        static int PartIndex(int channel)
        {
            for (int i = 0; i < Parts.Length; i++)
                if (Parts[i].Channel == channel) return i;
            return -1;
        }

        internal static string TrackName(int channel)
        {
            int index = PartIndex(channel);
            return index < 0 ? "" : Parts[index].Name;
        }

        static int Tick(double seconds) { return (int)Math.Round(seconds * Ppq * 2); }

        static void BigEndian(BinaryWriter w, int value, int bytes)
        {
            for (int i = bytes-1; i >= 0; i--) w.Write((byte)(value >> (8*i)));
        }

        static void Delta(BinaryWriter w, int value)
        {
            if (value < 0 || value > 0x0fffffff) throw new ArgumentOutOfRangeException("value");
            int shift = 0;
            while ((value >> (shift+7)) != 0) shift += 7;
            for (; shift > 0; shift -= 7) w.Write((byte)(128 | ((value >> shift) & 127)));
            w.Write((byte)(value & 127));
        }

        static void Header(BinaryWriter w, int tracks)
        {
            w.Write(Encoding.ASCII.GetBytes("MThd"));
            BigEndian(w, 6, 4);
            BigEndian(w, tracks == 1 ? 0 : 1, 2);
            BigEndian(w, tracks, 2);
            BigEndian(w, Ppq, 2);
        }

        static void AddNote(List<Event> events, Note n, int velocity, int limit = int.MaxValue)
        {
            // Reserve a tick even for a short hit that rounds to the very end.
            int start = Math.Min(Tick(n.Start), limit-1);
            int end = Math.Min(Math.Max(start+1, Tick(n.End)), limit);
            events.Add(new Event { Tick = start, Key = n.Midi, Velocity = velocity });
            events.Add(new Event { Tick = end, Key = n.Midi });
        }

        // A null part carries tempo, either alone (format 1) or with the notes (format 0).
        static void WriteTrack(BinaryWriter w, List<Event> events, int endTick, Part part = null)
        {
            events.Sort(delegate(Event a, Event b) {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                // Release before retrigger at identical times.
                if ((a.Velocity == 0) != (b.Velocity == 0)) return a.Velocity == 0 ? -1 : 1;
                return a.Key.CompareTo(b.Key);
            });

            w.Write(Encoding.ASCII.GetBytes("MTrk"));
            long lengthPos = w.BaseStream.Position;
            BigEndian(w, 0, 4);
            int channel = part == null ? 0 : part.Channel - 1;
            if (part == null)
                w.Write(new byte[] { 0, 0xff, 0x51, 3, 0x07, 0xa1, 0x20 }); // 500000 us per beat
            else
            {
                byte[] name = Encoding.ASCII.GetBytes(part.Name);
                w.Write(new byte[] { 0, 0xff, 3 });
                Delta(w, name.Length);
                w.Write(name);
                if (part.Program >= 0)
                    w.Write(new byte[] { 0, (byte)(0xc0 | channel), (byte)part.Program });
            }
            int previous = 0;
            foreach (Event ev in events)
            {
                Delta(w, ev.Tick - previous);
                w.Write((byte)((ev.Velocity == 0 ? 0x80 : 0x90) | channel));
                w.Write((byte)ev.Key);
                w.Write((byte)ev.Velocity);
                previous = ev.Tick;
            }
            Delta(w, Math.Max(0, endTick - previous));
            w.Write(new byte[] { 0xff, 0x2f, 0 });
            long end = w.BaseStream.Position;
            w.BaseStream.Position = lengthPos;
            BigEndian(w, (int)(end-lengthPos-4), 4);
            w.BaseStream.Position = end;
        }

        public static void Write(Stream stream, IList<Note> notes, double duration, bool polyphonic)
        {
            var events = new List<Event>();
            double loudest = -120;
            foreach (Note n in notes) loudest = Math.Max(loudest, n.LevelDb);
            foreach (Note n in notes)
            {
                int velocity = polyphonic ? Math.Max(24, 104 + (int)Math.Round((n.LevelDb-loudest)*2)) : 96;
                AddNote(events, n, velocity);
            }
            using (var w = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                Header(w, 1);
                WriteTrack(w, events, Tick(duration));
            }
        }

        public static void WriteMulti(Stream stream, IList<Note> notes, double duration)
        {
            if (!(duration >= 0 && duration * Ppq * 2 <= 0x0fffffff))
                throw new ArgumentOutOfRangeException("duration");
            int endTick = Math.Max(notes.Count == 0 ? 0 : 1, Tick(duration));
            var tracks = new List<Event>[Parts.Length];
            for (int i = 0; i < tracks.Length; i++) tracks[i] = new List<Event>();
            foreach (Note n in notes)
            {
                int i = PartIndex(n.Channel);
                if (i < 0 || n.Midi < 0 || n.Midi > 127 || n.Velocity < 1 || n.Velocity > 127 ||
                    !(n.Start >= 0 && n.Start < n.End && n.End <= duration + 1e-9))
                    throw new ArgumentException("Ungültige MIDI-Note oder Spur.", "notes");
                AddNote(tracks[i], n, n.Velocity, endTick);
            }
            using (var w = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                Header(w, 1 + tracks.Length);
                WriteTrack(w, new List<Event>(), endTick);
                for (int i = 0; i < tracks.Length; i++)
                    WriteTrack(w, tracks[i], endTick, Parts[i]);
            }
        }
    }
}
