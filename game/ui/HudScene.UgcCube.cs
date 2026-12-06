using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The UGC cube edit boxes CSceneStateGame::OnHomeAction opens: the notice cube's UIUGCCubeNoticeDialog (0x4f51, kind 12 sub 1,
/// FUN_140faf900) and the portal's UIUGCPortalDialog (0x4f1f, kind 6 sub 0, ReadPortal).
/// They follow <see cref="Net.LiveSession.HomeActionReceived"/> while the home access windows are bound.
/// </summary>
public partial class HudScene
{
    UgcCubeNoticeDialogController cubeNotice;   MovieDialog cubeNoticeMovie;
    UgcPortalDialogController ugcPortal;        MovieDialog ugcPortalMovie;
    UgcModelHouseDialogController modelHouse;   MovieDialog modelHouseMovie;
    BanTextChecker ugcCubeChecker;
    Action unbindUgcCube;

    void BindUgcCube(Net.LiveSession live)
    {
        UnbindUgcCube();
        Action<HomeActionPacket> onAction = p =>
        {
            if (p is HomeActionPacket.CubeNoticeEdit edit) EnsureCubeNotice().Open(edit);
            else if (p is HomeActionPacket.PortalSettings portal) EnsureUgcPortal().Open(portal);
        };
        live.HomeActionReceived += onAction;
        unbindUgcCube = () => live.HomeActionReceived -= onAction;
    }

    void UnbindUgcCube()
    {
        unbindUgcCube?.Invoke();
        unbindUgcCube = null;
    }

    BanTextChecker UgcCubeChecker() => ugcCubeChecker ??= BanTextChecker.FromPacks(assets.Packs, assets.Language);

    UgcCubeNoticeDialogController EnsureCubeNotice()
    {
        if (cubeNotice is { IsClosed: false }) return cubeNotice;
        var live = Net.LiveSession.Instance;
        var c = new UgcCubeNoticeDialogController
        {
            Send = p => live?.SendHomeAction(p) ?? false,
            Notice = SystemNoticeText,
            // FUN_1402266e0 is CBanTextChecker::CheckContentText (types 0xd8, s_ban_check_comment_err_any_word)
            Check = text => UgcCubeChecker().CheckContentText(text, out var msg) == 0 ? (true, "") : (false, msg),
        };
        c.OpenRequested = () => MountMini(c, () => cubeNoticeMovie, m => cubeNoticeMovie = m);
        return cubeNotice = c;
    }

    UgcPortalDialogController EnsureUgcPortal()
    {
        if (ugcPortal is { IsClosed: false }) return ugcPortal;
        var live = Net.LiveSession.Instance;
        var c = new UgcPortalDialogController
        {
            Send = p => live?.SendHomeAction(p) ?? false,
            MapRows = () =>
            {
                if (worldMapTable == null && assets != null && hudModel != null)
                    worldMapTable = Ms2.Ui.WorldMap.WorldMapTable.Load(assets.Packs, i => hudModel.Tables.MapName(i), ParentFieldOf);
                var visited = new HashSet<uint>(VisitedFieldIds());
                return UgcPortalDialogController.BuildMapRows(worldMapTable, visited, id => hudModel?.Tables.MapName(id));
            },
            FriendRows = () => live == null ? Array.Empty<(string, string)>() : UgcPortalDialogController.BuildFriendRows(live.Buddies.Buddies),
        };
        c.OpenRequested = () => MountMini(c, () => ugcPortalMovie, m => ugcPortalMovie = m);
        return ugcPortal = c;
    }

    /// <summary>
    /// The model house dialog (0x4f3f): the plot window's contract without a home (FindUGCModelHouseDialog, SetPlot(group),
    /// then OpenDialog while closed) and the learning quest's home goto (plot 0). The client keeps one dialog object, so an
    /// open one only takes the new plot.
    /// </summary>
    void OpenModelHouse(int plot)
    {
        if (ModelHouseOpen) { modelHouse.SetPlot(plot); return; }
        var live = Net.LiveSession.Instance;
        var c = new UgcModelHouseDialogController
        {
            Send = p => { if (live == null) return false; live.SendTalk(p); return true; },
            HasPlayer = () => hudModel.HasLocalPlayer,
        };
        c.SetPlot(plot);
        modelHouse = c;
        MountMini(c, () => modelHouseMovie, m => modelHouseMovie = m);
    }

    bool ModelHouseOpen => modelHouseMovie != null && modelHouse?.IsClosed == false;

    bool UgcPortalOpen => ugcPortalMovie != null && ugcPortal?.IsClosed == false;

    bool CubeNoticeOpen => cubeNoticeMovie != null && cubeNotice?.IsClosed == false;
}
