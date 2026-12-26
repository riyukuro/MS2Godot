using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIConstructHelpDialog (0x4e85, <see cref="ConstructHelpDialogController"/>): MyPC::vfunc_135 (@0x1415238d0, mypc.cpp:1364-1397)
/// opens it when the pc enters the cube mode and closes it when it leaves (<see cref="Ms2.Ui.CubeCraftState.ConstructHelpShown"/>).
/// </summary>
public partial class HudScene
{
    ConstructHelpDialogController constructHelp;
    MovieDialog constructHelpMovie;
    bool constructHelpWanted, constructHelpCompact;
    float constructHelpTaken;
    bool buildKeysAway;         // the list has given its place to the build mode's buttons (PlacePhoneHouse)

    bool ConstructHelpOpen => constructHelpMovie != null && constructHelp?.IsClosed == false;

    /// <summary>Opens or closes the dialog when the pc's cube mode change asked for it. It lists a keyboard's keys over the height of a
    /// phone's screen: with the compact controls it opens at the build palette's "?" only.</summary>
    void TickConstructHelp()
    {
        bool want = Ms2Godot.Net.LiveSession.Instance?.CubeCraft.ConstructHelpShown == true;
        if (!want) buildKeysAway = false;
        bool compact = want && (PhoneHelps || buildKeysAway);
        if (ConstructHelpOpen && LabConsoleTaken is var taken && taken != constructHelpTaken)
        {
            constructHelpTaken = taken;
            if (constructHelpMovie is { Fitted: null, Host: { } host }) constructHelp.Layout(host.Player.StageW, host.Player.StageH);      // beside the project window, or back
        }
        if (want == constructHelpWanted && compact == constructHelpCompact) return;
        (constructHelpWanted, constructHelpCompact) = (want, compact);
        SetConstructHelp(want && !compact);
    }

    /// <summary>OpenDialog(0x4e85) or CloseDialog(0x4e85).</summary>
    internal void SetConstructHelp(bool open)
    {
        if (!open)
        {
            if (ConstructHelpOpen) constructHelp.Close();
            return;
        }
        if (ConstructHelpOpen) return;
        if (constructHelpMovie != null)
        {
            constructHelpMovie.Host.Unload();
            constructHelpMovie.QueueFree();
            constructHelpMovie = null;
        }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = constructHelp = new ConstructHelpDialogController
        {
            PlotMode = () => live == null ? null : live.CubeMap.PlotMode == 1,
            ServiceReady = () => live != null,
            OwnHomeWithoutVisitors = () => live != null && live.FieldId is int id && HomeOptionHost.FieldIsHome(assets.Packs, id)
                && live.OwnsHome && live.CubeMap.Helpers.Count == 0,
            TakenRight = () => LabConsoleTaken,
        };
        c.GameExit += () => ShowGameExitBox(commonStrings);
        c.GameOption += () => OpenGameOption(0);
        var m = constructHelpMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (constructHelpMovie == m) constructHelpMovie = null;
        };
        uiRoot.AddChild(m);
    }
}
