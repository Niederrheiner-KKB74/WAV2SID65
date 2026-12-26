using System;
using System.IO;

namespace Wav2Sid65
{
    static class Cli
    {
        static int Main(string[] args)
        {
            bool poly = args.Length > 0 && args[0] == "--poly";
            int first = poly ? 1 : 0;
            bool help = args.Length == 1 && (args[0] == "--help" || args[0] == "/?");
            if (help || args.Length <= first || args.Length > first+2 || args[first].StartsWith("--"))
            {
                Console.Error.WriteLine("WAV2SID65-CLI.exe [--poly] Aufnahme.wav [NeueDatei.mid|NeueDatei.csv]");
                return help ? 0 : 2;
            }
            try
            {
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
