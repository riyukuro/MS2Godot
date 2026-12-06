using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The transparency gem setting window UIGemSettingDialog (0x4e75) as <see cref="GemSettingDialogController"/>: the character
/// window's gem config button opens it (UIMyInfoDialog::OnConfig, uimyinfodialog.cpp:729) over the gem's slot. Its OK sends
/// BadgeEquip mode 3; the gem's flags change when the server's badge packet comes back.
/// </summary>
public partial class HudScene
{
    GemSettingDialogController gemSetting;   // from open until the close
    MovieDialog gemSettingMovie;             // the movie, from open until the unload

    bool GemSettingOpen => gemSetting != null && !gemSetting.IsClosed;

    /// <summary>CUIService::OpenDialog(0x4e75) after DAT_1439f9284 = <paramref name="slot"/>: an open window keeps its movie (the
    /// slot it sends with is the new one).</summary>
    void OpenGemSetting(int slot)
    {
        if (GemSettingOpen) { gemSetting.Slot = slot; return; }
        if (gemSettingMovie != null) { gemSettingMovie.Host.Unload(); gemSettingMovie.QueueFree(); gemSettingMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var me = live != null ? live.Me : OfflineMe();
        var c = new GemSettingDialogController
        {
            Slot = slot,
            // GetTransparencyGem: the local player's gem of type 1 (PCGemEquip FUN_141270740(1)) and its IsSlotHidden flags
            TransparencyHidden = () => me.Gems?.FirstOrDefault(g => g != null && g.GemType == 1) is { } gem
                ? (gem.GemHidden is { Length: > 0 } h ? h : new bool[GemSettingDialogController.Boxes.Length])
                : null,
            Send = p => live?.SendGemSetting(p),
        };
        c.Unloaded += () =>
        {
            gemSettingMovie?.Host.Unload(); gemSettingMovie?.QueueFree(); gemSettingMovie = null;
        };
        gemSetting = c;
        gemSettingMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(gemSettingMovie);
    }

    // ---- the scripted live run's hooks ---------------------------------------------------------------------------------

    /// <summary>The character window's gem config button for a gem type (its OnConfig callback); the window opened first.</summary>
    public bool GemConfigScripted(int gemType) =>
        OpenMyInfoScripted() && !myInfo.OnCallback("OnConfig", new object[] { (double)gemType }) && GemSettingOpen;

    /// <summary>The window is open with its movie loaded.</summary>
    public bool GemSettingOpenScripted() => GemSettingOpen && gemSettingMovie?.Loaded == true;

    /// <summary>The open window's controller (the run reads and sets its boxes).</summary>
    public GemSettingDialogController GemSettingScripted() => GemSettingOpen ? gemSetting : null;

    /// <summary>One of the window movie's callbacks as the movie raises it; false while the window is shut.</summary>
    public bool GemSettingCallScripted(params object[] call)
    {
        if (!GemSettingOpenScripted()) return false;
        gemSettingMovie.Player.External?.Invoke(gemSettingMovie.Host.Id, call);
        return true;
    }
}
