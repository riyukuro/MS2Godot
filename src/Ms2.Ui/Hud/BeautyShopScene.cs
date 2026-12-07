using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UISceneGameBeautyShop (0x620001f, uiscenegame.cpp:401-697): the sub scene the beauty shop dialog lives in. It keeps what the talk
/// and the function cube tell it before the scene opens (the npc, the dialog to open, the cube) and what it does on leaving.
/// <para>STILL-OPEN: the camera (SetBeautyShopCamera @0x141ac87b0, FUN_141ac8900 @0x141ac8900, RestoreFollowCamera @0x141ac8660),
/// the player's move to the npc's portal or the npc (FUN_141ac8e90 @0x141ac8e90), the ride-off request and the player state changes
/// (FUN_141ac8710 @0x141ac8710): they sit on CameraMgr, the physics ray cast and PCBase states, which the port does not have. The
/// scene's own movie (<see cref="SceneGameBeautyShopController"/>) raises "OnExit" into <see cref="OnExit"/>.</para>
/// </summary>
public sealed class BeautyShopScene
{
    /// <summary>The npc's object id (m_b0 / m_b4 as the "moveMyPC" message's two values) and the dialog the scene opens (m_ac).</summary>
    public int NpcObjectId { get; private set; }
    public uint NpcId { get; private set; }
    public int DialogId { get; private set; }
    /// <summary>SetDialogMode (@0x141ac8e70, m_a8): non-zero opens UI 0x4e79 whatever the dialog id is.</summary>
    public int DialogMode { get; private set; }
    /// <summary>"setCubeID": the function cube the scene was opened from; empty for the npc and item routes.</summary>
    public string CubeId { get; private set; } = "";

    /// <summary>The send for the cube close (FunctionCube mode 7).</summary>
    public Action<FunctionCubeStoreCloseRequest> Send;
    /// <summary>OnExit with the dialog open: the dialog's OnMessage answers (UIBeautyShopDialog @0x1418c43e0, :651 RequestClose).</summary>
    public Action DialogExit;
    /// <summary>OnExit with no dialog: SetSubSceneId(0x620001d), back to the field.</summary>
    public Action LeaveToField;

    public void SetDialogMode(int mode) => DialogMode = mode;

    /// <summary>OnMessage (@0x141ac84a0, :516-535): moveMyPC (i32, u32), openDialog (i32 UI id), setCubeID (string). False for others.</summary>
    public bool OnMessage(string method, params object[] args)
    {
        switch ((method ?? "").ToLowerInvariant())
        {
            case "movemypc":
                NpcObjectId = args.Length > 0 ? Rt.ToInt32(args[0]) : 0;
                NpcId = args.Length > 1 ? Rt.ToUint32(args[1]) : 0;
                return true;
            case "opendialog": DialogId = args.Length > 0 ? Rt.ToInt32(args[0]) : 0; return true;
            case "setcubeid": CubeId = args.Length > 0 ? Rt.ToString(args[0]) : ""; return true;
        }
        return false;
    }

    /// <summary>
    /// A cube's sub scene (CFunctionCubeObject::OpenCubeSubScene @0x141228200, functioncubeobject.cpp:1059-1070, OpenSubKindDialog
    /// case 5): the scene's "setCubeID" with the cube's id; no dialog is asked, so the scene opens alone and its "OnExit" goes back
    /// to the field (<see cref="LeaveToField"/>), whose leaving sends FunctionCube mode 7 with the id (<see cref="Leave"/>). The
    /// caller enters the sub scene (SetSubScene(0x620001f)) after it.
    /// </summary>
    public void EnterFromCube(string cubeId) => OnMessage("setCubeID", cubeId ?? "");

    /// <summary>The scene movie's "OnExit" callback (vfunc_28 @0x141ac8370, :497-513).</summary>
    public bool OnExit()
    {
        if (DialogId != 0) DialogExit?.Invoke();
        else LeaveToField?.Invoke();
        return true;
    }

    /// <summary>The dialog is open (vfunc_48 @0x141ac8010 opens <c>DialogMode != 0 ? 0x4e79 : DialogId</c>): the id it opens.</summary>
    public int OpensDialog => DialogMode != 0 ? 0x4e79 : DialogId;

    /// <summary>vfunc_49 (@0x141ac8130, :442-465), the scene closes: the dialog id, the npc and the dialog mode are cleared; a cube id
    /// sends FunctionCube mode 7 with it and is cleared.</summary>
    public void Leave()
    {
        DialogId = 0;
        NpcObjectId = 0;
        NpcId = 0;
        DialogMode = 0;
        if (CubeId.Length == 0) return;
        var cube = CubeId;
        CubeId = "";
        Send?.Invoke(new FunctionCubeStoreCloseRequest(cube));
    }
}
