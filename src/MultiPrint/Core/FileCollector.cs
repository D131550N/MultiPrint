using System;
using System.Collections.Generic;
using System.IO;
using MultiPrint.Native;

namespace MultiPrint.Core
{
    /// <summary>Turns dropped/selected paths (files and folders) into a list of PDF files.</summary>
    internal static class FileCollector
    {
        public sealed class Result
        {
            public readonly List<string> Files = new List<string>();
            public int Ignored;
            public int FoldersWithErrors;
        }

        public static bool IsPdf(string path)
        {
            return path != null && path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Expands folders (optionally with subfolders) and keeps only *.pdf files.
        /// Files of each batch keep a natural, Explorer-like order ("2.pdf" before "10.pdf") when sort is true.
        /// </summary>
        public static Result Collect(IEnumerable<string> paths, bool recurse, bool sort, Func<bool> cancelled)
        {
            var result = new Result();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var looseFiles = new List<string>();
            var folders = new List<string>();

            foreach (string raw in paths)
            {
                if (string.IsNullOrEmpty(raw))
                    continue;
                string path = raw.Trim().Trim('"');
                if (path.Length == 0)
                    continue;

                try
                {
                    if (Directory.Exists(path))
                    {
                        path = Path.GetFullPath(path);
                        if (!folders.Exists(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
                            folders.Add(path);
                    }
                    else if (File.Exists(path) && IsPdf(path))
                    {
                        looseFiles.Add(Path.GetFullPath(path));
                    }
                    else
                    {
                        result.Ignored++;
                    }
                }
                catch (Exception)
                {
                    result.Ignored++;
                }
            }

            if (sort)
                looseFiles.Sort(NativeMethods.StrCmpLogicalSafe);
            foreach (string file in looseFiles)
            {
                if (seen.Add(file))
                    result.Files.Add(file);
            }

            if (sort)
                folders.Sort(NativeMethods.StrCmpLogicalSafe);
            foreach (string folder in folders)
            {
                if (cancelled != null && cancelled())
                    break;
                CollectFolder(folder, recurse, result, seen, cancelled);
            }

            return result;
        }

        private static void CollectFolder(string folder, bool recurse, Result result, HashSet<string> seen, Func<bool> cancelled)
        {
            var pending = new Stack<string>();
            pending.Push(folder);
            while (pending.Count > 0)
            {
                if (cancelled != null && cancelled())
                    return;

                string current = pending.Pop();
                try
                {
                    string[] files = Directory.GetFiles(current, "*.pdf");
                    var pdfs = new List<string>();
                    foreach (string f in files)
                    {
                        // "*.pdf" also matches "*.pdfx" because of 8.3 names: check again.
                        if (IsPdf(f))
                            pdfs.Add(f);
                    }

                    pdfs.Sort(NativeMethods.StrCmpLogicalSafe);
                    foreach (string pdf in pdfs)
                    {
                        // The same folder can be reached twice (a folder and its subfolder both selected).
                        if (seen.Add(pdf))
                            result.Files.Add(pdf);
                    }

                    if (recurse)
                    {
                        var subfolders = new List<string>(Directory.GetDirectories(current));
                        subfolders.Sort(NativeMethods.StrCmpLogicalSafe);
                        // Stack: push in reverse so the first subfolder is processed first.
                        for (int i = subfolders.Count - 1; i >= 0; i--)
                        {
                            try
                            {
                                var attributes = File.GetAttributes(subfolders[i]);
                                if ((attributes & FileAttributes.ReparsePoint) != 0)
                                    continue; // avoid junction loops
                            }
                            catch (Exception)
                            {
                                continue;
                            }

                            pending.Push(subfolders[i]);
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.FoldersWithErrors++;
                    Log.Info("Pasta ignorada: " + current + " (" + ex.Message + ")");
                }
            }
        }
    }
}
