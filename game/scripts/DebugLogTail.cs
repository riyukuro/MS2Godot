using Godot;
using Ms2.Ui.DebugInfo;

namespace Ms2Godot;

/// <summary>
/// Keeps the engine's newest log lines (print, GD.Print, push_error, push_warning and script errors: what the log file
/// gets) for the debug-info text. The engine calls it from any thread; it stores the line's reference in a fixed ring and
/// does nothing else, so a frame pays nothing for it (see <see cref="LogTail"/>). Always on, in every build.
/// </summary>
public partial class DebugLogTail : Logger
{
    static DebugLogTail instance;
    readonly LogTail tail = new(300);

    /// <summary>Registers the logger with the engine once (the first autoload's _EnterTree).</summary>
    public static void Install()
    {
        if (instance != null) return;
        instance = new DebugLogTail();
        OS.AddLogger(instance);
    }

    /// <summary>Takes the logger out of the engine again (the first autoload's exit); the lines are empty after.</summary>
    public static void Uninstall()
    {
        if (instance == null) return;
        OS.RemoveLogger(instance);
        instance = null;
    }

    /// <summary>The kept lines, oldest first; empty before <see cref="Install"/>.</summary>
    public static System.Collections.Generic.List<string> Lines() => instance?.tail.Snapshot() ?? new();

    public override void _LogMessage(string message, bool error) => tail.Add(message);

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
        Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        if (errorType != (int)ErrorType.Warning) ShaderStandIn.Told(rationale);
        string kind = errorType == (int)ErrorType.Warning ? "WARNING" : "ERROR";
        tail.Add($"{kind}: {(string.IsNullOrEmpty(rationale) ? code : rationale)} ({function} {file}:{line})");
        ((Godot.Collections.Array)scriptBacktraces)?.Dispose();   // a new wrapper per error: the tracker would hold it until the GC (generic Array<T> has no Dispose)
    }
}
