using System;
using System.IO;

namespace Wav2Sid65
{
    static class Cli
    {
        static int Main(string[] args)
        {
            bool help = args.Length == 1 && (args[0] == "--help" || args[0] == "/?");
            if (help || args.Length < 1 || args.Length > 2)
            {
                Console.Error.WriteLine("WAV2SID65-CLI.exe Aufnahme.wav [NeueDatei.csv]");
                return help ? 0 : 2;
            }
            try
            {
                var result = new Analysis(args[0]);
                Console.Error.WriteLine(result.Summary);
                if (args.Length == 2) result.Save(args[1]);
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
