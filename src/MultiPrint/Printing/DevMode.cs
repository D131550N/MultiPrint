using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MultiPrint.Printing
{
    /// <summary>
    /// A complete DEVMODEW (public part + driver private part) kept as a byte array.
    /// Field offsets follow the Windows SDK layout of DEVMODEW.
    /// </summary>
    internal sealed class DevMode
    {
        public const int DM_ORIENTATION = 0x00000001;
        public const int DM_PAPERSIZE = 0x00000002;
        public const int DM_PAPERLENGTH = 0x00000004;
        public const int DM_PAPERWIDTH = 0x00000008;
        public const int DM_SCALE = 0x00000010;
        public const int DM_COPIES = 0x00000100;
        public const int DM_DEFAULTSOURCE = 0x00000200;
        public const int DM_PRINTQUALITY = 0x00000400;
        public const int DM_COLOR = 0x00000800;
        public const int DM_DUPLEX = 0x00001000;
        public const int DM_COLLATE = 0x00008000;
        public const int DM_FORMNAME = 0x00010000;

        public const short DMORIENT_PORTRAIT = 1;
        public const short DMORIENT_LANDSCAPE = 2;
        public const short DMCOLOR_MONOCHROME = 1;
        public const short DMCOLOR_COLOR = 2;
        public const short DMDUP_SIMPLEX = 1;
        public const short DMDUP_VERTICAL = 2;   // long edge (portrait)
        public const short DMDUP_HORIZONTAL = 3; // short edge (portrait)
        public const short DMCOLLATE_FALSE = 0;
        public const short DMCOLLATE_TRUE = 1;

        private const int OffDeviceName = 0;
        private const int OffDriverVersion = 66;
        private const int OffSize = 68;
        private const int OffDriverExtra = 70;
        private const int OffFields = 72;
        private const int OffOrientation = 76;
        private const int OffPaperSize = 78;
        private const int OffPaperLength = 80;
        private const int OffPaperWidth = 82;
        private const int OffCopies = 86;
        private const int OffDefaultSource = 88;
        private const int OffColor = 92;
        private const int OffDuplex = 94;
        private const int OffCollate = 100;
        private const int OffFormName = 102;
        private const int MinimumSize = OffCollate + 2;

        private readonly byte[] _data;

        public DevMode(byte[] data)
        {
            if (data == null || data.Length < MinimumSize)
                throw new ArgumentException("DEVMODE inválido");
            _data = data;
        }

        public static DevMode FromPointer(IntPtr pointer, int size)
        {
            var data = new byte[size];
            Marshal.Copy(pointer, data, 0, size);
            return new DevMode(data);
        }

        public static DevMode FromBase64(string text)
        {
            try
            {
                if (string.IsNullOrEmpty(text))
                    return null;
                byte[] data = Convert.FromBase64String(text);
                if (data.Length < MinimumSize)
                    return null;
                var dm = new DevMode(data);
                return dm.TotalSize == data.Length ? dm : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        public string ToBase64() { return Convert.ToBase64String(_data); }

        public byte[] Bytes { get { return _data; } }

        public int TotalSize { get { return Size + DriverExtra; } }

        public DevMode Clone() { return new DevMode((byte[])_data.Clone()); }

        public string DeviceName { get { return ReadString(OffDeviceName, 32); } }

        public int DriverVersion { get { return BitConverter.ToUInt16(_data, OffDriverVersion); } }

        public int Size { get { return BitConverter.ToUInt16(_data, OffSize); } }

        public int DriverExtra { get { return BitConverter.ToUInt16(_data, OffDriverExtra); } }

        public int Fields
        {
            get { return BitConverter.ToInt32(_data, OffFields); }
            set { WriteInt32(OffFields, value); }
        }

        public bool Has(int field) { return (Fields & field) != 0; }

        public short Orientation
        {
            get { return ReadInt16(OffOrientation); }
            set { WriteInt16(OffOrientation, value); Fields |= DM_ORIENTATION; }
        }

        public short PaperSize { get { return ReadInt16(OffPaperSize); } }

        /// <summary>Selects a paper by its DMPAPER id and drops any custom length/width/form that would override it.</summary>
        public void SetPaperSize(short paperId)
        {
            WriteInt16(OffPaperSize, paperId);
            WriteInt16(OffPaperLength, 0);
            WriteInt16(OffPaperWidth, 0);
            if (_data.Length >= OffFormName + 64)
                Array.Clear(_data, OffFormName, 64);
            Fields = (Fields | DM_PAPERSIZE) & ~(DM_PAPERLENGTH | DM_PAPERWIDTH | DM_FORMNAME);
        }

        public short Copies
        {
            get { return ReadInt16(OffCopies); }
            set { WriteInt16(OffCopies, value); Fields |= DM_COPIES; }
        }

        public short DefaultSource
        {
            get { return ReadInt16(OffDefaultSource); }
            set { WriteInt16(OffDefaultSource, value); Fields |= DM_DEFAULTSOURCE; }
        }

        public short Color
        {
            get { return ReadInt16(OffColor); }
            set { WriteInt16(OffColor, value); Fields |= DM_COLOR; }
        }

        public short Duplex
        {
            get { return ReadInt16(OffDuplex); }
            set { WriteInt16(OffDuplex, value); Fields |= DM_DUPLEX; }
        }

        public short Collate
        {
            get { return ReadInt16(OffCollate); }
            set { WriteInt16(OffCollate, value); Fields |= DM_COLLATE; }
        }

        public string FormName { get { return _data.Length >= OffFormName + 64 ? ReadString(OffFormName, 32) : string.Empty; } }

        /// <summary>True when both DEVMODEs come from the same driver build, so private data is interchangeable.</summary>
        public bool IsCompatibleWith(DevMode other)
        {
            return other != null
                && DriverVersion == other.DriverVersion
                && Size == other.Size
                && DriverExtra == other.DriverExtra
                && string.Equals(DeviceName, other.DeviceName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Copies the DEVMODE into unmanaged memory. Free with Marshal.FreeHGlobal.</summary>
        public IntPtr ToHGlobal()
        {
            IntPtr p = Marshal.AllocHGlobal(Math.Max(_data.Length, TotalSize));
            Marshal.Copy(_data, 0, p, _data.Length);
            return p;
        }

        private short ReadInt16(int offset) { return BitConverter.ToInt16(_data, offset); }

        private void WriteInt16(int offset, short value)
        {
            _data[offset] = (byte)(value & 0xFF);
            _data[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private void WriteInt32(int offset, int value)
        {
            _data[offset] = (byte)(value & 0xFF);
            _data[offset + 1] = (byte)((value >> 8) & 0xFF);
            _data[offset + 2] = (byte)((value >> 16) & 0xFF);
            _data[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private string ReadString(int offset, int maxChars)
        {
            string s = Encoding.Unicode.GetString(_data, offset, maxChars * 2);
            int zero = s.IndexOf('\0');
            return zero >= 0 ? s.Substring(0, zero) : s;
        }
    }
}
