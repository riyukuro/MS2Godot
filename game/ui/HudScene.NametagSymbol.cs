using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UINameTagSymbolSettingDialog (0x4ed5), the name tag symbol picker, with its C++ side as <see cref="NametagSymbolSettingController"/>.
/// The character window's symbol button toggles it (CUIService::ToggleDialog(0x4ed5), uimyinfodialog.cpp:404).
/// </summary>
public partial class HudScene
{
    NametagSymbolSettingController nametagSymbol;     // from open until the close
    MovieDialog nametagSymbolMovie;                   // the movie, from open until the unload

    bool NametagSymbolOpen => nametagSymbol != null && !nametagSymbol.IsClosed;

    /// <summary>ToggleDialog(0x4ed5): an open window closes (vfunc_67), a closed one opens.</summary>
    void ToggleNametagSymbol()
    {
        if (NametagSymbolOpen) { nametagSymbol.Close(); return; }
        if (nametagSymbolMovie != null) { nametagSymbolMovie.Host.Unload(); nametagSymbolMovie.QueueFree(); nametagSymbolMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var me = live != null ? live.Me : OfflineMe();
        var c = new NametagSymbolSettingController
        {
            Player = () => live != null ? live.SymbolPlayer() : OfflineSymbolPlayer(me.User),
            Current = () => me.Insignia,
            Send = p => live?.SendInsignia(p),
        };
        c.Unloaded += () =>
        {
            nametagSymbolMovie?.Host.Unload(); nametagSymbolMovie?.QueueFree(); nametagSymbolMovie = null;
        };
        nametagSymbol = c;
        nametagSymbolMovie = NewSymbolView();
        uiRoot.AddChild(nametagSymbolMovie);
    }

    static NametagSymbols.Player OfflineSymbolPlayer(Ms2.Net.Packets.UserBlock u) =>
        u == null ? null : new(u.Level, u.PrestigeLevel, u.GmGrade, Array.Empty<uint>(), 0);

    /// <summary>The live run's symbol step: opens the picker, picks the symbol's row with onOk(id); true when the picker was open and
    /// the symbol is one of its rows.</summary>
    internal bool PickNametagSymbolScripted(ushort id)
    {
        if (!NametagSymbolOpen) ToggleNametagSymbol();
        if (!NametagSymbolOpen || !nametagSymbol.Rows.Contains(id)) return false;
        return nametagSymbol.OnCallback("onOk", new object[] { (int) id });
    }
}
