using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiPrint.Core
{
    /// <summary>A version of MultiPrint published on GitHub.</summary>
    internal sealed class ReleaseInfo
    {
        public Version Version { get; set; }

        /// <summary>The tag, such as "v1.1.0".</summary>
        public string Tag { get; set; }

        /// <summary>The release page on GitHub, where the installer and the portable zip are downloaded.</summary>
        public string PageUrl { get; set; }
    }

    /// <summary>
    /// Looks up the latest published version on GitHub (the "latest" release, which leaves out drafts and test
    /// versions). Only the version number is read; the download itself happens on the GitHub page, in the browser.
    /// </summary>
    internal static class UpdateChecker
    {
        public const string Repository = "D131550N/MultiPrint";

        /// <summary>Page of the latest version.</summary>
        public const string LatestPage = "https://github.com/" + Repository + "/releases/latest";

        private const string LatestApi = "https://api.github.com/repos/" + Repository + "/releases/latest";

        /// <summary>The running version, as major.minor.build.</summary>
        public static Version CurrentVersion
        {
            get
            {
                Version version = typeof(UpdateChecker).Assembly.GetName().Version;
                return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
            }
        }

        /// <summary>The latest published version, or null when nothing was published yet. Throws on network errors.</summary>
        public static ReleaseInfo FetchLatest(int timeoutMilliseconds = 15000)
        {
            EnableTls12();
            var request = (HttpWebRequest)WebRequest.Create(LatestApi);
            request.UserAgent = "MultiPrint/" + CurrentVersion.ToString(3);
            request.Accept = "application/vnd.github+json";
            request.Timeout = timeoutMilliseconds;
            request.ReadWriteTimeout = timeoutMilliseconds;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (request.Proxy != null)
                request.Proxy.Credentials = CredentialCache.DefaultCredentials; // company proxies that ask for the Windows login

            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return Parse(reader.ReadToEnd());
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound)
                    return null; // no version published yet
                throw;
            }
        }

        /// <summary>Reads the tag of a release from the GitHub API answer.</summary>
        public static ReleaseInfo Parse(string json)
        {
            Match match = Regex.Match(json ?? string.Empty, "\"tag_name\"\\s*:\\s*\"([^\"\\\\]*)\"");
            if (!match.Success)
                return null;
            string tag = match.Groups[1].Value;
            Version version = ParseVersion(tag);
            if (version == null)
                return null;
            return new ReleaseInfo
            {
                Tag = tag,
                Version = version,
                PageUrl = "https://github.com/" + Repository + "/releases/tag/" + Uri.EscapeDataString(tag),
            };
        }

        /// <summary>"v1.2.3" or "1.2" as a version; null when the text is not a version.</summary>
        public static Version ParseVersion(string text)
        {
            Match match = Regex.Match(text ?? string.Empty, @"^\s*[vV]?(\d{1,6})\.(\d{1,6})(?:\.(\d{1,6}))?\s*$");
            if (!match.Success)
                return null;
            return new Version(
                int.Parse(match.Groups[1].Value),
                int.Parse(match.Groups[2].Value),
                match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0);
        }

        /// <summary>GitHub only accepts TLS 1.2 or later, which .NET 3.5 and 4.0 do not turn on by themselves.</summary>
        private static void EnableTls12()
        {
            try
            {
                const SecurityProtocolType tls12 = (SecurityProtocolType)3072;
                SecurityProtocolType current = ServicePointManager.SecurityProtocol;
                // 0 is "SystemDefault" (.NET 4.7 and later): Windows already chooses TLS 1.2 or 1.3.
                if (current != 0 && (current & tls12) == 0)
                    ServicePointManager.SecurityProtocol = current | tls12;
            }
            catch (NotSupportedException)
            {
                // .NET 3.5 without the TLS 1.2 update: try with what there is.
            }
        }
    }
}
