using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using MultiPrint.Core;
using MultiPrint.Printing;

namespace MultiPrint.UI
{
    /// <summary>
    /// Converts Word, Excel, PowerPoint and OpenDocument files to PDF, one at a time, on its own STA thread (Office
    /// automation needs one). The PDFs go to a temporary folder of this MultiPrint, deleted when it closes. Office
    /// programs opened for the conversion stay open while files keep coming and are closed after a pause.
    /// </summary>
    internal sealed class ConversionQueue : IDisposable
    {
        private const int IdleMilliseconds = 30000;

        private readonly Queue<PrintItem> _queue = new Queue<PrintItem>();
        private readonly Action<PrintItem> _updated;
        private Thread _thread;
        private volatile bool _stopping;
        private volatile DocumentConverter _converter;

        /// <param name="updated">Called on the conversion thread when an item changed.</param>
        public ConversionQueue(Action<PrintItem> updated)
        {
            _updated = updated;
        }

        private static string TempRoot
        {
            get { return Path.Combine(Path.GetTempPath(), "MultiPrint"); }
        }

        /// <summary>Temporary folder of the PDFs converted by this process.</summary>
        public static string WorkFolder
        {
            get { return Path.Combine(TempRoot, "pdf-" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)); }
        }

        public void Enqueue(PrintItem item)
        {
            lock (_queue)
            {
                if (_stopping)
                    return;
                _queue.Enqueue(item);
                if (_thread == null)
                {
                    _thread = new Thread(Loop) { IsBackground = true, Name = "MultiPrint conversion" };
                    _thread.SetApartmentState(ApartmentState.STA); // Office automation
                    _thread.Start();
                }

                Monitor.PulseAll(_queue);
            }
        }

        private void Loop()
        {
            DocumentConverter.RegisterMessageFilter();
            CleanOldFolders();
            try
            {
                while (true)
                {
                    PrintItem item = null;
                    lock (_queue)
                    {
                        while (!_stopping && _queue.Count == 0)
                        {
                            if (_converter == null)
                                Monitor.Wait(_queue);
                            else if (!Monitor.Wait(_queue, IdleMilliseconds))
                                break;
                        }

                        if (_stopping)
                            return;
                        if (_queue.Count > 0)
                            item = _queue.Dequeue();
                    }

                    if (item == null)
                        CloseConverter(); // nothing more to convert for a while: close the Office programs
                    else if (!item.Removed)
                        Convert(item);
                }
            }
            finally
            {
                CloseConverter();
            }
        }

        private void Convert(PrintItem item)
        {
            try
            {
                if (!DocumentConverter.CanConvert(item.Path))
                {
                    item.State = ItemState.Invalid;
                    item.Message = DocumentConverter.NoConverterMessage;
                    return;
                }

                item.ConversionStarted = true;
                _updated(item);
                if (_converter == null)
                    _converter = new DocumentConverter(WorkFolder);
                item.ConvertedPath = _converter.Convert(item.Path);
                PageCounter.Count(item); // the pages of the PDF; Ready from now on
            }
            catch (DocumentException ex)
            {
                item.State = ItemState.Invalid;
                item.Message = ex.Message;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao converter " + item.Path, ex);
                item.State = ItemState.Invalid;
                item.Message = ex.Message;
            }
            finally
            {
                item.ConversionStarted = false;
                _updated(item);
            }
        }

        private void CloseConverter()
        {
            DocumentConverter converter = _converter;
            _converter = null;
            if (converter == null)
                return;
            try
            {
                converter.Dispose();
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao fechar os programas da conversão", ex);
            }
        }

        /// <summary>Folders left by a MultiPrint that did not close normally.</summary>
        private static void CleanOldFolders()
        {
            try
            {
                if (!Directory.Exists(TempRoot))
                    return;
                int own = Process.GetCurrentProcess().Id;
                foreach (string folder in Directory.GetDirectories(TempRoot, "pdf-*"))
                {
                    int id;
                    string name = Path.GetFileName(folder);
                    if (int.TryParse(name.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != own && !IsMultiPrint(id))
                        DeleteFolder(folder);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao limpar as conversões antigas", ex);
            }
        }

        private static bool IsMultiPrint(int processId)
        {
            try
            {
                using (Process process = Process.GetProcessById(processId))
                using (Process own = Process.GetCurrentProcess())
                    return string.Equals(process.ProcessName, own.ProcessName, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                return false; // not running
            }
            catch (Exception)
            {
                return true; // cannot tell: leave its folder alone
            }
        }

        private static void DeleteFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch (Exception ex)
            {
                Log.Info("Não foi possível apagar " + folder + " (" + ex.Message + ")");
            }
        }

        /// <summary>When MultiPrint closes: stops converting, closes Office and deletes the converted PDFs.</summary>
        public void Dispose()
        {
            Thread thread;
            lock (_queue)
            {
                _stopping = true;
                _queue.Clear();
                Monitor.PulseAll(_queue);
                thread = _thread;
            }

            if (thread != null && !thread.Join(5000))
            {
                // In the middle of a conversion: end the programs it started rather than wait for them.
                DocumentConverter converter = _converter;
                if (converter != null)
                    converter.Abort();
                thread.Join(3000);
            }

            if (thread != null)
                DeleteFolder(WorkFolder);
        }
    }
}
