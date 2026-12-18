using System;

namespace MultiPrint.Core
{
    /// <summary>A file (or one of its pages) that cannot be read; the message is shown to the user as is.</summary>
    internal class DocumentException : Exception
    {
        public DocumentException(string message) : base(message) { }

        public DocumentException(string message, Exception inner) : base(message, inner) { }
    }
}
