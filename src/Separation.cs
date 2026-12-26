using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace Wav2Sid65
{
    static class Separation
    {
        public static readonly string[] Names = { "vocals", "bass", "drums", "other" };
        static readonly string Root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        static readonly string Python = Path.Combine(Root, @".ki\env\Scripts\python.exe");
        static readonly string Script = Path.Combine(Root, @"ai\separate.py");

        public static bool Installed
        {
            get { return File.Exists(Python) && File.Exists(Script) && File.Exists(Path.Combine(Root, @".ki\ready-1c")); }
        }

        public static string DefaultTarget(string path)
        {
            return Path.ChangeExtension(Path.GetFullPath(path), ".spuren");
        }

        public static string Run(string source, string destination, IProgress<int> progress, CancellationToken token)
        {
            string path = Path.GetFullPath(source);
            if (!File.Exists(path)) throw new FileNotFoundException("WAV-Datei nicht gefunden.", path);
            if (!Installed)
                throw new InvalidOperationException("Bitte zuerst KI-einrichten.cmd im Projektordner ausführen.");
            return Publish(destination, delegate(string temp) {
                RunWorker(path, temp, progress, token);
                token.ThrowIfCancellationRequested();
            });
        }

        // Publish by a single same-volume rename. Do not remove any unknown files.
        internal static string Publish(string destination, Action<string> produce)
        {
            string target = Path.GetFullPath(destination).TrimEnd('\\', '/');
            if (File.Exists(target) || Directory.Exists(target))
                throw new IOException("Ziel existiert bereits. Bitte einen neuen Ordnernamen wählen.");
            string parent = Path.GetDirectoryName(target);
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Zielverzeichnis fehlt.");
            string temp = Path.Combine(parent, ".wav2sid65-" + Guid.NewGuid().ToString("N"));
            try
            {
                produce(temp);
                long length = 0;
                foreach (string name in Names)
                {
                    string file = Path.Combine(temp, name + ".wav");
                    using (var r = new BinaryReader(File.OpenRead(file)))
                    {
                        long bytes = r.BaseStream.Length;
                        // Our Python wave writer always emits canonical 44-byte PCM headers.
                        if (bytes <= 44 || (bytes-44)%4 != 0 || (length != 0 && length != bytes) ||
                            r.ReadUInt32() != 0x46464952 || r.ReadUInt32() != bytes-8 ||
                            r.ReadUInt32() != 0x45564157 || r.ReadUInt32() != 0x20746d66 ||
                            r.ReadUInt32() != 16 || r.ReadUInt16() != 1 || r.ReadUInt16() != 2 ||
                            r.ReadUInt32() != 44100 || r.ReadUInt32() != 176400 ||
                            r.ReadUInt16() != 4 || r.ReadUInt16() != 16 ||
                            r.ReadUInt32() != 0x61746164 || r.ReadUInt32() != bytes-44)
                            throw new InvalidDataException("Unvollständige oder ungültige Spur: " + name);
                        length = bytes;
                    }
                }
                Directory.Move(temp, target);
                return target;
            }
            finally
            {
                if (Directory.Exists(temp))
                {
                    foreach (string name in Names) File.Delete(Path.Combine(temp, name + ".wav"));
                    Directory.Delete(temp, false);
                }
            }
        }

        static void RunWorker(string source, string temp, IProgress<int> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo {
                FileName = Python, WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                Arguments = "-I -X utf8 -u \"" + Script + "\" \"" + source + "\" \"" + temp + "\"",
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = new Process { StartInfo = info })
            {
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    int percent;
                    if (progress != null && e.Data != null && e.Data.StartsWith("PROGRESS ") &&
                        int.TryParse(e.Data.Substring(9), out percent))
                        progress.Report(percent);
                };
                process.Start();
                var errors = process.StandardError.ReadToEndAsync();
                process.BeginOutputReadLine();
                string cancel = temp + ".stop";
                try
                {
                    while (!process.WaitForExit(250))
                        if (token.IsCancellationRequested && !File.Exists(cancel))
                            File.WriteAllText(cancel, "");
                    process.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0)
                    {
                        string message = errors.Result.Trim();
                        if (message.Length > 800) message = message.Substring(message.Length-800);
                        throw new InvalidOperationException("KI-Trennung fehlgeschlagen. " + message);
                    }
                }
                finally { File.Delete(cancel); }
            }
        }
    }
}
