using System;
using System.IO;
using System.Text;

namespace Wav2Sid65
{
    // Keep only the reduced analysis signal. The original file is always read-only.
    public sealed class Wave
    {
        public int SampleRate, Bits, Channels;
        public bool FloatingPoint;
        public double Seconds, AnalysisRate;
        public float[] Samples;
        public float[] Side;
        public string ChannelMode;
        bool preferSide;

        // Share the stronger signal with the monophonic detector. Keep both
        // channels available to compare stereo information across stems.
        internal Wave Mono()
        {
            if (Side == null) return this;
            var mono = (Wave)MemberwiseClone();
            if (preferSide) mono.Samples = Side;
            mono.Side = null;
            mono.ChannelMode = preferSide ? "Stereo (Differenz)" : "Stereo (Summe)";
            return mono;
        }

        public static Wave Load(string path, bool keepStereo = false)
        {
            using (var reader = new BinaryReader(File.OpenRead(path)))
                return Read(reader, keepStereo);
        }

        static string Tag(BinaryReader reader)
        {
            return Encoding.ASCII.GetString(reader.ReadBytes(4));
        }

        static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        static Wave Read(BinaryReader reader, bool keepStereo)
        {
            Stream stream = reader.BaseStream;
            Check(stream.Length >= 12 && Tag(reader) == "RIFF", "Keine RIFF-WAV-Datei.");
            long end = 8L + reader.ReadUInt32();
            Check(Tag(reader) == "WAVE" && end >= 12 && end <= stream.Length,
                  "Ungültiger oder unvollständiger WAVE-Header.");
            var wave = new Wave();
            long start = -1, length = 0;
            int align = 0;
            while (stream.Position + 8 <= end)
            {
                string id = Tag(reader);
                long size = reader.ReadUInt32();
                long next = stream.Position + size;
                Check(next <= end, "Unvollständiger WAV-Block.");
                if (id == "fmt ")
                {
                    Check(size >= 16 && align == 0, "Ungültiger Formatblock.");
                    int format = reader.ReadUInt16();
                    wave.Channels = reader.ReadUInt16();
                    wave.SampleRate = reader.ReadInt32();
                    reader.ReadUInt32(); // byte rate
                    align = reader.ReadUInt16();
                    wave.Bits = reader.ReadUInt16();
                    if (format == 0xfffe)
                    {
                        Check(size >= 40 && reader.ReadUInt16() >= 22, "Ungültiges WAV-Extensible-Format.");
                        reader.ReadUInt16(); // valid bits, left-aligned in the container
                        reader.ReadUInt32(); // speaker mask
                        Guid subtype = new Guid(reader.ReadBytes(16));
                        format = subtype == new Guid("00000001-0000-0010-8000-00aa00389b71") ? 1 :
                                 subtype == new Guid("00000003-0000-0010-8000-00aa00389b71") ? 3 : 0;
                    }
                    wave.FloatingPoint = format == 3;
                    int bits = wave.Bits;
                    Check((format == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32)) ||
                          (format == 3 && bits == 32), "Bitte PCM (8/16/24/32 Bit) oder Float32 verwenden.");
                    Check(wave.Channels == 1 || wave.Channels == 2, "Bitte Mono oder Stereo verwenden.");
                    Check(align == wave.Channels * bits / 8, "Inkonsistente WAV-Blockgröße.");
                    Check(wave.SampleRate >= 8000 && wave.SampleRate <= 192000,
                          "Unterstützte Abtastraten liegen zwischen 8 und 192 kHz.");
                }
                else if (id == "data")
                {
                    Check(start < 0, "Mehrere Datenblöcke werden nicht unterstützt.");
                    start = stream.Position;
                    length = size;
                }
                stream.Position = next + (size & 1);
            }
            Check(align > 0 && start >= 0 && length > 0 && length % align == 0,
                  "Fehlende, leere oder unvollständige WAV-Daten.");
            long frames = length / align;
            wave.Seconds = frames / (double)wave.SampleRate;
            Check(wave.Seconds <= 1800, "Bitte höchstens 30 Minuten pro Datei analysieren.");
            stream.Position = start;
            wave.Decode(reader, (int)frames, align, keepStereo);
            return wave;
        }

        float Value(byte[] data, int i)
        {
            if (FloatingPoint)
            {
                float value = BitConverter.ToSingle(data, i);
                Check(!float.IsNaN(value) && !float.IsInfinity(value), "Ungültiger Float-Samplewert.");
                return Math.Max(-1f, Math.Min(1f, value));
            }
            switch (Bits)
            {
                case 8: return (data[i] - 128) / 128f;
                case 16: return BitConverter.ToInt16(data, i) / 32768f;
                case 24: return ((data[i] << 8) | (data[i+1] << 16) | (data[i+2] << 24)) / 2147483648f;
                default: return BitConverter.ToInt32(data, i) / 2147483648f;
            }
        }

        void Decode(BinaryReader reader, int frames, int align, bool keepStereo)
        {
            // Integrate small groups before decimation. Preserve the exact effective rate.
            int step = Math.Max(1, (int)Math.Round(SampleRate / 11025.0));
            AnalysisRate = SampleRate / (double)step;
            Samples = new float[(frames + step - 1) / step];
            float[] side = Channels == 2 ? new float[Samples.Length] : null;
            double midPower = 0, sidePower = 0;
            int output = 0;
            while (frames > 0)
            {
                int count = Math.Min(frames, step * 4096);
                byte[] data = reader.ReadBytes(count * align);
                Check(data.Length == count * align, "WAV-Daten abgebrochen.");
                for (int i = 0; i < count; i += step)
                {
                    int n = Math.Min(step, count - i);
                    double left = 0, right = 0;
                    for (int j = i; j < i + n; j++)
                    {
                        left += Value(data, j * align);
                        if (side != null) right += Value(data, j * align + Bits / 8);
                    }
                    if (side == null) Samples[output] = (float)(left / n);
                    else
                    {
                        double m = (left + right) / (2 * n);
                        double s = (left - right) / (2 * n);
                        midPower += m * m;
                        sidePower += s * s;
                        Samples[output] = (float)m;
                        side[output] = (float)s;
                    }
                    output++;
                }
                frames -= count;
            }
            ChannelMode = Channels == 1 ? "Mono" : "Stereo (Summe)";
            if (keepStereo && side != null)
            {
                preferSide = sidePower > midPower;
                if (sidePower > 0) Side = side;
                ChannelMode = "Stereo";
            }
            else if (sidePower > midPower)
            {
                Samples = side;
                ChannelMode = "Stereo (Differenz)";
            }
        }
    }
}
