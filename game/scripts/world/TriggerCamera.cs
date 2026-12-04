using Godot;

namespace Ms2Godot.World;

/// <summary>
/// A camera mode's setting (Unk_CameraSetting, cameramode.h:50): field of view, the depth of field's near and far
/// distances, position and rotation in MS2 axes (z up; the rotation in degrees, <see cref="Ms2.Net.CameraMath.FromEuler"/>),
/// and whether the projection is orthographic.
/// </summary>
public struct CameraSetting
{
    public float Fov, DofNear, DofFar;
    public Vector3 Position, Rotation;
    public bool Ortho;

    /// <summary>
    /// from.Scaled(1 - t).Added(to.Scaled(t)) (camera.cpp:357-413): every number moves linearly; Scaled and Added keep
    /// the left side's ortho flag, so the result has from's.
    /// </summary>
    public static CameraSetting Lerp(in CameraSetting from, in CameraSetting to, float t) => new()
    {
        Fov = from.Fov * (1f - t) + to.Fov * t,
        DofNear = from.DofNear * (1f - t) + to.DofNear * t,
        DofFar = from.DofFar * (1f - t) + to.DofFar * t,
        Position = from.Position * (1f - t) + to.Position * t,
        Rotation = from.Rotation * (1f - t) + to.Rotation * t,
        Ortho = from.Ortho,
    };

    /// <summary>The Godot camera transform of the setting: the rotation's view direction, up and right vectors
    /// (<see cref="Ms2.Net.CameraMath.FromEuler"/>) and the position, each taken from MS2 axes (x, y, z) to (x, z, -y).</summary>
    public readonly Transform3D Transform()
    {
        // the 3x3 on the stack: a shown camera is placed every frame
        System.Span<double> m = stackalloc double[9];
        Ms2.Net.CameraMath.FromEuler(Rotation.X, Rotation.Y, Rotation.Z, m);
        Vector3 Col(System.Span<double> k, int c) => new((float)k[c], (float)k[6 + c], (float)-k[3 + c]);
        var dir = Col(m, 0);
        // Godot's camera looks along -z with +y up and +x right
        return new Transform3D(new Basis(Col(m, 2), Col(m, 1), -dir), new Vector3(Position.X, Position.Z, -Position.Y));
    }
}

/// <summary>A camera move between two settings (Unk_CameraFlyBy): its interpolator kind, duration in seconds, from and to.</summary>
public struct CameraFlyBy
{
    public int Kind;
    public float Duration;
    public CameraSetting From, To;
}

/// <summary>The field's follow camera (CTargetCameraMode) as the camera manager reads it.</summary>
public interface ITargetCamera
{
    /// <summary>The mode's setting (its fov, near, far, rotation, position and ortho getters).</summary>
    CameraSetting Setting { get; }
}

/// <summary>The follow camera's side of the local camera mode (0x10, <see cref="Ms2.Ui.LocalTargetCamera"/>), in MS2 axes.</summary>
public interface ILocalCameraFollow
{
    /// <summary>What the local mode's constructor reads of the follow mode (localtargetcameramode.cpp:80-131).</summary>
    Ms2.Ui.LocalCameraPrev LocalPrev { get; }
    /// <summary>m_50: the follow mode's distance (its vfunc_7 keeps it in g_143aef240 when m_bc is set).</summary>
    float FollowDistance { get; }
    /// <summary>The local mode's vfunc_7 (FUN_14183dfe0: m_c0 = shown, m_f8 = 1) and the follow mode's vfunc_6(1) after it
    /// (targetcameramode.cpp:137-160: m_f0 = 1): the follow camera eases on from the local mode's shown camera, its own
    /// distance and turn as they were.</summary>
    void TakeShown(Ms2.Ui.CameraPose shown);
    /// <summary>CameraMgr::SetTarget(player, 1) (camera.cpp:882-899) into the follow mode's vfunc_24 (targetcameramode.cpp:
    /// 364-397): m_f0 = 0, so the follow camera is placed at once, at <paramref name="distance"/> (null: the farthest, m_54)
    /// and the field's turn (m_68 = m_48).</summary>
    void Retarget(float? distance);
    /// <summary>GetModeType of the field's own camera while the manager runs it: 2 the follow mode, 0x12 the boss target
    /// mode (CBossTargetCamera, the map camera file's).</summary>
    int FieldModeType { get; }
    /// <summary>SetMode(2) or SetMode(0x12) (camera.cpp:2034-2036, 2159-2160): 2 puts the follow mode back (m_spTargetMode);
    /// 0x12 makes a new CBossTargetCamera, at its constructor's state (bosstargetcamera.cpp:131-138: no boss, the default
    /// data, m_68 = pi, m_6c = 1.3089969) and placed at once (its vfunc_6: m_f0 = 0).</summary>
    void SetFieldMode(int nMode);
}

