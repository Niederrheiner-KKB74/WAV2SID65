using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wav2Sid65
{
    // Standard MIDI File type 0, one track and channel. Use absolute sample-derived
    // times before converting to deltas, so rounding cannot accumulate over a song.
    public static class Midi
    {
        const int Ppq = 480;
        struct Event
        {
            public int Tick, Key, Velocity;
        }

        static int Tick(double seconds) { return (int)Math.Round(seconds * Ppq * 2); }

        static void BigEndian(BinaryWriter w, int value, int bytes)
        {
            for (int i = bytes-1; i >= 0; i--) w.Write((byte)(value >> (8*i)));
        }

        static void Delta(BinaryWriter w, int value)
        {
            int shift = 0;
            while ((value >> (shift+7)) != 0) shift += 7;
            for (; shift > 0; shift -= 7) w.Write((byte)(128 | ((value >> shift) & 127)));
            w.Write((byte)(value & 127));
        }

        public static void Write(Stream stream, IList<Note> notes, double duration, bool polyphonic)
        {
            var events = new List<Event>();
            double loudest = -120;
            foreach (Note n in notes) loudest = Math.Max(loudest, n.LevelDb);
            foreach (Note n in notes)
            {
                int start = Tick(n.Start);
                int velocity = polyphonic ? Math.Max(24, 104 + (int)Math.Round((n.LevelDb-loudest)*2)) : 96;
                events.Add(new Event { Tick = start, Key = n.Midi, Velocity = velocity });
                events.Add(new Event { Tick = Math.Max(start+1, Tick(n.End)), Key = n.Midi });
            }
            events.Sort(delegate(Event a, Event b) {
                if (a.Tick != b.Tick) return a.Tick.CompareTo(b.Tick);
                // Release before retrigger at identical times.
                if ((a.Velocity == 0) != (b.Velocity == 0)) return a.Velocity == 0 ? -1 : 1;
                return a.Key.CompareTo(b.Key);
            });

            using (var w = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                w.Write(Encoding.ASCII.GetBytes("MThd"));
                BigEndian(w, 6, 4);
                BigEndian(w, 0, 2);
                BigEndian(w, 1, 2);
                BigEndian(w, Ppq, 2);
                w.Write(Encoding.ASCII.GetBytes("MTrk"));
                long lengthPos = stream.Position;
                BigEndian(w, 0, 4);
                w.Write(new byte[] { 0, 0xff, 0x51, 3, 0x07, 0xa1, 0x20 }); // 500000 us per beat
                int previous = 0;
                foreach (Event ev in events)
                {
                    Delta(w, ev.Tick - previous);
                    w.Write((byte)(ev.Velocity == 0 ? 0x80 : 0x90));
                    w.Write((byte)ev.Key);
                    w.Write((byte)ev.Velocity);
                    previous = ev.Tick;
                }
                Delta(w, Math.Max(0, Tick(duration) - previous));
                w.Write(new byte[] { 0xff, 0x2f, 0 });
                long end = stream.Position;
                stream.Position = lengthPos;
                BigEndian(w, (int)(end-lengthPos-4), 4);
                stream.Position = end;
            }
        }
    }
}
