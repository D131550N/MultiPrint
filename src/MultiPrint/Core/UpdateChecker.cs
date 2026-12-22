using System;
using System.Globalization;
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

        /// <summary>Where the version was read: <see cref="UpdateChecker.PageSource"/> or <see cref="UpdateChecker.ApiSource"/>.</summary>
        public string Source { get; set; }
    }

    /// <summary>Why the latest version could not be looked up.</summary>
    internal enum UpdateFailure
    {
        /// <summary>No connection: no internet, name not found, time out, proxy out of reach.</summary>
        Connection,

        /// <summary>The secure connection did not open: TLS 1.2 missing (Windows 7 without updates), a certificate not trusted.</summary>
        SecureConnection,

        /// <summary>GitHub limited the queries of this internet address (429, or 403 with the headers of the limit).</summary>
        Limit,

        /// <summary>GitHub or a proxy of the network refused the query (403 without the limit, 407).</summary>
        Refused,

        /// <summary>Anything else: an error of GitHub (5xx), an answer that was not expected.</summary>
        Other,
    }

    /// <summary>The latest version could not be looked up. <see cref="Exception.Message"/> explains it to the user.</summary>
    internal sealed class UpdateCheckException : Exception
    {
        public UpdateCheckException(UpdateFailure failure, string message, string detail, Exception inner)
            : base(message, inner)
        {
            Failure = failure;
            Detail = detail;
        }

        public UpdateFailure Failure { get; private set; }

        /// <summary>What the release page and the API answered, for the log.</summary>
        public string Detail { get; private set; }

        /// <summary>The failure in a few words, for a link such as "Sem conexão com o GitHub. Tentar de novo".</summary>
        public string Summary
        {
            get
            {
                switch (Failure)
                {
                    case UpdateFailure.Connection: return "Sem conexão com o GitHub";
                    case UpdateFailure.SecureConnection: return "Sem conexão segura com o GitHub";
                    case UpdateFailure.Limit: return "O GitHub limitou as consultas";
                    case UpdateFailure.Refused: return "O GitHub recusou a consulta";
                    default: return "Não foi possível consultar o GitHub";
                }
            }
        }
    }

    /// <summary>
    /// Looks up the latest published version on GitHub (the "latest" release, which leaves out drafts and test
    /// versions). Only the version number is read; the download itself happens on the GitHub page, in the browser.
    /// </summary>
    internal static class UpdateChecker
    {
        public const string Repository = "D131550N/MultiPrint";

        /// <summary>
        /// Page of the latest version. GitHub answers it with a redirect to the page of the version
        /// (".../releases/tag/v1.2.0"), and that address is all the check needs: the redirect is not followed.
        /// </summary>
        public const string LatestPage = "https://github.com/" + Repository + "/releases/latest";

        /// <summary>
        /// The same through the API, only when the page does not tell. Without a login GitHub answers 60 queries an
        /// hour from each internet address, and in a company network or behind the address an internet provider
        /// shares among its customers other programs use them up: version 1.2.0 and older asked only the API and got
        /// "(403) Proibido".
        /// </summary>
        public const string LatestApi = "https://api.github.com/repos/" + Repository + "/releases/latest";

        public const string PageSource = "página de versões";
        public const string ApiSource = "API do GitHub";

        private const int MaxRedirects = 5;

        /// <summary>The running version, as major.minor.build.</summary>
        public static Version CurrentVersion
        {
            get
            {
                Version version = typeof(UpdateChecker).Assembly.GetName().Version;
                return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
            }
        }

        /// <summary>
        /// The latest published version, or null when nothing was published yet. Throws
        /// <see cref="UpdateCheckException"/> when neither the release page nor the API answers.
        /// </summary>
        public static ReleaseInfo FetchLatest(int timeoutMilliseconds = 15000)
        {
            return FetchLatest(LatestPage, LatestApi, timeoutMilliseconds);
        }

        /// <summary><see cref="FetchLatest(int)"/> with other addresses (the smoke test uses a server of its own).</summary>
        internal static ReleaseInfo FetchLatest(string pageAddress, string apiAddress, int timeoutMilliseconds)
        {
            EnableTls12();
            Attempt page = null;
            try
            {
                ReleaseInfo release = FromReleasePage(pageAddress, timeoutMilliseconds);
                if (release != null)
                    return release;
            }
            catch (Exception ex)
            {
                if (!(ex is WebException || ex is IOException || ex is InvalidOperationException || ex is NotSupportedException))
                    throw;
                page = Attempt.Of(PageSource, ex);
            }

            try
            {
                return FromApi(apiAddress, timeoutMilliseconds);
            }
            catch (Exception ex)
            {
                if (!(ex is WebException || ex is IOException || ex is InvalidOperationException || ex is NotSupportedException))
                    throw;
                Attempt api = Attempt.Of(ApiSource, ex);
                // What went wrong with the page is what the browser meets too. When the page only did not point to a
                // version (or was not found), the API tells.
                throw Explain(page != null && page.Status != 404 ? page : api, page, api);
            }
        }

        /// <summary>
        /// The version the release page redirects to. Redirects are followed by hand, within the same site, until one
        /// points to the page of a version. Null when the answer does not point to a version (no version published,
        /// a network that sends to its login page, a page that changed).
        /// </summary>
        private static ReleaseInfo FromReleasePage(string address, int timeoutMilliseconds)
        {
            var current = new Uri(address);
            for (int i = 0; i < MaxRedirects; i++)
            {
                HttpWebRequest request = NewRequest(current, timeoutMilliseconds);
                request.AllowAutoRedirect = false;
                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)request.GetResponse();
                }
                catch (WebException ex)
                {
                    response = ex.Response as HttpWebResponse;
                    if (response == null || !IsRedirect(response))
                        throw;
                }

                Uri next;
                using (response)
                {
                    if (!IsRedirect(response))
                        return null; // a page, not a redirect
                    string location = response.Headers["Location"];
                    if (string.IsNullOrEmpty(location) || !Uri.TryCreate(current, location, out next))
                        return null;
                }

                if (!string.Equals(next.Scheme, current.Scheme, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(next.Authority, current.Authority, StringComparison.OrdinalIgnoreCase))
                    return null; // another site: not GitHub answering

                ReleaseInfo release = FromTagPage(next);
                if (release != null)
                    return release;
                current = next; // the repository changed its name: the redirect goes to its new address first
            }

            return null;
        }

        /// <summary>The version of a page such as ".../releases/tag/v1.2.0"; null for any other address.</summary>
        internal static ReleaseInfo FromTagPage(Uri address)
        {
            Match match = Regex.Match(address.AbsolutePath, "/releases/tag/([^/]+)/?$");
            if (!match.Success)
                return null;
            string tag = Uri.UnescapeDataString(match.Groups[1].Value);
            Version version = ParseVersion(tag);
            if (version == null)
                return null;
            return new ReleaseInfo
            {
                Tag = tag,
                Version = version,
                PageUrl = address.GetLeftPart(UriPartial.Path),
                Source = PageSource,
            };
        }

        /// <summary>The version through the API; null when nothing was published (404).</summary>
        internal static ReleaseInfo FromApi(string address, int timeoutMilliseconds)
        {
            HttpWebRequest request = NewRequest(new Uri(address), timeoutMilliseconds);
            request.Accept = "application/vnd.github+json";
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return Parse(reader.ReadToEnd());
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response == null || response.StatusCode != HttpStatusCode.NotFound)
                    throw;
                response.Close();
                return null; // no version published yet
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
                Source = ApiSource,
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

        private static HttpWebRequest NewRequest(Uri address, int timeoutMilliseconds)
        {
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "MultiPrint/" + CurrentVersion.ToString(3);
            request.Timeout = timeoutMilliseconds;
            request.ReadWriteTimeout = timeoutMilliseconds;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (request.Proxy != null)
                request.Proxy.Credentials = CredentialCache.DefaultCredentials; // company proxies that ask for the Windows login
            return request;
        }

        private static bool IsRedirect(HttpWebResponse response)
        {
            int status = (int)response.StatusCode;
            return status >= 300 && status < 400 && status != 304;
        }

        /// <summary>What a query that failed tells: the error, and the status and headers of the answer, if there was one.</summary>
        private sealed class Attempt
        {
            public string Source;
            public Exception Error;
            public int Status; // 0 without an answer
            public string RateRemaining; // X-RateLimit-Remaining (the API)
            public string RateReset; // X-RateLimit-Reset: seconds since 1970, UTC
            public string RetryAfter; // Retry-After: seconds

            /// <summary>Reads what the answer tells and closes it (its headers are gone once closed).</summary>
            public static Attempt Of(string source, Exception error)
            {
                var attempt = new Attempt { Source = source, Error = error };
                var web = error as WebException;
                var response = web != null ? web.Response as HttpWebResponse : null;
                if (response != null)
                {
                    try
                    {
                        attempt.Status = (int)response.StatusCode;
                        attempt.RateRemaining = response.Headers["X-RateLimit-Remaining"];
                        attempt.RateReset = response.Headers["X-RateLimit-Reset"];
                        attempt.RetryAfter = response.Headers["Retry-After"];
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    finally
                    {
                        response.Close();
                    }
                }

                return attempt;
            }

            public WebExceptionStatus WebStatus
            {
                get
                {
                    var web = Error as WebException;
                    return web != null ? web.Status : WebExceptionStatus.UnknownError;
                }
            }

            public bool IsLimit
            {
                get { return Status == 429 || (Status == 403 && (RateRemaining == "0" || !string.IsNullOrEmpty(RetryAfter))); }
            }

            /// <summary>When GitHub said the limit ends, in local time; null when it did not say.</summary>
            public DateTime? LimitEnd
            {
                get
                {
                    DateTime now = DateTime.Now;
                    long reset;
                    if (RateRemaining == "0" && long.TryParse(RateReset, NumberStyles.Integer, CultureInfo.InvariantCulture, out reset))
                    {
                        DateTime end = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(reset).ToLocalTime();
                        if (end > now && end < now.AddDays(1))
                            return end;
                    }

                    int seconds;
                    if (int.TryParse(RetryAfter, NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds) && seconds > 0 && seconds < 86400)
                        return now.AddSeconds(seconds);
                    return null;
                }
            }

            public override string ToString()
            {
                var text = new StringBuilder(Source).Append(": ").Append(Error.Message);
                if (Status != 0)
                    text.Append(" [HTTP ").Append(Status).Append(']');
                if (RateRemaining != null)
                    text.Append(" [X-RateLimit-Remaining: ").Append(RateRemaining).Append(", X-RateLimit-Reset: ").Append(RateReset).Append(']');
                if (RetryAfter != null)
                    text.Append(" [Retry-After: ").Append(RetryAfter).Append(']');
                return text.ToString();
            }
        }

        private static UpdateCheckException Explain(Attempt main, Attempt page, Attempt api)
        {
            UpdateFailure failure;
            string message;
            if (main.IsLimit)
            {
                failure = UpdateFailure.Limit;
                DateTime? end = main.LimitEnd;
                message = "O GitHub limita as consultas sem login de cada endereço de internet, e a sua rede passou do limite por enquanto. " +
                    (end.HasValue ? "Tente de novo depois das " + RoundUp(end.Value).ToString("HH:mm", CultureInfo.InvariantCulture) + "." : "Tente de novo mais tarde.");
            }
            else if (main.Status == 403)
            {
                failure = UpdateFailure.Refused;
                message = "O GitHub recusou a consulta (erro 403). Se a sua rede tem um filtro de sites ou um proxy, ele pode estar bloqueando o GitHub.";
            }
            else if (main.Status == 407 || main.WebStatus == WebExceptionStatus.RequestProhibitedByProxy)
            {
                failure = UpdateFailure.Refused;
                message = "O proxy da sua rede não deixou o MultiPrint consultar o GitHub" + (main.Status == 407 ? " (erro 407: ele pede usuário e senha)." : ".");
            }
            else if (main.Status >= 500)
            {
                failure = UpdateFailure.Other;
                message = "O GitHub está com problemas agora (erro " + main.Status + "). Tente de novo mais tarde.";
            }
            else if (main.Status != 0)
            {
                failure = UpdateFailure.Other;
                message = "O GitHub respondeu com o erro " + main.Status + ".";
            }
            else if (main.WebStatus == WebExceptionStatus.SecureChannelFailure || main.WebStatus == WebExceptionStatus.TrustFailure)
            {
                failure = UpdateFailure.SecureConnection;
                message = "O Windows não conseguiu abrir uma conexão segura com o GitHub. No Windows 7 e no 8.1, instale as atualizações do Windows: o GitHub exige o TLS 1.2.";
            }
            else if (IsConnectionProblem(main.WebStatus))
            {
                failure = UpdateFailure.Connection;
                message = "Sem conexão com o GitHub. Verifique a conexão com a internet.";
            }
            else
            {
                failure = UpdateFailure.Other;
                message = "Não foi possível consultar o GitHub: " + main.Error.Message;
            }

            string detail = (page != null ? page.ToString() : PageSource + ": não apontou para uma versão") + "; " + api;
            return new UpdateCheckException(failure, message, detail, main.Error);
        }

        private static bool IsConnectionProblem(WebExceptionStatus status)
        {
            switch (status)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.KeepAliveFailure:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.PipelineFailure:
                case WebExceptionStatus.Timeout:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>15:42:10 becomes 15:43, so "depois das 15:43" is true.</summary>
        private static DateTime RoundUp(DateTime time)
        {
            var minute = new DateTime(time.Year, time.Month, time.Day, time.Hour, time.Minute, 0, time.Kind);
            return minute < time ? minute.AddMinutes(1) : minute;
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
