using System;
using System.Runtime.InteropServices;

namespace MultiPrint.Shell
{
    /// <summary>
    /// A COM object built by hand, the way a C program builds one: a pointer to a table of function pointers,
    /// answering QueryInterface for IUnknown and one interface only.
    ///
    /// Why not a .NET object: handed to CoRegisterClassObject as is (a COM-callable wrapper), it is accepted, yet on
    /// current Windows the DCOM service never sees the registration (System event 10010, "did not register with
    /// DCOM within the required timeout"). Explorer then waits two minutes for the class and gives up, and the
    /// window opened by the context menu stays empty. The same class built in C, or like this, answers at once.
    ///
    /// The object lives as long as the process: AddRef and Release only count, nothing is ever freed.
    /// </summary>
    internal sealed class NativeComObject
    {
        private const int S_OK = 0;
        private const int E_NOINTERFACE = unchecked((int)0x80004002);
        private const int E_POINTER = unchecked((int)0x80004003);
        private static readonly Guid IID_IUnknown = new Guid("00000000-0000-0000-C000-000000000046");

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int QueryInterfaceMethod(IntPtr self, IntPtr iid, IntPtr result);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint CountMethod(IntPtr self);

        private readonly Guid _interface;
        private readonly Delegate[] _methods; // the native entry points live as long as their delegates
        private int _references = 1;

        /// <param name="iid">The interface the methods implement, after IUnknown's three.</param>
        /// <param name="methods">Delegates of [UnmanagedFunctionPointer(StdCall)] types whose first parameter is the object, in vtable order.</param>
        public NativeComObject(Guid iid, params Delegate[] methods)
        {
            _interface = iid;
            _methods = new Delegate[3 + methods.Length];
            _methods[0] = new QueryInterfaceMethod(QueryInterface);
            _methods[1] = new CountMethod(AddRef);
            _methods[2] = new CountMethod(Release);
            Array.Copy(methods, 0, _methods, 3, methods.Length);

            IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * _methods.Length);
            for (int i = 0; i < _methods.Length; i++)
                Marshal.WriteIntPtr(table, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_methods[i]));

            Pointer = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(Pointer, table);
        }

        /// <summary>The interface pointer to hand to COM.</summary>
        public IntPtr Pointer { get; private set; }

        /// <summary>QueryInterface with a pointer to the IID, as COM passes it; writes the result (or null) to <paramref name="result"/>.</summary>
        public int QueryInterface(IntPtr iid, IntPtr result)
        {
            if (result == IntPtr.Zero)
                return E_POINTER;
            if (iid != IntPtr.Zero)
            {
                Guid requested = ReadGuid(iid);
                if (requested == IID_IUnknown || requested == _interface)
                {
                    System.Threading.Interlocked.Increment(ref _references);
                    Marshal.WriteIntPtr(result, Pointer);
                    return S_OK;
                }
            }

            Marshal.WriteIntPtr(result, IntPtr.Zero);
            return E_NOINTERFACE;
        }

        private int QueryInterface(IntPtr self, IntPtr iid, IntPtr result)
        {
            try
            {
                return QueryInterface(iid, result);
            }
            catch (Exception)
            {
                return E_NOINTERFACE;
            }
        }

        private uint AddRef(IntPtr self)
        {
            return (uint)System.Threading.Interlocked.Increment(ref _references);
        }

        private uint Release(IntPtr self)
        {
            // The object is never freed, so the count stops at 1: a stray extra Release does no harm.
            int left = System.Threading.Interlocked.Decrement(ref _references);
            if (left >= 1)
                return (uint)left;
            System.Threading.Interlocked.Exchange(ref _references, 1);
            return 1;
        }

        /// <summary>A GUID as it lies in memory (REFIID).</summary>
        public static Guid ReadGuid(IntPtr pointer)
        {
            var bytes = new byte[16];
            Marshal.Copy(pointer, bytes, 0, 16);
            return new Guid(bytes);
        }
    }
}
