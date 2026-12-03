using System;
using System.Collections.Generic;

namespace YummyGameBar
{
    // Domain rules only; this deliberately does not pretend to parse EasyList.
    internal sealed class AdBlocker
    {
        private static readonly string[] BuiltIn = {
            "doubleclick.net", "googlesyndication.com", "googleadservices.com",
            "adservice.google.com", "ads.adfox.ru", "an.yandex.ru", "mc.yandex.ru",
            "adskeeper.com", "adsterra.com", "propellerads.com", "popads.net",
            "popcash.net", "moviead55.ru"
        };
        private readonly HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Enabled { get; set; } = true;

        public void Configure(string custom, string exceptions)
        {
            blocked.Clear(); allowed.Clear();
            foreach (var host in BuiltIn) blocked.Add(host);
            Parse(custom, blocked); Parse(exceptions, allowed);
        }

        private static void Parse(string text, HashSet<string> destination)
        {
            foreach (var line in (text ?? "").Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var value = line.Trim().TrimEnd('.');
                if (value.StartsWith("#") || value.Length == 0) continue;
                if (!value.Contains("://")) value = "https://" + value;
                if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                    && uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo)
                    && uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment))
                    destination.Add(uri.IdnHost);
            }
        }

        private static bool Matches(string host, IEnumerable<string> rules)
        {
            foreach (var domain in rules)
                if (host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                    || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool ShouldBlock(string address, string pageAddress)
        {
            if (!Enabled || !Uri.TryCreate(address, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != "http" && uri.Scheme != "https") return false;
            if (Matches(uri.IdnHost, allowed)) return false;
            if (Uri.TryCreate(pageAddress, UriKind.Absolute, out var page) && Matches(page.IdnHost, allowed)) return false;
            return Matches(uri.IdnHost, blocked);
        }
    }
}
