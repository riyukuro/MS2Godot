using System;
using Godot;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The UGC cube edit boxes CSceneStateGame::OnHomeAction opens: the notice cube's UIUGCCubeNoticeDialog (0x4f51, kind 12 sub 1,
/// FUN_140faf900). They follow <see cref="Net.LiveSession.HomeActionReceived"/> while the home access windows are bound.
/// </summary>
public partial class HudScene
{
    UgcCubeNoticeDialogController cubeNotice;   MovieDialog cubeNoticeMovie;
    BanTextChecker ugcCubeChecker;
    Action unbindUgcCube;

    void BindUgcCube(Net.LiveSession live)
    {
        UnbindUgcCube();
        Action<HomeActionPacket> onAction = p =>
        {
            if (p is HomeActionPacket.CubeNoticeEdit edit) EnsureCubeNotice().Open(edit);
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

    bool CubeNoticeOpen => cubeNoticeMovie != null && cubeNotice?.IsClosed == false;
}
