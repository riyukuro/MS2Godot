using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.ServerBlocks;

namespace Ms2Godot.Ui;

/// <summary>"Hide all" for what a server shows in panels and marks: a key on the PC, an entry of the open menu on a phone. Both switch
/// the saved option of the page "From the server", and both are there only while there is something to hide or to bring back.</summary>
public partial class HudScene
{
    static ServerBlockState BlocksOfServer => Net.LiveSession.Instance?.ServerBlocks;

    /// <summary>The key goes on to what else it may mean when a server shows nothing.</summary>
    bool ServerHideKey(InputEventKey k)
    {
        if (!k.Pressed || k.Echo || InputBlock.Active || BlocksOfServer is not { CanHide: true } || OwnActionOfKey(k) != KeyTable.ServerHideAction) return false;
        SwitchServerBlocks(byKey: true);
        return true;
    }

    /// <summary>What the player sees of it, and how it comes back, stands in a line: no window of the option says it here.</summary>
    void SwitchServerBlocks(bool byKey)
    {
        bool hide = !Settings.ServerHideAll;
        Settings.SaveServerHideAll(hide);
        string key = hide && byKey ? hudModel?.Keys?.GetActionKeyName(KeyTable.ServerHideAction, 0) : null;
        SystemNoticeText(!hide ? assets.Str("$s_ms2godot_server_shown")
            : string.IsNullOrEmpty(key) ? assets.Str("$s_ms2godot_server_hidden")
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, assets.Str("$s_ms2godot_server_hidden_key"), key), SystemTextController.Warning, false);
    }
}
