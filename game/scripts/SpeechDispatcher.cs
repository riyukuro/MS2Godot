using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Ms2Godot;

/// <summary>
/// Whether Linux's speech service (speech-dispatcher) answers, asked the way the engine does (tts_linux.cpp: libspeechd's
/// spd_open, which also starts the service where the system allows it), but without the engine's error when it does not.
/// </summary>
static class SpeechDispatcher
{
    const string Library = "libspeechd.so.2";   // the engine's own (speechd-so_wrap.c)

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    delegate IntPtr Open(string client, string connection, string user, int mode);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Close(IntPtr connection);

    /// <summary>Looks for the service on a pool thread (starting it can take a second).</summary>
    public static Task<bool> Look() => Task.Run(Answers);

    static bool Answers()
    {
        if (!NativeLibrary.TryLoad(Library, out var lib)) return false;
        // the library stays loaded when the service answers: the engine opens it next
        bool answers = false;
        try
        {
            if (!NativeLibrary.TryGetExport(lib, "spd_open", out var open) || !NativeLibrary.TryGetExport(lib, "spd_close", out var close)) return false;
            var connection = Marshal.GetDelegateForFunctionPointer<Open>(open)("MS2Godot", "voices", null, 0);   // SPD_MODE_SINGLE
            answers = connection != IntPtr.Zero;
            if (answers) Marshal.GetDelegateForFunctionPointer<Close>(close)(connection);
            return answers;
        }
        finally { if (!answers) NativeLibrary.Free(lib); }
    }
}
