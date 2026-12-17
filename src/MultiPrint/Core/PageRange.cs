using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MultiPrint.Core
{
    /// <summary>
    /// Page selection typed by the user, applied to every file. Examples:
    /// "" (all pages), "1", "1-3, 5", "8-" (8 to the end), "-2" (1 and 2), "5-3" (5, 4, 3).
    /// </summary>
    internal sealed class PageRange
    {
        private struct Segment
        {
            public int From;
            public int To; // int.MaxValue = until the last page
        }

        private readonly List<Segment> _segments = new List<Segment>();

        public static readonly PageRange All = new PageRange();

        public bool IsAll { get { return _segments.Count == 0; } }

        public static bool TryParse(string text, out PageRange range, out string error)
        {
            range = new PageRange();
            error = null;
            if (text == null || text.Trim().Length == 0)
                return true;

            string normalized = text.Replace('\u2013', '-').Replace('\u2014', '-').Replace(';', ',');
            normalized = Regex.Replace(normalized, @"\s*-\s*", "-");
            normalized = Regex.Replace(normalized, @"\s+", ",");
            foreach (string raw in normalized.Split(','))
            {
                string token = raw.Trim();
                if (token.Length == 0)
                    continue;

                int dash = token.IndexOf('-');
                var segment = new Segment();
                if (dash < 0)
                {
                    if (!TryNumber(token, out segment.From))
                        return Fail(token, out range, out error);
                    segment.To = segment.From;
                }
                else
                {
                    string left = token.Substring(0, dash).Trim();
                    string right = token.Substring(dash + 1).Trim();
                    if (right.IndexOf('-') >= 0 || (left.Length == 0 && right.Length == 0))
                        return Fail(token, out range, out error);

                    if (left.Length == 0)
                        segment.From = 1;
                    else if (!TryNumber(left, out segment.From))
                        return Fail(token, out range, out error);

                    if (right.Length == 0)
                        segment.To = int.MaxValue;
                    else if (!TryNumber(right, out segment.To))
                        return Fail(token, out range, out error);
                }

                range._segments.Add(segment);
            }

            return true;
        }

        private static bool TryNumber(string s, out int value)
        {
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1;
        }

        private static bool Fail(string token, out PageRange range, out string error)
        {
            range = null;
            error = "Intervalo de páginas inválido: \"" + token + "\". Use, por exemplo: 1-3, 5, 8-";
            return false;
        }

        /// <summary>Zero-based page indexes to print, in the order typed, for a document with pageCount pages.</summary>
        public List<int> GetPageIndexes(int pageCount)
        {
            var pages = new List<int>();
            if (pageCount <= 0)
                return pages;

            if (IsAll)
            {
                for (int i = 0; i < pageCount; i++)
                    pages.Add(i);
                return pages;
            }

            foreach (Segment s in _segments)
            {
                if (s.From <= s.To)
                {
                    int last = Math.Min(s.To, pageCount);
                    for (int p = s.From; p <= last; p++)
                        pages.Add(p - 1);
                }
                else
                {
                    for (int p = Math.Min(s.From, pageCount); p >= s.To; p--)
                        pages.Add(p - 1);
                }
            }

            return pages;
        }

        public int CountPages(int pageCount)
        {
            if (IsAll)
                return Math.Max(0, pageCount);

            int total = 0;
            foreach (Segment s in _segments)
            {
                if (s.From <= s.To)
                    total += Math.Max(0, Math.Min(s.To, pageCount) - s.From + 1);
                else
                    total += Math.Max(0, Math.Min(s.From, pageCount) - s.To + 1);
            }

            return total;
        }
    }
}
