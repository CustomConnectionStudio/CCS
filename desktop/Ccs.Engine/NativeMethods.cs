using System.Runtime.InteropServices;

namespace Ccs.Engine;

/// <summary>P/Invoke surface of ccs_engine.dll (see engine/ccs-ffi/src/lib.rs).</summary>
internal static class NativeMethods
{
    private const string Dll = "ccs_engine";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr ccs_open([MarshalAs(UnmanagedType.LPUTF8Str)] string configJson, out IntPtr errorOut);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr ccs_call(
        IntPtr handle,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string method,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string argsJson);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void ccs_close(IntPtr handle);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void ccs_free(IntPtr s);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr ccs_version();

    /// <summary>Copy a string returned by the engine and release the native buffer.</summary>
    internal static string Take(IntPtr p)
    {
        if (p == IntPtr.Zero) return string.Empty;
        try { return Marshal.PtrToStringUTF8(p) ?? string.Empty; }
        finally { ccs_free(p); }
    }
}
