using System;

namespace TappoChest
{
    // No files are opened by the default tests. The optional --live check
    // only discovers an already running pet. It sends no input or requests.
    internal static class DiscoveryTests
    {
        static int total;
        const string Sample = @"Q:\游戏 文件\宠物\WuwaTappo.exe";

        static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            total++;
            Console.WriteLine("PASS " + name);
        }

        static bool Accept(string path = Sample, string preferred = "", string product = "Wuwa Tappo",
            string company = "kuro", int count = 1)
        {
            string reason = TappoWindow.CheckCandidate(count, path, product, company, preferred);
            if (reason.IndexOf(@":\", StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("reason disclosed a path");
            return reason.Length == 0;
        }

        static void Live()
        {
            string reason;
            string path = TappoWindow.FindPetPath(out reason);
            Check(path.Length != 0 && reason.Length == 0, "discover running pet");
            try
            {
                TappoWindow.PreferredPath = path;
                Check(TappoWindow.FindPetPath(out reason) == path, "accept selected running instance");
                var frame = new TappoWindow().Read();
                Check(frame.Main != IntPtr.Zero && (frame.Hidden || frame.Block == null), "recognize desktop pet document");
                Check(TappoWindow.IsExpectedProcess(frame.Main), "confirm window identity");
                TappoWindow.PreferredPath = Sample == path ? @"Z:\Test\WuwaTappo.exe" : Sample;
                Check(TappoWindow.FindPetPath(out reason).Length == 0 && reason.Length != 0, "reject wrong manual path");
                Check(!TappoWindow.IsExpectedProcess(frame.Main), "recheck selection on previous window");
                Check(TappoWindow.PetVisibility(frame.Main) == -1, "reject visibility change on wrong window");
            }
            finally { TappoWindow.PreferredPath = ""; }
        }

        public static int Main(string[] args)
        {
            try
            {
                Check(Accept(), "detect custom drive, spaces and Unicode");
                Check(Accept(path: @"R:\WuwaTappo.exe", preferred: @"r:\wuwatappo.EXE"), "case-insensitive path");
                Check(Accept(company: "KURO", product: "WUWA TAPPO"), "case-insensitive PE metadata");
                Check(!Accept(count: 0), "no window");
                Check(!Accept(count: 2), "duplicate windows");
                Check(!Accept(count: 2, preferred: Sample), "manual pin cannot override ambiguity");
                Check(!Accept(path: null), "unreadable process path");
                Check(!Accept(path: @"Q:\Test\Other.exe"), "wrong filename");
                Check(!Accept(path: @"Q:\Test\WuwaTappo.exe.bak"), "wrong extension");
                Check(!Accept(path: "WuwaTappo.exe"), "relative process path");
                Check(!Accept(path: @"\\example.invalid\share\WuwaTappo.exe"), "UNC path");
                Check(!Accept(product: "Other"), "wrong product");
                Check(!Accept(company: "Other"), "wrong company");
                Check(!Accept(company: null), "metadata unavailable");
                Check(!Accept(preferred: @"Q:\Elsewhere\WuwaTappo.exe"), "mismatching pin");
                Check(!Accept(preferred: @"Q:WuwaTappo.exe"), "drive-relative pin");
                Check(!Accept(preferred: @"Q:\Test\Wuwa Tappo.lnk"), "shortcut is not an executable");
                Check(!Accept(preferred: " "), "invalid setting cannot fall back to auto");
                if (args.Length == 1 && args[0] == "--live") Live();
                Console.WriteLine("{0}/{0} passed", total);
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine("FAIL after {0} checks ({1})", total, e is InvalidOperationException ? e.Message : e.GetType().Name);
                return 1;
            }
        }
    }
}
