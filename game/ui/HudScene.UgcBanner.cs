using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIUGCBannerDialog (0x4e70, movie <c>uiugcbannerdialog</c>, uiugcbannerdialog.cpp:161-808):
/// opened by <see cref="UgcManager.OpenBannerUpload"/> when the local player activates <see cref="RegistUgcActionState"/>
/// (action key 0x10) on an ad banner (<c>ad == 1</c>).
/// </summary>
public partial class HudScene
{
    UgcBannerDialogController bannerDialog;
    MovieDialog bannerDialogMovie;

    /// <summary>Open banner dialog, or null when closed.</summary>
    public UgcBannerDialogController BannerDialog => bannerDialog is { IsClosed: false } ? bannerDialog : null;

    /// <summary>CUIService::ToggleDialog(0x4e70) when closed: opens UIUGCBannerDialog over the HUD.</summary>
    void OpenBannerDialog()
    {
        if (GuideRefusesOpen("UGCBannerDialog")) return;
        if (bannerDialogMovie != null)
        {
            bannerDialogMovie.Host.Unload();
            bannerDialogMovie.QueueFree();
            bannerDialogMovie = null;
        }
        var c = new UgcBannerDialogController(Ugc());
        BindBoxAnswers();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (bannerDialogMovie == m) bannerDialogMovie = null;
        };
        bannerDialog = c;
        bannerDialogMovie = m;
        uiRoot.AddChild(m);
    }

    /// <summary>Opens the banner upload flow for <paramref name="bannerId"/> on <paramref name="fieldId"/> (RegistUgcAction 0x10).</summary>
    public bool OpenUgcBanner(int bannerId, int fieldId) =>
        Ugc().OpenBannerUpload(bannerId, fieldId, Net.LiveSession.Instance?.Me.User?.Level ?? 1);

    /// <summary>UIUGCBannerDialog::vfunc_72 (@0x141b34520): per-frame tick.</summary>
    void TickBannerDialog()
    {
        if (bannerDialog is { IsClosed: false } dlg)
            dlg.Tick((uint)Time.GetTicksMsec());
    }
}
