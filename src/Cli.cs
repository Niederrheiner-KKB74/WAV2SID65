using System;
using System.IO;
using System.Threading;

namespace Wav2Sid65
{
    static class Cli
    {
        static int Main(string[] args)
        {
            if ((args.Length == 2 || args.Length == 3) && args[0] == "--separate")
            {
                using (var cancel = new CancellationTokenSource())
                {
                    Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e) {
                        e.Cancel = true;
                        cancel.Cancel();
                    };
                    try
                    {
                        string target = args.Length == 3 ? args[2] : Separation.DefaultTarget(args[1]);
                        var progress = new Progress<int>(p => Console.Error.WriteLine("Demucs {0} %", p));
                        Console.WriteLine(Separation.Run(args[1], target, progress, cancel.Token));
                        return 0;
                    }
                    catch (OperationCanceledException) { Console.Error.WriteLine("Abgebrochen."); return 1; }
                    catch (Exception e) { Console.Error.WriteLine("Fehler: " + e.Message); return 1; }
                }
            }
            bool poly = args.Length > 0 && args[0] == "--poly";
            bool raw = args.Length > 0 && args[0] == "--multi-raw";
            bool multi = raw || (args.Length > 0 && args[0] == "--multi");
            int first = poly || multi ? 1 : 0;
            bool help = args.Length == 1 && (args[0] == "--help" || args[0] == "/?");
            if (help || args.Length <= first || args.Length > first+2 || args[first].StartsWith("--"))
            {
                Console.Error.WriteLine("WAV2SID65-CLI.exe [--poly] Aufnahme.wav [NeueDatei.mid|NeueDatei.csv]");
                Console.Error.WriteLine("WAV2SID65-CLI.exe --separate Aufnahme.wav [NeuerSpurordner]");
                Console.Error.WriteLine("WAV2SID65-CLI.exe --multi Spurordner|Aufnahme.wav [NeueDatei.mid|NeueDatei.csv]");
                Console.Error.WriteLine("WAV2SID65-CLI.exe --multi-raw Spurordner|Aufnahme.wav [NeueDatei.mid|NeueDatei.csv]");
                Console.Error.WriteLine("--multi bereinigt die Begleitung. --multi-raw behält die Begleitung aus Stage 1e bei.");
                return help ? 0 : 2;
            }
            try
            {
                if (multi)
                {
                    var arrangement = new Arrangement(Arrangement.Resolve(args[first]), !raw);
                    Console.Error.WriteLine(arrangement.Summary);
                    if (!raw) Console.Error.WriteLine(arrangement.CleanupSummary);
                    if (args.Length == first+2) arrangement.Save(args[first+1]);
                    else arrangement.WriteCsv(Console.Out);
                    return 0;
                }
                var result = new Analysis(args[first], poly);
                Console.Error.WriteLine(result.Summary);
                if (args.Length == first+2) result.Save(args[first+1]);
                else result.WriteCsv(Console.Out);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("Fehler: " + e.Message);
                return 1;
            }
        }
    }
}
