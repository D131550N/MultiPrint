using System;
using System.Collections.Generic;
using System.IO;

namespace MultiPrint.Core
{
    /// <summary>What kind of file an item is, which decides how it is read and printed.</summary>
    internal enum FileKind
    {
        Unsupported = 0,

        /// <summary>Printed by PDFium.</summary>
        Pdf,

        /// <summary>Photos and pictures, printed with GDI+ (multi-page TIFF included).</summary>
        Image,

        /// <summary>Plain text, laid out by MultiPrint in a fixed-width font.</summary>
        Text,

        /// <summary>Word, Excel, PowerPoint and OpenDocument files: converted to PDF first (Microsoft Office or LibreOffice).</summary>
        Document,
    }

    /// <summary>Program that opens a <see cref="FileKind.Document"/> file for the conversion.</summary>
    internal enum DocumentApp
    {
        None = 0,
        Word,
        Excel,
        PowerPoint,
    }

    /// <summary>Which files MultiPrint prints, by extension.</summary>
    internal static class FileTypes
    {
        public static readonly string[] PdfExtensions = { ".pdf" };

        public static readonly string[] ImageExtensions =
        {
            ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".emf", ".wmf",
        };

        public static readonly string[] TextExtensions = { ".txt", ".text", ".log", ".csv" };

        public static readonly string[] WordExtensions = { ".doc", ".docx", ".docm", ".dot", ".dotx", ".dotm", ".rtf", ".odt" };

        public static readonly string[] ExcelExtensions = { ".xls", ".xlsx", ".xlsm", ".xlsb", ".ods" };

        public static readonly string[] PowerPointExtensions = { ".ppt", ".pptx", ".pptm", ".pps", ".ppsx", ".odp" };

        private static readonly Dictionary<string, FileKind> Kinds = BuildKinds();

        private static Dictionary<string, FileKind> BuildKinds()
        {
            var kinds = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
            foreach (string e in PdfExtensions) kinds[e] = FileKind.Pdf;
            foreach (string e in ImageExtensions) kinds[e] = FileKind.Image;
            foreach (string e in TextExtensions) kinds[e] = FileKind.Text;
            foreach (string e in WordExtensions) kinds[e] = FileKind.Document;
            foreach (string e in ExcelExtensions) kinds[e] = FileKind.Document;
            foreach (string e in PowerPointExtensions) kinds[e] = FileKind.Document;
            return kinds;
        }

        /// <summary>Every extension MultiPrint prints ("Imprimir com MultiPrint" appears on all of them).</summary>
        public static IEnumerable<string> AllExtensions
        {
            get { return Kinds.Keys; }
        }

        public static FileKind KindOf(string path)
        {
            FileKind kind;
            string extension = SafeExtension(path);
            return extension != null && Kinds.TryGetValue(extension, out kind) ? kind : FileKind.Unsupported;
        }

        public static bool IsSupported(string path)
        {
            return KindOf(path) != FileKind.Unsupported;
        }

        /// <summary>The Office program for a document; OpenDocument files go to the program of the same kind.</summary>
        public static DocumentApp AppOf(string path)
        {
            string extension = SafeExtension(path);
            if (extension == null)
                return DocumentApp.None;
            if (Array.IndexOf(WordExtensions, extension.ToLowerInvariant()) >= 0)
                return DocumentApp.Word;
            if (Array.IndexOf(ExcelExtensions, extension.ToLowerInvariant()) >= 0)
                return DocumentApp.Excel;
            if (Array.IndexOf(PowerPointExtensions, extension.ToLowerInvariant()) >= 0)
                return DocumentApp.PowerPoint;
            return DocumentApp.None;
        }

        /// <summary>OpenDocument files (LibreOffice's own format).</summary>
        public static bool IsOpenDocument(string path)
        {
            string extension = SafeExtension(path);
            return extension != null && (extension.Equals(".odt", StringComparison.OrdinalIgnoreCase) ||
                                         extension.Equals(".ods", StringComparison.OrdinalIgnoreCase) ||
                                         extension.Equals(".odp", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Filter of the "Adicionar arquivos" dialog.</summary>
        public static string DialogFilter
        {
            get
            {
                var all = new List<string>();
                foreach (string e in AllExtensions)
                    all.Add("*" + e);
                var office = new List<string>();
                foreach (string[] group in new[] { WordExtensions, ExcelExtensions, PowerPointExtensions })
                {
                    foreach (string e in group)
                        office.Add("*" + e);
                }

                return "Todos os arquivos que o MultiPrint imprime|" + string.Join(";", all.ToArray()) +
                       "|Arquivos PDF (*.pdf)|*.pdf" +
                       "|Imagens (JPG, PNG, TIFF, BMP, GIF)|" + Patterns(ImageExtensions) +
                       "|Documentos do Word, Excel e PowerPoint|" + string.Join(";", office.ToArray()) +
                       "|Arquivos de texto (*.txt)|" + Patterns(TextExtensions) +
                       "|Todos os arquivos (*.*)|*.*";
            }
        }

        private static string Patterns(string[] extensions)
        {
            var patterns = new string[extensions.Length];
            for (int i = 0; i < extensions.Length; i++)
                patterns[i] = "*" + extensions[i];
            return string.Join(";", patterns);
        }

        private static string SafeExtension(string path)
        {
            try
            {
                string extension = Path.GetExtension(path);
                return string.IsNullOrEmpty(extension) ? null : extension;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
