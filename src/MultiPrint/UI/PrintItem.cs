using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MultiPrint.Core;
using MultiPrint.Pdf;
using MultiPrint.Printing;

namespace MultiPrint.UI
{
    internal enum ItemState
    {
        Reading,
        /// <summary>A Word, Excel or PowerPoint file waiting for (or in) the conversion to PDF.</summary>
        Converting,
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

    /// <summary>One file in the list.</summary>
    internal sealed class PrintItem
    {
        public PrintItem(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
            Folder = System.IO.Path.GetDirectoryName(path);
            Kind = FileTypes.KindOf(path);
            if (Kind == FileKind.Unsupported)
                Kind = FileKind.Pdf; // read as a PDF: a clear message if it is not one
            PageCount = -1;
            State = ItemState.Reading;
            try { Size = new FileInfo(path).Length; } catch (Exception) { Size = -1; }
        }

        public readonly string Path;
        public readonly string Name;
        public readonly string Folder;
        public readonly long Size;
        public readonly FileKind Kind;

        /// <summary>-1 while unknown.</summary>
        public volatile int PageCount;
        public volatile ItemState State;
        public volatile string Message;
        public volatile string Password;
        public volatile int PagesPrinted;
        public int PrintProgressDone;
        public int PrintProgressTotal;

        /// <summary>The PDF a document was converted to (in the temporary folder); null before the conversion.</summary>
        public volatile string ConvertedPath;

        /// <summary>The conversion of this document is running (it is not just waiting in line).</summary>
        public volatile bool ConversionStarted;

        /// <summary>Taken out of the list: a conversion still waiting in line is skipped.</summary>
        public volatile bool Removed;

        /// <summary>Orientation of this file only; null follows the settings of the whole print.</summary>
        public OrientationMode? Orientation;

        /// <summary>Size on the sheet of this file only; null follows the settings of the whole print.</summary>
        public ScaleMode? Scale;

        /// <summary>Copies of this file only; null follows the settings of the whole print.</summary>
        public int? Copies;

        public bool HasOwnSettings
        {
            get { return Orientation.HasValue || Scale.HasValue || Copies.HasValue; }
        }

        /// <summary>The file the printer gets: the PDF of a converted document, otherwise the file itself.</summary>
        public string PrintPath
        {
            get { return ConvertedPath ?? Path; }
        }

        /// <summary>How <see cref="PrintPath"/> is read.</summary>
        public FileKind PrintKind
        {
            get { return Kind == FileKind.Document ? FileKind.Pdf : Kind; }
        }

        /// <summary>A document still on its way to PDF: printing waits for it.</summary>
        public bool IsPreparing
        {
            get { return Kind == FileKind.Document && ConvertedPath == null && (State == ItemState.Reading || State == ItemState.Converting); }
        }

        public bool IsUsable
        {
            get
            {
                return State != ItemState.Invalid && State != ItemState.NeedsPassword &&
                       !(Kind == FileKind.Document && ConvertedPath == null);
            }
        }
    }

    /// <summary>
    /// Reads the page count of added files on a background thread. Word, Excel and PowerPoint files go to the
    /// <see cref="ConversionQueue"/> instead and are counted as the PDF they become.
    /// </summary>
    internal sealed class PageCounter : IDisposable
    {
        private readonly Queue<PrintItem> _queue = new Queue<PrintItem>();
        private readonly Thread _thread;
        private readonly ConversionQueue _conversions;
        private volatile bool _stopping;
        private volatile bool _paused;

        public PageCounter()
        {
            _conversions = new ConversionQueue(Raise);
            _thread = new Thread(Loop) { IsBackground = true, Name = "MultiPrint page counter", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>Raised on a worker thread after an item changed.</summary>
        public event Action<PrintItem> ItemUpdated;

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

        public void Enqueue(PrintItem item)
        {
            if (item.Kind == FileKind.Document && item.ConvertedPath == null)
            {
                item.State = ItemState.Converting;
                item.Message = null;
                _conversions.Enqueue(item);
                return;
            }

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
                PrintItem item;
                lock (_queue)
                {
                    while (!_stopping && (_queue.Count == 0 || _paused))
                        Monitor.Wait(_queue);
                    if (_stopping)
                        return;
                    item = _queue.Dequeue();
                }

                Count(item);
                Raise(item);
            }
        }

        private void Raise(PrintItem item)
        {
            Action<PrintItem> handler = ItemUpdated;
            if (handler == null)
                return;
            try
            {
                handler(item);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao atualizar a lista", ex);
            }
        }

        /// <summary>Reads the number of pages of the file (of the PDF, for a converted document).</summary>
        public static void Count(PrintItem item)
        {
            if (item.Kind == FileKind.Document && item.ConvertedPath == null)
                return; // counted after the conversion

            try
            {
                if (!File.Exists(item.PrintPath))
                {
                    item.State = ItemState.Invalid;
                    item.Message = "arquivo não encontrado";
                    return;
                }

                using (PrintableDocument doc = PrintableDocument.Open(item.PrintPath, item.PrintKind, item.Password))
                {
                    item.PageCount = doc.PageCount;
                    if (doc.PageCount <= 0)
                    {
                        item.State = ItemState.Invalid;
                        item.Message = "o arquivo não tem páginas";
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
            catch (DocumentException ex)
            {
                item.State = ItemState.Invalid;
                item.Message = ex.Message;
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

            _conversions.Dispose();
        }
    }
}
