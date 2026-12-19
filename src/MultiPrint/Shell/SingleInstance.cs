using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using MultiPrint.Core;

namespace MultiPrint.Shell
{
    /// <summary>
    /// One MultiPrint window per user session. A second MultiPrint.exe (for example started by "Send to"
    /// or by double-clicking the program again) hands its file list to the first one through a named pipe.
    /// </summary>
    internal sealed class SingleInstance : IDisposable
    {
        private const string Header = "MULTIPRINT/1";
        private const string Ack = "OK";

        private readonly string _pipeName;
        private readonly Mutex _mutex;
        private readonly bool _isPrimary;
        private Thread _serverThread;
        private volatile bool _stopping;

        public SingleInstance()
        {
            string id = Id;
            _pipeName = id;
            try
            {
                _mutex = new Mutex(false, @"Local\" + id);
                _isPrimary = _mutex.WaitOne(0, false);
            }
            catch (AbandonedMutexException)
            {
                _isPrimary = true; // the previous window crashed: take over
            }
            catch (Exception ex)
            {
                // E.g. another MultiPrint runs elevated ("as administrator") and its mutex is not ours to open.
                Log.Info("Instância única indisponível: " + ex.Message);
                _isPrimary = false;
            }
        }

        public bool IsPrimary { get { return _isPrimary; } }

        /// <summary>"MultiPrint-(user SID)-(session)": names the mutex and the pipe of the window of this user and session.</summary>
        private static string Id
        {
            get
            {
                string identity = "user";
                try
                {
                    WindowsIdentity current = WindowsIdentity.GetCurrent();
                    if (current != null && current.User != null)
                        identity = current.User.Value;
                }
                catch (Exception)
                {
                    identity = Environment.UserName ?? "user";
                }

                int session = 0;
                try { session = Process.GetCurrentProcess().SessionId; } catch (Exception) { }
                return "MultiPrint-" + identity + "-" + session;
            }
        }

        /// <summary>True when a MultiPrint window of this user is open in this session (its mutex exists).</summary>
        public static bool IsRunning()
        {
            try
            {
                using (Mutex.OpenExisting(@"Local\" + Id))
                    return true;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // it exists, in a MultiPrint started "as administrator"
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Sends paths to the open window without becoming an instance (for MultiPrint.Menu.exe). False when nobody
        /// answered.
        /// </summary>
        public static bool SendToRunning(string[] paths, int timeoutMs)
        {
            return Send(Id, paths, timeoutMs);
        }

        /// <summary>Called on a background thread whenever another instance sends paths. Return true to acknowledge.</summary>
        public Func<string[], bool> PathsReceived;

        public void StartServer()
        {
            if (!_isPrimary || _serverThread != null)
                return;
            _serverThread = new Thread(ServerLoop) { IsBackground = true, Name = "MultiPrint IPC" };
            _serverThread.Start();
        }

        private void ServerLoop()
        {
            while (!_stopping)
            {
                try
                {
                    using (var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None))
                    {
                        server.WaitForConnection();
                        var paths = new List<string>();
                        bool valid = false;
                        var reader = new StreamReader(server, Encoding.UTF8);
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (line.Length == 0)
                                break; // end of message
                            if (!valid)
                            {
                                valid = line == Header;
                                if (!valid)
                                    break;
                                continue;
                            }

                            paths.Add(line);
                        }

                        bool accepted = false;
                        if (valid)
                        {
                            Func<string[], bool> handler = PathsReceived;
                            accepted = handler != null && handler(paths.ToArray());
                        }

                        var writer = new StreamWriter(server, new UTF8Encoding(false));
                        writer.WriteLine(accepted ? Ack : "NO");
                        writer.Flush();
                        try { server.WaitForPipeDrain(); } catch (Exception) { }
                    }
                }
                catch (Exception ex)
                {
                    if (_stopping)
                        return;
                    Log.Error("Falha no canal entre instâncias", ex);
                    Thread.Sleep(500);
                }
            }
        }

        /// <summary>Sends paths to the running instance. False when nobody answered (then this process should open its own window).</summary>
        public bool TrySend(string[] paths, int timeoutMs)
        {
            return Send(_pipeName, paths, timeoutMs);
        }

        private static bool Send(string pipeName, string[] paths, int timeoutMs)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
                {
                    client.Connect(timeoutMs);
                    var writer = new StreamWriter(client, new UTF8Encoding(false));
                    writer.WriteLine(Header);
                    foreach (string path in paths)
                    {
                        if (!string.IsNullOrEmpty(path) && path.IndexOf('\n') < 0 && path.IndexOf('\r') < 0)
                            writer.WriteLine(path);
                    }

                    writer.WriteLine(); // end of message
                    writer.Flush();

                    var reader = new StreamReader(client, Encoding.UTF8);
                    string answer = reader.ReadLine();
                    return answer == Ack;
                }
            }
            catch (Exception ex)
            {
                Log.Info("Instância principal não respondeu: " + ex.Message);
                return false;
            }
        }

        public void Dispose()
        {
            _stopping = true;
            if (_mutex == null)
                return;
            if (_isPrimary)
            {
                try { _mutex.ReleaseMutex(); } catch (Exception) { }
            }

            _mutex.Close();
        }
    }
}
