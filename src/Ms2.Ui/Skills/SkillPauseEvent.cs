namespace Ms2.Ui.Skills;

/// <summary>
/// StateSkill's hit pause (Unk_SkillPauseEvent, the state's m_pause, stateskill.cpp:205-306): an own hit arms it with the
/// attack that has a &lt;pause&gt; (<see cref="Arm"/>), the sequence's "pauseEvent" text key starts it (<see cref="Start"/>),
/// whichever comes second; while it runs the owner's animation holds (GameObject::FUN_14123d7a0("skill", 1),
/// <see cref="Paused"/>) and the start may add a camera shake. Times are game seconds (CMainSystem::GetGameTime).
/// Nothing here allocates.
/// </summary>
public sealed class SkillPauseEvent
{
    SkillAttackData attack;   // m_pAttack
    double start;             // m_fStart
    double pending;           // m_fPending: a key's time that came before the arm

    /// <summary>The armed attack (m_pAttack), null when not armed.</summary>
    public SkillAttackData Attack => attack;

    /// <summary>The owner's "skill" pause key (GameObject::FUN_14123d7a0, gameobject.cpp:902-910): set by a start, cleared by
    /// the end or a stop.</summary>
    public bool Paused { get; private set; }

    /// <summary>Unk_SkillPauseEvent::IsPauseRunning @0x1417e4e40 (:302-306): armed and started.</summary>
    public bool IsRunning => attack != null && start > 0;

    /// <summary>
    /// SkillDataTableCli::FindSkillAttack @0x140aae660 (skilldatatablecli.cpp:91-97) through SkillLevelData::FUN_140804030
    /// (skillleveldata.cpp:767-777) and SkillMotionData::FUN_140807f20 (:1099-1108): the level's first attack, motion by
    /// motion, whose point is <paramref name="point"/> (CString ==, case sensitive) and that has a pause
    /// (<see cref="SkillPause.Has"/>); null without one.
    /// </summary>
    public static SkillAttackData FindAttack(SkillLevelData level, string point)
    {
        if (level == null) return null;
        foreach (var m in level.Motions)
            foreach (var a in m.Attacks)
                if (a.Pause.Has && string.Equals(a.Point, point, System.StringComparison.Ordinal)) return a;
        return null;
    }

    /// <summary>
    /// Unk_SkillPauseEvent::ArmPause @0x1417e4810 (:219-233): nothing when armed already or the level has no such attack
    /// (<see cref="FindAttack"/>); else armed with it, not started, and a key that came first starts it now at its own time
    /// (<see cref="Start"/>). True when that start asks for the camera shake (<paramref name="shakeAt"/> its start).
    /// </summary>
    public bool Arm(SkillLevelData level, string point, float fps, out double shakeAt)
    {
        shakeAt = 0;
        if (attack != null) return false;
        var a = FindAttack(level, point);
        if (a == null) return false;
        start = 0;
        attack = a;
        if (!(pending > 0)) return false;
        bool shake = Start(pending, fps, out shakeAt);
        pending = 0;
        return shake;
    }

    /// <summary>
    /// Unk_SkillPauseEvent::StartPause @0x1417e4900 (:237-267) at <paramref name="time"/>: not armed, the time waits for the arm
    /// (m_fPending). Armed, a pause duration not nearly 0 (IsNearlyEqual) or <paramref name="fps"/> of 30 or more starts it and
    /// sets the owner's pause key. True when the attack's shake duration is positive: the host adds the camera shake
    /// (<see cref="Shake"/>) when the field camera is set and the camera effects are on (FUN_140a18070, FUN_140aed0f0).
    /// STILL-OPEN: the gamepad rumble (feature 0xc3, StartRumbleFor of the shake duration times GamePadRumbleMultiple).
    /// </summary>
    public bool Start(double time, float fps, out double shakeAt)
    {
        shakeAt = 0;
        if (attack == null)
        {
            pending = time;
            return false;
        }
        var p = attack.Pause;
        if (!(System.MathF.Abs(p.Duration) < 1e-6f) || fps >= 30f)
        {
            start = time;
            Paused = true;
        }
        shakeAt = time;
        return p.ShakeDuration > 0f;
    }

    /// <summary>The CVibrateCameraEffect StartPause adds for <paramref name="pause"/> at <paramref name="time"/> (:251-256):
    /// from the time for the shake duration at the shake rate (<see cref="SkillPause.ShakeRate"/>) and the amp, min scale 0,
    /// the fade at its end, not vertical (the last argument 0).</summary>
    public static Ms2.Formats.World.CameraVibrate Shake(SkillPause pause, double time) =>
        new(time, time + pause.ShakeDuration, pause.ShakeRate, pause.Amp, 0f, time + pause.ShakeDuration, false);

    /// <summary>
    /// Unk_SkillPauseEvent::UpdatePause @0x1417e4cd0 (:281-298), each StateSkill::vfunc_3 frame (:624) at <paramref name="now"/>:
    /// a started pause ends once more than its duration less the frame's lag (1 / <paramref name="fps"/> over 0.016, at least
    /// 0.001) has passed since its start, which disarms it and clears the owner's pause key. True when it ended.
    /// </summary>
    public bool Update(double now, float fps)
    {
        if (attack == null || !(start > 0)) return false;
        float lag = 1f / fps;
        lag = lag > 0.016f ? lag - 0.016f : 0f;
        float d = attack.Pause.Duration - lag;
        if (d < 0.001f) d = 0.001f;
        if (!(now - start > d)) return false;
        start = 0;
        attack = null;
        Paused = false;
        return true;
    }

    /// <summary>Unk_SkillPauseEvent::StopPause @0x1417e4c50 (:271-277): the owner's pause key cleared, disarmed, no start and no
    /// waiting key. StateSkill runs it at its exit (vfunc_5 :512), at its sequence's activation (AnimActivated :749) and at a
    /// motion's start (:2225).</summary>
    public void Stop()
    {
        Paused = false;
        attack = null;
        start = 0;
        pending = 0;
    }
}
