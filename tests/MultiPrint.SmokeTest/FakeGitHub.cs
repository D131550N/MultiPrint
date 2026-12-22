using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MultiPrint.SmokeTest
{
    /// <summary>
    /// A small HTTP server on 127.0.0.1 that answers as github.com and api.github.com would, for the update check:
    /// each path gets the answer given to <see cref="Answer"/> or <see cref="Redirect"/>, any other path a 404.
    /// One request per connection.
    /// </summary>
    internal sealed class FakeGitHub : IDisposable
    {
        public const string PagePath = "/D131550N/MultiPrint/releases/latest";
        public const string TagPath = "/D131550N/MultiPrint/releases/tag/";
        public const string ApiPath = "/api/repos/D131550N/MultiPrint/releases/latest";

        private readonly TcpListener _listener;
        private readonly Thread _thread;
        private readonly Dictionary<string, byte[]> _answers = new Dictionary<string, byte[]>();
        private readonly List<string> _requests = new List<string>();

        public FakeGitHub()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Base = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Serve) { IsBackground = true, Name = "GitHub de teste" };
            _thread.Start();
        }

        /// <summary>"http://127.0.0.1:port".</summary>
        public string Base { get; private set; }

        public string PageAddress { get { return Base + PagePath; } }

        public string ApiAddress { get { return Base + ApiPath; } }

        /// <summary>"GET /path" of each request since the last <see cref="Reset"/>.</summary>
        public string Requests
        {
            get
            {
                lock (_answers)
                    return string.Join(" | ", _requests.ToArray());
            }
        }

        /// <summary>Forgets the answers and the requests of the previous case.</summary>
        public void Reset()
        {
            lock (_answers)
            {
                _answers.Clear();
                _requests.Clear();
            }
        }

        /// <summary><paramref name="headers"/>: lines ending in CRLF, such as "Retry-After: 60\r\n".</summary>
        public void Answer(string path, int status, string headers, string body)
        {
            byte[] content = Encoding.UTF8.GetBytes(body ?? string.Empty);
            string head = "HTTP/1.1 " + status + " " + Reason(status) + "\r\n" + (headers ?? string.Empty) +
                          "Content-Length: " + content.Length + "\r\nConnection: close\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            var answer = new byte[bytes.Length + content.Length];
            Buffer.BlockCopy(bytes, 0, answer, 0, bytes.Length);
            Buffer.BlockCopy(content, 0, answer, bytes.Length, content.Length);
            lock (_answers)
                _answers[path] = answer;
        }

        public void Redirect(string path, int status, string location)
        {
            Answer(path, status, "Location: " + location + "\r\n", string.Empty);
        }

        public void Dispose()
        {
            _listener.Stop();
            _thread.Join(2000);
        }

        private void Serve()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    return; // stopped
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                try
                {
                    Handle(client.GetStream());
                }
                catch (IOException)
                {
                }
                catch (SocketException)
                {
                }
                finally
                {
                    client.Close();
                }
            }
        }

        private void Handle(NetworkStream stream)
        {
            stream.ReadTimeout = 10000;
            var head = new StringBuilder();
            int b;
            while ((b = stream.ReadByte()) >= 0 && head.Length < 65536)
            {
                head.Append((char)b);
                if (head.Length >= 4 && head[head.Length - 1] == '\n' && head[head.Length - 2] == '\r' && head[head.Length - 3] == '\n' && head[head.Length - 4] == '\r')
                    break;
            }

            string[] first = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None)[0].Split(' ');
            string method = first[0];
            string path = first.Length > 1 ? first[1] : "/";
            byte[] answer;
            lock (_answers)
            {
                _requests.Add(method + " " + path);
                _answers.TryGetValue(path, out answer);
            }

            if (answer == null)
                answer = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 9\r\nConnection: close\r\n\r\nNot Found");
            stream.Write(answer, 0, answer.Length);
            stream.Flush();
        }

        private static string Reason(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 301: return "Moved Permanently";
                case 302: return "Found";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 407: return "Proxy Authentication Required";
                case 429: return "Too Many Requests";
                case 500: return "Internal Server Error";
                case 503: return "Service Unavailable";
                default: return "Status";
            }
        }
    }
}
