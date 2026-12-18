using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MultiPrint.Pdf
{
    internal sealed class PdfException : MultiPrint.Core.DocumentException
    {
        public PdfException(uint errorCode, string message) : base(message) { ErrorCode = errorCode; }

        public uint ErrorCode { get; private set; }

        public bool IsPasswordError { get { return ErrorCode == Pdfium.FPDF_ERR_PASSWORD; } }
    }

    /// <summary>
    /// An open PDF document. The file is read on demand through a FileStream (no size limit other than
    /// PDFium's 4 GB, no path encoding problems with accents, UNC paths or mapped network drives).
    /// All members take the global PDFium lock.
    /// </summary>
    internal sealed class PdfDocument : IDisposable
    {
        private IntPtr _doc;
        private FileStream _stream;
        private Pdfium.GetBlockCallback _getBlock; // must stay referenced while the document is open
        private IntPtr _fileAccess;
        private byte[] _buffer = new byte[64 * 1024];
        private int _pageCount;

        private PdfDocument() { }

        public int PageCount { get { return _pageCount; } }

        public string FilePath { get; private set; }

        public static PdfDocument Open(string path, string password)
        {
            Pdfium.EnsureInitialized();

            var document = new PdfDocument();
            document.FilePath = path;
            try
            {
                document._stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.RandomAccess);
                long length = document._stream.Length;
                if (length > uint.MaxValue)
                    throw new PdfException(Pdfium.FPDF_ERR_FILE, "arquivos PDF maiores que 4 GB não são suportados");
                if (length == 0)
                    throw new PdfException(Pdfium.FPDF_ERR_FORMAT, "o arquivo está vazio");

                document._getBlock = document.ReadBlock;
                var access = new Pdfium.FPDF_FILEACCESS
                {
                    m_FileLen = (uint)length,
                    m_GetBlock = Marshal.GetFunctionPointerForDelegate(document._getBlock),
                    m_Param = IntPtr.Zero
                };
                document._fileAccess = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Pdfium.FPDF_FILEACCESS)));
                Marshal.StructureToPtr(access, document._fileAccess, false);

                byte[] passwordBytes = null;
                if (!string.IsNullOrEmpty(password))
                {
                    byte[] utf8 = Encoding.UTF8.GetBytes(password);
                    passwordBytes = new byte[utf8.Length + 1];
                    Buffer.BlockCopy(utf8, 0, passwordBytes, 0, utf8.Length);
                }

                lock (Pdfium.Sync)
                {
                    document._doc = Pdfium.FPDF_LoadCustomDocument(document._fileAccess, passwordBytes);
                    if (document._doc == IntPtr.Zero)
                    {
                        uint error = Pdfium.FPDF_GetLastError();
                        throw new PdfException(error, Pdfium.DescribeError(error));
                    }

                    document._pageCount = Pdfium.FPDF_GetPageCount(document._doc);
                }

                return document;
            }
            catch (IOException ex)
            {
                document.Dispose();
                throw new PdfException(Pdfium.FPDF_ERR_FILE, "não foi possível ler o arquivo: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                document.Dispose();
                throw new PdfException(Pdfium.FPDF_ERR_FILE, "acesso negado ao arquivo: " + ex.Message);
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }

        /// <summary>Page size in points (1/72 inch) as displayed, i.e. with the page /Rotate applied.</summary>
        public bool TryGetPageSize(int index, out float width, out float height)
        {
            lock (Pdfium.Sync)
            {
                ThrowIfDisposed();
                Pdfium.FS_SIZEF size;
                if (Pdfium.FPDF_GetPageSizeByIndexF(_doc, index, out size) != 0 && size.width > 0 && size.height > 0)
                {
                    width = size.width;
                    height = size.height;
                    return true;
                }
            }

            width = height = 0;
            return false;
        }

        public PdfPage LoadPage(int index)
        {
            lock (Pdfium.Sync)
            {
                ThrowIfDisposed();
                IntPtr page = Pdfium.FPDF_LoadPage(_doc, index);
                if (page == IntPtr.Zero)
                {
                    uint error = Pdfium.FPDF_GetLastError();
                    throw new PdfException(error == 0 ? (uint)Pdfium.FPDF_ERR_PAGE : error,
                        "não foi possível carregar a página " + (index + 1) + ": " + Pdfium.DescribeError(error == 0 ? (uint)Pdfium.FPDF_ERR_PAGE : error));
                }

                return new PdfPage(page);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_doc == IntPtr.Zero)
                throw new ObjectDisposedException("PdfDocument");
        }

        /// <summary>Called by PDFium (under the global lock) to read part of the file.</summary>
        private int ReadBlock(IntPtr param, uint position, IntPtr destination, uint size)
        {
            try
            {
                if (size == 0)
                    return 1;
                if (_stream == null || (long)position + size > _stream.Length)
                    return 0;

                _stream.Position = position;
                uint remaining = size;
                long offset = 0;
                while (remaining > 0)
                {
                    int chunk = (int)Math.Min((uint)_buffer.Length, remaining);
                    int read = _stream.Read(_buffer, 0, chunk);
                    if (read <= 0)
                        return 0;
                    Marshal.Copy(_buffer, 0, new IntPtr(destination.ToInt64() + offset), read);
                    offset += read;
                    remaining -= (uint)read;
                }

                return 1;
            }
            catch
            {
                // Never let an exception cross into native code.
                return 0;
            }
        }

        public void Dispose()
        {
            if (_doc != IntPtr.Zero)
            {
                lock (Pdfium.Sync)
                {
                    Pdfium.FPDF_CloseDocument(_doc);
                }

                _doc = IntPtr.Zero;
            }

            if (_fileAccess != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_fileAccess);
                _fileAccess = IntPtr.Zero;
            }

            if (_stream != null)
            {
                _stream.Dispose();
                _stream = null;
            }

            GC.KeepAlive(_getBlock);
        }
    }

    internal sealed class PdfPage : IDisposable
    {
        private IntPtr _page;

        internal PdfPage(IntPtr page)
        {
            _page = page;
            Width = Pdfium.FPDF_GetPageWidthF(page);
            Height = Pdfium.FPDF_GetPageHeightF(page);
            HasTransparency = Pdfium.FPDFPage_HasTransparency(page) != 0;
        }

        /// <summary>Width in points, with the page rotation applied.</summary>
        public float Width { get; private set; }

        /// <summary>Height in points, with the page rotation applied.</summary>
        public float Height { get; private set; }

        public bool HasTransparency { get; private set; }

        /// <summary>Draws the page on a GDI device context (printer DC). Coordinates are device pixels.</summary>
        public void RenderToDC(IntPtr hdc, int x, int y, int width, int height, int rotate, int flags)
        {
            lock (Pdfium.Sync)
            {
                if (_page == IntPtr.Zero)
                    throw new ObjectDisposedException("PdfPage");
                Pdfium.FPDF_RenderPage(hdc, _page, x, y, width, height, rotate, flags);
            }
        }

        /// <summary>Draws the page into a PDFium bitmap; (startX, startY) may be negative to render a band.</summary>
        public void RenderToBitmap(IntPtr bitmap, int startX, int startY, int width, int height, int rotate, int flags)
        {
            lock (Pdfium.Sync)
            {
                if (_page == IntPtr.Zero)
                    throw new ObjectDisposedException("PdfPage");
                Pdfium.FPDF_RenderPageBitmap(bitmap, _page, startX, startY, width, height, rotate, flags);
            }
        }

        public void Dispose()
        {
            if (_page != IntPtr.Zero)
            {
                lock (Pdfium.Sync)
                {
                    Pdfium.FPDF_ClosePage(_page);
                }

                _page = IntPtr.Zero;
            }
        }
    }
}
