using System;
using System.Numerics;
using Ms2.Avm2;
using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UISceneGameBeautyShop (0x620001f, uiscenegame.cpp:401-697): the sub scene the beauty shop dialog lives in. It keeps what the talk
/// and the function cube tell it before the scene opens (the npc, the dialog to open, the cube), computes the salon player spot
/// (FUN_141ac8e90 @0x141ac8e90) and beauty camera pose (FUN_141ac8b00 @0x141ac8b00, FUN_141ac9310 @0x141ac9310), and coordinates
/// entering/leaving the beauty camera (RestoreFollowCamera @0x141ac8660, SetBeautyShopCamera @0x141ac87b0, FUN_141ac8710 @0x141ac8710,
/// FUN_141ac8900 @0x141ac8900). The scene's own movie (<see cref="SceneGameBeautyShopController"/>) raises "OnExit" into <see cref="OnExit"/>.
/// </summary>
public sealed class BeautyShopScene
{
    /// <summary>SetBeautyShopCamera (@0x141ac87b0 :566) and FUN_141ac8900 (@0x141ac8900 :587) fly-by durations in seconds.</summary>
    public const float EnterFlyDuration = 0.8f, LeaveFlyDuration = 1.0f;

    /// <summary>The npc's portal/object id (m_b0 / m_b4 as the "moveMyPC" message's two values) and the dialog the scene opens (m_ac).</summary>
    public int NpcObjectId { get; private set; }
    public uint NpcId { get; private set; }
    public int DialogId { get; private set; }
    /// <summary>SetDialogMode (@0x141ac8e70, m_a8): non-zero opens UI 0x4e79 whatever the dialog id is.</summary>
    public int DialogMode { get; private set; }
    /// <summary>"setCubeID": the function cube the scene was opened from; empty for the npc and item routes.</summary>
    public string CubeId { get; private set; } = "";
    /// <summary>True between <see cref="Enter"/> and <see cref="Leave"/>.</summary>
    public bool Active { get; private set; }

    /// <summary>The send for the cube close (FunctionCube mode 7).</summary>
    public Action<FunctionCubeStoreCloseRequest> Send;
    /// <summary>OnExit with the dialog open: the dialog's OnMessage answers (UIBeautyShopDialog @0x1418c43e0, :651 RequestClose).</summary>
    public Action DialogExit;
    /// <summary>OnExit with no dialog: SetSubSceneId(0x620001d), back to the field.</summary>
    public Action LeaveToField;
    /// <summary>Host hook for FUN_141ac8e90 + RestoreFollowCamera + SetBeautyShopCamera (portal/object id, npc id).</summary>
    public Action<int, uint> OnEnterPositionAndCamera;
    /// <summary>Host hook for FUN_141ac8710 + FUN_141ac8900 (restore facing and fly camera back).</summary>
    public Action OnLeavePositionAndCamera;
    /// <summary>Host predicate returning whether the player is in a home (CHouseService::IsInHome, uiscenegame.cpp:593).</summary>
    public Func<bool> IsInHome = () => false;
    /// <summary>Optional hook receiving the client camera leave mode (0x11 home, keep=false; or 2 target, keep=true).</summary>
    public Action<int, bool> OnLeaveCameraMode;

    /// <summary>FUN_141ac8900 (@0x141ac8900, uiscenegame.cpp:593-606): home leaves with SetMode(0x11, 0), field with SetMode(2, 1).</summary>
    public static (int Mode, bool KeepTarget) LeaveCameraTarget(bool inHome) => inHome ? (0x11, false) : (2, true);

    public void SetDialogMode(int mode) => DialogMode = mode;