/// <summary>
/// The part of CameraMgr (camera.cpp) the camera trigger objects drive: the follow mode (2, <see cref="ITargetCamera"/>),
/// the lock mode (4, CLockCameraMode, which does nothing per frame, lockcameramode.cpp:27) and the fly-by mode (3,
/// CFlyByCameraMode, flybycameramode.cpp) between them. A mode keeps the setting it last applied, and a new one starts
/// from the previous one's (CCameraMode::FUN_140afdaa0, cameramode.cpp:277-292).
/// <see cref="Shown"/> is what the camera shows while the mode is not the follow one.
/// The action camera (mode 5, CActionCameraMode) runs without a camera path scene (<see cref="ActionFrame"/>); the effect state is
/// <see cref="Effects"/>.
/// STILL-OPEN: a camera path scene (FUN_140aefb20) and the other modes; the depth of
/// field's drawing (the state is kept, FUN_1411780e0 gives the DoF post effect its near and far; the port has no such
/// effect), the orthographic projection, what reads the effects flag (m_244, FUN_140aed0f0: the camera effects of a scene);
/// the PC's FUN_1416781a0 on a mode change; the fly-by's mid-point helper FUN_14121f910.
/// The local camera mode (0x10, CLocalTargetCameraMode) runs over the field's local camera setups (<see cref="Setups"/>):
/// the trigger's LocalCamera packet enters and leaves an Operate 2 setup (<see cref="EnterLocal"/>), and each frame the
/// auto check enters an Operate 1 or 3 setup the player stands in (<see cref="AutoCheck"/>).
/// The packet's enter also runs from a local mode (the new one is built over it, <see cref="Ms2.Ui.LocalTargetCamera.AsPrev"/>).
/// STILL-OPEN (local mode): entering from the lock or fly-by mode (the constructor's non-target branch), which does nothing
/// here; leaving a local mode that was entered from another local mode (its m_1ec is 0x10, so FUN_140aed260 and the move
/// back's SetPendingMode set the local mode again with no setup started, the default Unk_CameraSetup of camera.cpp:529),
/// where the mode stays; a fly-by toward or from the local mode;
/// the camera's target an NPC (the packet's object id: SetTarget(npc), FUN_141bdb5a0, FUN_141bd9e60, m_27c); the order of
/// the auto check (WorldService's update, worldservice_1.cpp:9778) against CameraMgr::Update, taken as before it.
/// </summary>
public sealed class TriggerCamera
{
    public const int Target = 2, FlyBy = 3, Lock = 4, Action = 5, LocalTarget = 0x10, BossTarget = 0x12;

    readonly ITargetCamera target;
    int mode = Target;          // the current mode's type (GetModeType, camera.h:248)
    int flyToMode;              // CFlyByCameraMode::m_nMode
    CameraSetting modeSetting;  // the current lock / fly-by mode's m_setting
    CameraSetting setting;      // m_setting
    bool flyBy;                 // m_bFlyBy
    CameraFlyBy fly;            // m_flyBy
    int pendingMode;            // m_nPendingMode
    float interpElapsed, elapsed, duration;
    ILocalCameraFollow follow;
    Ms2.Ui.ILocalCameraTarget localTarget;
    System.Func<int, System.Numerics.Vector3, bool> localBoxContains;   // localTarget.BoxContains, made once in Bind: AutoCheck runs per frame
    Ms2.Ui.LocalTargetCamera local;
    bool keepDistance;          // the follow mode's m_bc (FUN_14183cc80)
    bool starting;              // StartLocal's SetMode, which a FUN_140aed1e0 (the setup's start) follows
    float keptDistance;         // g_143aef240

