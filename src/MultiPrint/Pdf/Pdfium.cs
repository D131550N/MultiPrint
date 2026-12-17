using System;
using System.IO;
using System.Runtime.InteropServices;
using MultiPrint.Native;

namespace MultiPrint.Pdf
{
    /// <summary>
    /// P/Invoke declarations for PDFium (https://pdfium.googlesource.com/pdfium/), the PDF engine of Chromium.
    /// PDFium is NOT thread safe: every call must be made while holding <see cref="Sync"/>.
    /// </summary>
    internal static class Pdfium
    {
        private const string Dll = "pdfium";

        /// <summary>Global lock for every PDFium call.</summary>
        public static readonly object Sync = new object();

        private static bool _initialized;
        private static string _loadedFrom;

        public static string LoadedFrom { get { return _loadedFrom; } }

        // Render flags (fpdfview.h)
        public const int FPDF_ANNOT = 0x01;
        public const int FPDF_LCD_TEXT = 0x02;
        public const int FPDF_NO_NATIVETEXT = 0x04;
        public const int FPDF_GRAYSCALE = 0x08;
        public const int FPDF_RENDER_LIMITEDIMAGECACHE = 0x200;
        public const int FPDF_RENDER_FORCEHALFTONE = 0x400;
        public const int FPDF_PRINTING = 0x800;

        // Error codes
        public const int FPDF_ERR_SUCCESS = 0;
        public const int FPDF_ERR_UNKNOWN = 1;
        public const int FPDF_ERR_FILE = 2;
        public const int FPDF_ERR_FORMAT = 3;
        public const int FPDF_ERR_PASSWORD = 4;
        public const int FPDF_ERR_SECURITY = 5;
        public const int FPDF_ERR_PAGE = 6;

        // Bitmap formats
        public const int FPDFBitmap_Gray = 1;
        public const int FPDFBitmap_BGR = 2;  // 3 bytes per pixel
        public const int FPDFBitmap_BGRx = 3; // 4 bytes per pixel, alpha ignored
        public const int FPDFBitmap_BGRA = 4;

        [StructLayout(LayoutKind.Sequential)]
        public struct FS_SIZEF
        {
            public float width;
            public float height;
        }

        /// <summary>int (*m_GetBlock)(void* param, unsigned long position, unsigned char* pBuf, unsigned long size); cdecl.</summary>
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int GetBlockCallback(IntPtr param, uint position, IntPtr pBuf, uint size);

        /// <summary>FPDF_FILEACCESS. "unsigned long" is 32-bit on Windows, both x86 and x64.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct FPDF_FILEACCESS
        {
            public uint m_FileLen;
            public IntPtr m_GetBlock;
            public IntPtr m_Param;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDF_InitLibrary();

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr FPDF_LoadCustomDocument(IntPtr pFileAccess, byte[] password);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDF_CloseDocument(IntPtr document);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern uint FPDF_GetLastError();

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int FPDF_GetPageCount(IntPtr document);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int FPDF_GetPageSizeByIndexF(IntPtr document, int pageIndex, out FS_SIZEF size);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr FPDF_LoadPage(IntPtr document, int pageIndex);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDF_ClosePage(IntPtr page);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern float FPDF_GetPageWidthF(IntPtr page);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern float FPDF_GetPageHeightF(IntPtr page);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int FPDFPage_HasTransparency(IntPtr page);

        /// <summary>Windows only: renders the page straight to a GDI device context (vector output on printers).</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDF_RenderPage(IntPtr dc, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr firstScan, int stride);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int FPDFBitmap_GetStride(IntPtr bitmap);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void FPDFBitmap_Destroy(IntPtr bitmap);

        /// <summary>
        /// Loads pdfium.dll from the folder that matches the process architecture (x86, x64 or arm64)
        /// next to MultiPrint.exe, then initializes the library. Safe to call many times.
        /// </summary>
        public static void EnsureInitialized()
        {
            lock (Sync)
            {
                if (_initialized)
                    return;

                LoadNativeLibrary();
                FPDF_InitLibrary();
                _initialized = true;
            }
        }

        /// <summary>The pdfium.dll in use, or the one that will be loaded; null when none is found.</summary>
        public static string LibraryPath
        {
            get
            {
                if (_loadedFrom != null)
                    return _loadedFrom;
                foreach (string candidate in Candidates())
                {
                    if (File.Exists(candidate))
                        return candidate;
                }

                return null;
            }
        }

        /// <summary>Where pdfium.dll is looked for: the folder of this architecture, then next to MultiPrint.exe.</summary>
        private static string[] Candidates()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] subDirs = IntPtr.Size == 8 ? new[] { "x64", "arm64", "" } : new[] { "x86", "" };
            var candidates = new string[subDirs.Length];
            for (int i = 0; i < subDirs.Length; i++)
            {
                candidates[i] = subDirs[i].Length == 0
                    ? Path.Combine(baseDir, "pdfium.dll")
                    : Path.Combine(Path.Combine(baseDir, subDirs[i]), "pdfium.dll");
            }

            return candidates;
        }

        private static void LoadNativeLibrary()
        {
            string errors = string.Empty;

            foreach (string candidate in Candidates())
            {
                if (!File.Exists(candidate))
                    continue;

                IntPtr handle = NativeMethods.LoadLibraryExW(candidate, IntPtr.Zero, NativeMethods.LOAD_WITH_ALTERED_SEARCH_PATH);
                if (handle != IntPtr.Zero)
                {
                    _loadedFrom = candidate;
                    return;
                }

                // 193 = ERROR_BAD_EXE_FORMAT: DLL of another architecture (e.g. x64 DLL in an ARM64 process).
                errors += Environment.NewLine + candidate + " (erro " + Marshal.GetLastWin32Error() + ")";
            }

            throw new DllNotFoundException(
                "Não foi possível carregar o componente de PDF (pdfium.dll) para " + (IntPtr.Size == 8 ? "64" : "32") +
                " bits. Reinstale o MultiPrint." + errors);
        }

        public static string DescribeError(uint code)
        {
            switch ((int)code)
            {
                case FPDF_ERR_FILE: return "o arquivo não pôde ser aberto ou não é um PDF";
                case FPDF_ERR_FORMAT: return "o arquivo não é um PDF válido ou está corrompido";
                case FPDF_ERR_PASSWORD: return "o PDF está protegido por senha";
                case FPDF_ERR_SECURITY: return "o PDF usa um tipo de proteção não suportado";
                case FPDF_ERR_PAGE: return "página não encontrada ou com conteúdo inválido";
                default: return "erro desconhecido ao ler o PDF (código " + code + ")";
            }
        }
    }
}