    /// <summary>
    /// FUN_141ac8b00 (@0x141ac8b00, uiscenegame.cpp:611-639) and FUN_141ac9310 (@0x141ac9310, :700-709):
    /// computes the beauty shop camera eye, Euler rotation (degrees), and look-at target in MS2 axes (Z-up).
    /// The eye stands 350 units in front of the player at +80 Z; the look-at shifts -50 along the right axis at +80 Z.
    /// </summary>
    public static (Vector3 Eye, Vector3 Rotation, Vector3 LookAt) ComputeCameraPose(Vector3 playerPos, Vector3 camRot, bool homeTopDown = false)
    {
        Span<double> m = stackalloc double[9];
        CameraMath.FromEuler(camRot.X, camRot.Y, camRot.Z, m);
        double ax = m[0], ay = m[3], az = m[6];
        if (homeTopDown)
        {
            // FromEulerAnglesXYZ(-90, 0, 0) in Gamebryo right-mul: rotates col0 around X before projecting onto XY (:620-625)
            Span<double> mx = stackalloc double[9];
            CameraMath.FromEuler(-90f, 0f, 0f, mx);
            double nx = ax * mx[0] + ay * mx[3] + az * mx[6];
            double ny = ax * mx[1] + ay * mx[4] + az * mx[7];
            ax = nx; ay = ny;
        }
        az = 0;
        double len = Math.Sqrt(ax * ax + ay * ay);
        if (len > 1e-6) { ax /= len; ay /= len; }
        else { ax = 0; ay = 1; }
        // kB = -(kA x UNIT_Z) = (-kA.y, kA.x, 0) (:627, :708)
        var kA = new Vector3((float)-ax, (float)-ay, 0f);   // negated at :631
        var kB = new Vector3((float)-ay, (float)ax, 0f);
        var eye = playerPos + kA * 350f + new Vector3(0f, 0f, 80f);       // kP (:632-633)
        var lookAt = playerPos + kB * -50f + new Vector3(0f, 0f, 80f);    // kQ (:634-635)
        var (rx, ry, rz) = CameraMath.Euler(eye.X, eye.Y, eye.Z, lookAt.X, lookAt.Y, lookAt.Z);
        return (eye, new Vector3(rx, ry, rz), lookAt);
    }

    /// <summary>
    /// FUN_141ac8e90 (@0x141ac8e90, uiscenegame.cpp:650-679): positions the player onto the salon portal (m_b0) if present,
    /// else 100 units in front of the NPC (m_b4) along the horizontal camera-to-player direction, lifting the ground hit by +1 Z.
    /// Returns null if neither target hits ground.
    /// </summary>
    public static Vector3? ComputePlayerPosition(Vector3 playerPos, Vector3 camPos, Vector3? portalPos, Vector3? npcPos,
        Func<Vector3, Vector3?> rayCastGround)
    {
        if (rayCastGround == null) return null;
        if (portalPos is { } p && rayCastGround(p) is { } portalHit)
            return portalHit + new Vector3(0f, 0f, 1f);
        if (npcPos is { } npc)
        {
            var dir = playerPos - camPos;
            float len = dir.Length();
            if (len > 1e-6f) dir /= len;
            else dir = Vector3.Zero;
            dir.Z = 0f;
            var from = npc - dir * 100f;
            if (rayCastGround(from) is { } npcHit)
                return npcHit + new Vector3(0f, 0f, 1f);
        }
        return null;
    }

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
    public void EnterFromCube(string cubeId)
    {
        keys.Take();   // vfunc_48 takes 0x3eb on every enter, the cube route (OpenCubeSubScene) included (uiscenegame.cpp:419-436)
        OnMessage("setCubeID", cubeId ?? "");
    }

    /// <summary>The scene movie's "OnExit" callback (vfunc_28 @0x141ac8370, :497-513).</summary>
    public bool OnExit()
    {
        if (DialogId != 0) DialogExit?.Invoke();
        else LeaveToField?.Invoke();
        return true;
    }

    /// <summary>The dialog is open (vfunc_48 @0x141ac8010 opens <c>DialogMode != 0 ? 0x4e79 : DialogId</c>): the id it opens.</summary>
    public int OpensDialog => DialogMode != 0 ? 0x4e79 : DialogId;

    /// <summary>The own pc's move key: the scene's enter takes it (vfunc_48 @0x141ac8010, uiscenegame.cpp:425: FUN_141901390(0, 0x3eb)),
    /// its leave gives it back (vfunc_49 @0x141ac8130, :447).</summary>
    readonly KeyLayerHold keys = new(KeyLayerHold.Move, 0x3eb);

    public bool KeysHeld => keys.Held;

    /// <summary>vfunc_48 / FUN_141ac8e90 (@0x141ac8e90, :650-686): positions the player, faces south, and starts the beauty camera fly-by.</summary>
    public void Enter()
    {
        if (Active) return;
        Active = true;
        keys.Take();
        OnEnterPositionAndCamera?.Invoke(NpcObjectId, NpcId);
    }

    /// <summary>vfunc_49 (@0x141ac8130, :442-465), the scene closes: restores player facing and camera (FUN_141ac8710, FUN_141ac8900),
    /// clears the dialog id, the npc and the dialog mode; a cube id sends FunctionCube mode 7 with it and is cleared.</summary>
    public void Leave()
    {
        keys.Give();
        if (Active)
        {
            Active = false;
            var (mode, keep) = LeaveCameraTarget(IsInHome?.Invoke() ?? false);
            OnLeaveCameraMode?.Invoke(mode, keep);
            OnLeavePositionAndCamera?.Invoke();
        }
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