    /// <summary>m_entitySetups: the field's local camera setups (WorldService::FUN_141bbd640 at the field load).</summary>
    public readonly List<Ms2.Ui.LocalCameraSetup> Setups = new();
    /// <summary>The running local mode while the mode is <see cref="LocalTarget"/>.</summary>
    public Ms2.Ui.LocalTargetCamera Local => mode == LocalTarget ? local : null;

    /// <summary>The effect state the camera trigger objects drive: the depth of field request, the effects flag, the
    /// remembered setting's flag and the end interpolation (<see cref="Ms2.Ui.CameraEffectState"/>).</summary>
    public readonly Ms2.Ui.CameraEffectState Effects = new();
    /// <summary>The camera manager's shake queue and effects flag (m_244), the game's one by default.</summary>
    public Ms2.Formats.World.CameraEffects Shakes = Ms2Godot.Net.CameraShakes.Effects;
    CameraSetting saved;        // m_savedSetting (RememberSetting)

    /// <summary>The trigger service's FUN_1418631a0 (RunNextCameraStep), which Update calls after a pending mode.</summary>
    public System.Action RunNextCameraStep;

    public TriggerCamera(ITargetCamera target) { this.target = target; }

    /// <summary>Binds the follow camera's local-mode side and the camera target (the own player).</summary>
    public void Bind(ILocalCameraFollow f, Ms2.Ui.ILocalCameraTarget t) { follow = f; localTarget = t; localBoxContains = t != null ? t.BoxContains : null; }

    /// <summary>GetModeType: 2 follow, 3 fly-by, 4 lock, 0x10 local, 0x12 boss target (the field's own camera then).</summary>
    public int ModeType => mode == Target && follow != null ? follow.FieldModeType : mode;
    /// <summary>The mode a running fly-by ends in.</summary>
    public int FlyByMode => flyToMode;
    /// <summary>The mode set after the current fly-by, applied on the next <see cref="Update"/> (0: none).</summary>
    public int PendingMode => pendingMode;
    /// <summary>The current mode's setting (the follow mode's own while it is current).</summary>
    public CameraSetting Current => mode == Target ? target.Setting : mode == LocalTarget ? LocalSetting() : modeSetting;
    /// <summary>The current mode's setting while it is not the follow mode.</summary>
    public CameraSetting? Shown => mode == Target ? null : mode == LocalTarget ? LocalSetting() : modeSetting;

    // the local mode's m_setting: its fov and the shown camera (vfunc_39 puts it there)
    CameraSetting LocalSetting() => new()
    {
        Fov = local.Fov, DofNear = local.PreviousSetting.DofNear, DofFar = local.PreviousSetting.DofFar,
        Position = V(local.Shown.Position), Rotation = V(local.Shown.Rotation),
    };

