using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The report window: UIReportDialog (0x4e86, movie uireportdialog) with its C++ side as <see cref="ReportDialogController"/>.
/// The popup menu's Report item (0x1f5) opens it for a character (CClientPlatformBase::vfunc_48 @0x140c75e70,
/// ms2clientplatformbase.cpp:368); its send goes out as RequestReport through the live session.
/// STILL-OPEN: openers for chat lines, wall posters, design items, real estate pages and pets (their owning dialogs are not ported).
/// </summary>
public partial class HudScene
{
    ReportDialogController report;      // from open until the close
    MovieDialog reportMovie;            // the movie, from open until the unload

    bool ReportOpen => report != null && !report.IsClosed;

    /// <summary>Open the report window on a character: CClientPlatformBase::vfunc_48 (@0x140c75e70) returns when the report
    /// dialog is already open (FUN_141924630() == 1), so an open window keeps its target; else SetCharacterTarget, the open
    /// (FUN_141924680) and PlaySystemSound("PremiumShop_ReportSiren").</summary>
    void OpenReportCharacter(long characterId, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (ReportOpen) return;
        if (reportMovie != null) { reportMovie.Host.Unload(); reportMovie.QueueFree(); reportMovie = null; }
        var c = new ReportDialogController
        {
            Common = hudModel.Tables.Common,
            Send = p =>
            {
                if (Ms2Godot.Net.LiveSession.Instance is { } live) live.SendBuddy(p);
                else GD.Print($"report: offline, not sent: {p}");
            },
            Buddies = CommunityBook(),
        };
        c.SystemNotice += text => SystemNoticeText(text);
        c.Unloaded += () => { reportMovie?.Host.Unload(); reportMovie?.QueueFree(); reportMovie = null; };
        c.SetCharacterTarget(characterId, name);
        report = c;
        reportMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"report: load={reportMovie.Loaded} target={name}");
        uiRoot.AddChild(reportMovie);
        FieldAudio.Instance?.PlayUi(ReportDialogController.SirenSound);
    }
}
