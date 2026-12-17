using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MultiPrint.Core;
using MultiPrint.Pdf;

namespace MultiPrint.UI
{
    internal enum ItemState
    {
        Reading,
        Ready,
        NeedsPassword,
        Invalid,
        Waiting,
        Printing,
        Printed,
        PrintedWithWarnings,
        Failed,
        Canceled,
    }

    /// <summary>One PDF in the list.</summary>
    internal sealed class PdfItem
    {
        public PdfItem(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
            Folder = System.IO.Path.GetDirectoryName(path);
            PageCount = -1;
            State = ItemState.Reading;
            try { Size = new FileInfo(path).Length; } catch (Exception) { Size = -1; }
        }

        public readonly string Path;
        public readonly string Name;
        public readonly string Folder;
        public readonly long Size;

        /// <summary>-1 while unknown.</summary>
        public volatile int PageCount;
        public volatile ItemState State;
        public volatile string Message;
        public volatile string Password;
        public volatile int PagesPrinted;
        public int PrintProgressDone;
        public int PrintProgressTotal;

        public bool IsUsable { get { return State != ItemState.Invalid && State != ItemState.NeedsPassword; } }
    }

    /// <summary>Reads the page count of added files on a background thread.</summary>
    internal sealed class PageCounter : IDisposable
    {
        private readonly Queue<PdfItem> _queue = new Queue<PdfItem>();
        private readonly Thread _thread;
        private volatile bool _stopping;
        private volatile bool _paused;

        public PageCounter()
        {
            _thread = new Thread(Loop) { IsBackground = true, Name = "MultiPrint page counter", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>Raised on the worker thread after an item changed.</summary>
        public event Action<PdfItem> ItemUpdated;

        /// <summary>While printing, counting waits so that the printer gets all the disk and PDFium time.</summary>
        public bool Paused
        {
            get { return _paused; }
            set
            {
                lock (_queue)
                {
                    _paused = value;
                    Monitor.PulseAll(_queue);
                }
            }
        }

        public void Enqueue(PdfItem item)
        {
            lock (_queue)
            {
                _queue.Enqueue(item);
                Monitor.PulseAll(_queue);
            }
        }

        public int Pending
        {
            get { lock (_queue) return _queue.Count; }
        }

        private void Loop()
        {
            while (!_stopping)
            {
                PdfItem item;
                lock (_queue)
                {
                    while (!_stopping && (_queue.Count == 0 || _paused))
                        Monitor.Wait(_queue);
                    if (_stopping)
                        return;
                    item = _queue.Dequeue();
                }

                Count(item);
                Action<PdfItem> handler = ItemUpdated;
                if (handler != null)
                    handler(item);
            }
        }

        private static void Count(PdfItem item)
        {
            try
            {
                if (!File.Exists(item.Path))
                {
                    item.State = ItemState.Invalid;
                    item.Message = "arquivo não encontrado";
                    return;
                }

                using (PdfDocument doc = PdfDocument.Open(item.Path, item.Password))
                {
                    item.PageCount = doc.PageCount;
                    if (doc.PageCount <= 0)
                    {
                        item.State = ItemState.Invalid;
                        item.Message = "o PDF não tem páginas";
                    }
                    else
                    {
                        item.State = ItemState.Ready;
                        item.Message = null;
                    }
                }
            }
            catch (PdfException ex)
            {
                if (ex.IsPasswordError)
                {
                    item.State = ItemState.NeedsPassword;
                    item.Message = string.IsNullOrEmpty(item.Password)
                        ? "protegido por senha (clique duas vezes para informar)"
                        : "senha incorreta (clique duas vezes para tentar de novo)";
                }
                else
                {
                    item.State = ItemState.Invalid;
                    item.Message = ex.Message;
                }
            }
            catch (DllNotFoundException ex)
            {
                item.State = ItemState.Invalid;
                item.Message = "componente de PDF ausente (pdfium.dll)";
                Log.Error("pdfium.dll", ex);
            }
            catch (Exception ex)
            {
                item.State = ItemState.Invalid;
                item.Message = ex.Message;
                Log.Error("Falha ao ler " + item.Path, ex);
            }
        }

        public void Dispose()
        {
            lock (_queue)
            {
                _stopping = true;
                Monitor.PulseAll(_queue);
            }
        }
    }
}
