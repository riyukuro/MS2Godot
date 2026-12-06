using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIGameMakerMainDialog (client/ms2/uigamemakermaindialog.cpp, UI id 0x4f6f, type name "GameMakerMainDialog", movie
/// uigamemakermaindialog): the script console of the game maker. vfunc_28 (@0x140c19520) takes OnOpen (a file dialog with the
/// filter "Lua Script (*.lua)|*.lua|"; the chosen path is kept and its file name goes to the movie's "setLabel"), OnPlay (reads the
/// kept file and sends Ugd, i16 0x1e and the text up to its first NUL), OnConsole (nothing) and OnExecute (the command text; empty is ignored, else the
/// same Ugd packet). vfunc_43 (@0x140c19a30) puts the entity at align 8, (-5, -5).
/// <para>STILL-OPEN: the Maple2 server has no Ugd handler; OnPlay with no kept path opens "" in the client (CFile::Open fails and
/// throws); here nothing is sent then.</para>
/// </summary>
public sealed class GameMakerMainDialogController : UiController
{
    public const int UiId = 0x4f6f;
    public const string Filter = "Lua Script (*.lua)|*.lua|";

    public override string Movie => "uigamemakermaindialog";
    protected override string EntityMethod => "setLabel";
    /// <summary>GetTypeName (@0x140c194b0).</summary>
    public override string TypeName => "GameMakerMainDialog";

    string path = "";   // m_strPath

    /// <summary>CFileDialog::DoModal for <see cref="Filter"/>: answers (path, file name) through the callback, or null when the user
    /// cancels (the client's dialog is modal; a host that cannot block answers later).</summary>
    public Action<Action<(string Path, string FileName)?>> ChooseFile = done => done(null);
    /// <summary>CFile::Open + Read of a path: the file's text; null when it cannot be read.</summary>
    public Func<string, string> ReadFile = _ => null;
    /// <summary>FUN_140710590: sends a packet; false when it did not go out.</summary>
    public Func<IOutPacket, bool> Send = _ => false;

    public string Path => path;

    /// <summary>vfunc_28 (@0x140c19520): UIDialog's, then OnOpen, OnPlay, OnConsole and OnExecute (compared without case).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnOpen", StringComparison.OrdinalIgnoreCase)) { Open(); return true; }
        if (string.Equals(name, "OnPlay", StringComparison.OrdinalIgnoreCase)) { Play(); return true; }
        if (string.Equals(name, "OnConsole", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "OnExecute", StringComparison.OrdinalIgnoreCase))
        {
            if (args is { Length: > 0 }) Execute(Ms2.Avm2.Rt.ToString(args[0]));
            return true;
        }
        return false;
    }

    void Open()
    {
        ChooseFile(f =>
        {
            if (f is not { } v || IsClosed) return;
            path = v.Path;
            if (Host?.Entity != null) Host.Invoke(Host.Entity, "setLabel", v.FileName);
        });
    }

    void Play()
    {
        if (path.Length == 0) return;
        if (ReadFile(path) is not { } text) return;
        int end = text.IndexOf('\0');                          // WriteString of the read buffer: up to the first NUL (uigamemakermaindialog.cpp:84-87)
        Send(new UgdScriptRequest(end >= 0 ? text[..end] : text));
    }

    void Execute(string command)
    {
        if (string.IsNullOrEmpty(command)) return;
        Send(new UgdScriptRequest(command));
    }

    /// <summary>vfunc_43 (@0x140c19a30): ASDialog::vfunc_2(8, -5, -5).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Host?.Entity == null) return;
        Host.Align(Host.Entity, 8, -5, -5);
    }
}
