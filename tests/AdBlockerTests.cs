using System;

namespace YummyGameBar
{
    internal static class AdBlockerTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static void Main()
        {
            var blocker = new AdBlocker();
            blocker.Configure("custom.example\nhttps://invalid.example/path", "allowed.example");
            Check(blocker.ShouldBlock("https://ads.doubleclick.net/a.js", "https://yammyanime.club/"), "Block subdomain");
            Check(!blocker.ShouldBlock("https://notdoubleclick.net/a", "https://yammyanime.club/"), "Do not suffix-match unrelated domains");
            Check(!blocker.ShouldBlock("https://doubleclick.net.evil.example/a", "https://yammyanime.club/"), "Do not substring-match domains");
            Check(blocker.ShouldBlock("https://sub.custom.example/a", "https://yammyanime.club/"), "Custom domain rule");
            Check(!blocker.ShouldBlock("https://invalid.example/a", "https://yammyanime.club/"), "Reject unsupported path rules");
            Check(!blocker.ShouldBlock("https://custom.example/a", "https://allowed.example/"), "Per-site exception");
            blocker.Configure("custom.example", "custom.example");
            Check(!blocker.ShouldBlock("https://custom.example/a", "https://yammyanime.club/"), "Exception wins over blocking rule");
            blocker.Enabled = false;
            Check(!blocker.ShouldBlock("https://doubleclick.net/a", "https://yammyanime.club/"), "Disable blocklist");
            Console.WriteLine("PASS: AdBlock domain boundaries, custom rules, exceptions and disabling");
        }
    }
}