    static Vector3 V(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    /// <summary>The follow mode's setting (GetTargetMode's getters).</summary>
    public CameraSetting TargetSetting => target.Setting;
    /// <summary>m_setting, the setting the next mode applies.</summary>
    public CameraSetting Setting => setting;
    public CameraFlyBy FlyByData => fly;

    /// <summary>SetPendingMode (camera.h:280): m_nPendingMode = <paramref name="n"/>; the next <see cref="Update"/> sets it.</summary>
    public void SetPendingMode(int n) => pendingMode = n;

    /// <summary>RememberSetting (@0x140aed180, camera.cpp:1304-1308): m_248 = 1 and m_savedSetting = the setting.</summary>
    public void RememberSetting(in CameraSetting s)
    {
        Effects.Remember();
        saved = s;
    }

    /// <summary>
    /// CameraMgr::FUN_140af1a90 (@0x140af1a90, camera.cpp:1658-1684), stopping the camera effects: the effect state is reset
    /// (the end interpolation back to 0), the shake queue is emptied and, with a remembered setting, the current mode takes it (fov, near, far, rotation,
    /// position, ortho).
    /// STILL-OPEN: the camera path scene and its effect list (none is ported); the follow mode taking the remembered setting
    /// (only the lock and action modes, which keep their own setting here, do).
    /// </summary>
    public void StopEffects()
    {
        Effects.StopEffects();
        Shakes.Clear();
        if (Effects.Remembered && mode is Lock or Action) modeSetting = saved;
    }

    /// <summary>FUN_140aed720 (camera.h:264): m_setting = setting.</summary>
    public void SetSetting(in CameraSetting s) => setting = s;

    /// <summary>MakeFlyBy (@0x140aeb1a0, camera.cpp:1252-1270): kind 1, the duration, from the current mode's setting to <paramref name="to"/>.</summary>
    public CameraFlyBy MakeFlyBy(float dur, in CameraSetting to) => new() { Kind = 1, Duration = dur, From = Current, To = to };

    /// <summary>SetFlyBy (@0x140aed580, camera.cpp:1018-1036): the next SetMode flies when the kind is not 0. Without a
    /// fly-by given, from is the current mode's setting.</summary>
    public void SetFlyBy(in CameraFlyBy? fb, int kind, float dur)
    {
        flyBy = kind != 0;
        if (fb is { } f) fly = f;
        else { fly.Kind = kind; fly.Duration = dur; fly.From = Current; }
    }

    /// <summary>
    /// SetMode (camera.cpp:1997-2185) for modes 2, 4, 5, 0x10 and 0x12 (3 and the others are ignored). With a fly-by set, a fly-by
    /// toward the mode starts from the current setting (m_setting takes it); with <paramref name="keep"/> its end takes
    /// the mode's fov, near, far, ortho and position, but not its rotation. The position is the mode's stored one
    /// (camera.cpp:2068): the follow mode's raised target plus eye offset (:2076-2083) is taken only when the current mode
    /// is already the follow mode, and this is called from the lock mode (GetModeType, camera.h:248, gives 4); the
    /// recomputed eye of :2086 is taken only without a camera target, which a field always has (its player). Without one the mode starts at once: the follow mode with its own setting (m_setting takes it), the
    /// lock mode with m_setting.
    /// </summary>
    public void SetMode(int nMode, bool keep)
    {
        if (nMode is not (Target or Lock or Action or LocalTarget or BossTarget)) return;
        if ((flyBy || mode == FlyBy) && (nMode == LocalTarget || mode == LocalTarget)) return;   // STILL-OPEN: no fly-by with the local mode
        if (nMode == LocalTarget && mode == LocalTarget && !starting) return;   // STILL-OPEN: the local mode again with no setup (class summary)
        pendingMode = 0;
        // the old mode's vfunc_7 (localtargetcameramode.cpp:147-155): a local mode started from the follow one hands it its
        // shown and placed cameras, also when the next mode is another local mode
        if (mode == LocalTarget && local.PreviousType == Target) follow?.TakeShown(local.Shown);
        if (flyBy)
        {
            setting = Current;
            if (keep)
            {
                // spNext: the follow mode, or a new lock mode, which starts from the current mode's setting
                var next = nMode == Target ? target.Setting : Current;
                fly.To.Fov = next.Fov;
                fly.To.DofNear = next.DofNear;
                fly.To.DofFar = next.DofFar;
                fly.To.Position = next.Position;
                fly.To.Ortho = next.Ortho;
            }
            modeSetting = Current;
            mode = FlyBy;
            flyToMode = nMode;
            flyBy = false;
            // CFlyByCameraMode::vfunc_6 (flybycameramode.cpp:115-150): a new interpolator over m_flyBy
            interpElapsed = elapsed = 0;
            duration = fly.Duration;
            return;
        }
        if (nMode is Target or BossTarget)
        {
            // the field's own camera: the follow mode, or a new boss target mode (the local mode's end into the mode it
            // started from, localtargetcameramode.cpp:228-231, or a fly-by's end)
            mode = Target;
            setting = target.Setting;
            local = null;
            follow?.SetFieldMode(nMode);
            // m_1b8: the depth of field is handed back only to the follow mode (m_spMode == m_spTargetMode, :2176-2183)
            if (nMode == Target) Effects.FollowModeSet(setting.DofNear, setting.DofFar);
            return;
        }
        if (nMode == LocalTarget)
        {
            // the follow mode's vfunc_7 (targetcameramode.cpp:162-166): g_143aef240 = m_bc ? m_50 : 0
            if (mode == Target) keptDistance = keepDistance ? follow.FollowDistance : 0;
            // the constructor over the current mode (the follow one, or the local one it replaces), then vfunc_11 .. vfunc_5
            // of m_setting (that mode's own, so they change nothing) and vfunc_6(1)
            local = new Ms2.Ui.LocalTargetCamera(mode == LocalTarget ? local.AsPrev() : follow.LocalPrev);
            mode = LocalTarget;
            return;
        }
        local = null;
        mode = nMode == Action ? Action : Lock;
        modeSetting = setting;
    }

    /// <summary>CameraMgr::Update (camera.cpp:819-825): a pending mode is set (with bKeep) and the next camera step runs;
    /// then the mode's frame.</summary>
    public void Update(float dt, int zoom = 0)
    {
        AutoCheck();
        if (pendingMode != 0)
        {
            SetMode(pendingMode, true);
            pendingMode = 0;
            RunNextCameraStep?.Invoke();
        }
        if (mode == FlyBy) FlyFrame(dt);
        else if (mode == Action) ActionFrame();
        else if (mode == LocalTarget)
        {
            local.Frame(dt, zoom, localTarget);
            if (local.PendingMode != 0) { pendingMode = local.PendingMode; local.PendingMode = 0; }
        }
    }

    /// <summary>
    /// CActionCameraMode::vfunc_8 (@0x140945060, actioncameramode.cpp:60-97) over a camera path scene that has run out
    /// (m_fMaxTime 0, the state a mode 5 object whose camera file is missing is in; the data has no such file): the frame ends
    /// the mode. With an end interpolation time (m_20) a fly-by (kind 0, linear) from the mode's setting to the follow mode's
    /// is set, then the follow mode is the pending mode and the effects stop (the next <see cref="Update"/> sets the mode and
    /// runs the next camera step).
    /// STILL-OPEN: a scene with a duration (the camera nif's animation and fov controllers, FUN_140aefb20); the owner's fov
    /// taking the effect's m_fFOV at the end; the stay-locked end (pending mode 4).
    /// </summary>
    void ActionFrame()
    {
        if (Effects.EndInterpolation != 0f)
        {
            var fb = new CameraFlyBy { Kind = 0, Duration = Effects.EndInterpolation, From = modeSetting, To = target.Setting };
            SetFlyBy(fb, 1, 1f);
        }
        pendingMode = Target;
        StopEffects();
    }

    /// <summary>FUN_140aed0d0 / m_24c: the local cameras are on (the field property kind 10 turns them off).</summary>
    public bool LocalCamerasOn = true;

    /// <summary>
    /// CameraMgr::FUN_140aecbb0 (@0x140aecbb0, camera.cpp:1143-1194), the LocalCamera packet: the first Operate 2 setup of
    /// that id (none for id 0 or an unknown id: nothing happens). In the follow mode the follow mode keeps its distance for
    /// the leave (FUN_14183cc80(1): m_bc = 1). Enter, from any mode (an auto local mode too): no fly-by, m_setting = the
    /// current mode's, the local mode (SetMode(0x10, 1) builds a new one over the current), and its Start with the setup.
    /// Leave: FUN_140aed260 (:1331-1346) back to the mode the local one started from (the follow
    /// one, or a new boss target mode), then SetTarget(player, 1), which places the follow camera at once at the kept distance (m_bc with a kept
    /// distance) or the farthest. Returns false when the id names no setup.
    /// </summary>
    public bool EnterLocal(int id, int objectId, bool enter)
    {
        if (id == 0 || Ms2.Ui.LocalCameraSetup.FindTrigger(Setups, id) is not { } s) return false;
        bool wasTarget = ModeType == Target;   // FUN_14183cc80(1) only in the follow mode (camera.cpp:1155-1158)
        if (wasTarget) keepDistance = true;
        if (enter)
        {
            if (!Ms2.Ui.LocalCameraModes.BuildsOverTargetMode(mode) || follow == null) return true;   // STILL-OPEN: from the lock or fly-by mode
            StartLocal(s);
            // STILL-OPEN: objectId != 0 (the camera's target an NPC)
        }
        else
        {
            if (mode == LocalTarget)
            {
                flyBy = false;
                int n = local.PreviousType != 0 ? local.PreviousType : Target;
                setting = ToSetting(local.PreviousSetting);
                SetMode(n, true);
            }
            // SetTarget(player, 1): m_spMode->vfunc_24, the follow mode's when it is current (the boss mode's, vfunc_6(0),
            // places a new boss mode at once, which it already is)
            if (ModeType == Target) follow?.Retarget(keepDistance && keptDistance != 0 ? keptDistance : null);
            if (wasTarget) keepDistance = false;
        }
        return true;
    }

    /// <summary>
    /// CameraMgr::FUN_140aece50 (@0x140aece50, camera.cpp:1197-1238): with the local cameras on, setups held, and a mode
    /// the check runs from (<see cref="Ms2.Ui.LocalCameraModes.AutoCheckRuns"/>: not the local one, not 1 or 3-10), the first Operate 1 setup within its
    /// Scope of the player or Operate 3 setup whose trigger box holds the player starts the local mode.
    /// </summary>
    public void AutoCheck()
    {
        if (!LocalCamerasOn || Setups.Count == 0 || !Ms2.Ui.LocalCameraModes.AutoCheckRuns(mode) || follow == null) return;
        if (localTarget?.Position is not { } p) return;
        if (Ms2.Ui.LocalCameraSetup.FindAuto(Setups, p, localBoxContains) is { } s) StartLocal(s);
    }

    void StartLocal(in Ms2.Ui.LocalCameraSetup s)
    {
        flyBy = false;
        setting = Current;
        starting = true;
        SetMode(LocalTarget, true);
        starting = false;
        local?.Start(s, localTarget);
    }

    static CameraSetting ToSetting(in Ms2.Ui.LocalCameraSetting s) => new()
    {
        Fov = s.Fov, DofNear = s.DofNear, DofFar = s.DofFar, Position = V(s.Position), Rotation = V(s.Rotation),
    };

    /// <summary>
    /// CFlyByCameraMode::vfunc_8 (@0x14121f260, flybycameramode.cpp:74-89) over the interpolator of the fly-by's kind
    /// (vfunc_6: 1 linear, 2 log, 3 exp, any other linear; flybycameramode.cpp:209-277): t = elapsed / duration, eased
    /// by FUN_141b6fdb0 (util.cpp:768-779) for log and exp; past 1 the interpolator calls back (FUN_14121f9f0: m_setting
    /// takes the mode's setting, the previous frame's, and the fly-by's mode becomes pending) and gives to, else
    /// from (1 - t) + to t. The rotation instead goes by the linear ratio, at most 1, through FUN_140afdec0.
    /// </summary>
    void FlyFrame(float dt)
    {
        interpElapsed += dt;
        float t = interpElapsed / fly.Duration;
        if (fly.Kind == 2) t = Mathf.Log(t * 10f + 1f) / 2.397895f;
        else if (fly.Kind == 3) t = (Mathf.Exp(t * 5f) - 1f) / 147.41316f;
        CameraSetting data;
        if (t > 1f)
        {
            setting = modeSetting;
            pendingMode = flyToMode;
            data = fly.To;
        }
        else data = CameraSetting.Lerp(fly.From, fly.To, t);
        elapsed += dt;
        float ratio = Mathf.Min(elapsed / duration, 1f);
        var (rx, ry, rz) = Ms2.Net.CameraMath.RotationLerp(ratio, (fly.From.Rotation.X, fly.From.Rotation.Y, fly.From.Rotation.Z),
                                                          (fly.To.Rotation.X, fly.To.Rotation.Y, fly.To.Rotation.Z));
        data.Rotation = new Vector3(rx, ry, rz);
        modeSetting = data;
    }
}
