using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;

namespace Ms2Godot.Net;

// The skill magic guides (GuideObject type 2, CSkillMagicControlGuide): made, synced, released and removed by the server; the
// local player's guide is steered by the move input and sent back as GuideObjectSync (StatePcGuideObjectController).
public sealed partial class LiveSession
{
    /// <summary>The field's skill magic guides (<see cref="RemoteLayer.MagicGuides"/>), null before the first field.</summary>
    public SkillMagicGuides MagicGuides => remote?.MagicGuides;

    /// <summary>The own guide's remove (mode 1): RemoveCasterModels(tag, 1, 1) on the own magics of that tag.</summary>
    public event Action<long> MagicCasterRemoved;

    /// <summary>StatePcGuideObjectController's traffic limit (state.cpp:510-526): one GuideObjectSync each 100 ms at most.</summary>
    const int GuideSyncIntervalMs = 100;

    readonly GuideObjectSyncOut guideSyncOut = new() { Kind = (short)GuideObjectMessage.TypeSkillMagic };
    readonly StateSync guideSyncRecord = new() { State = GuideControlState };
    ulong guideSyncAtMs;
    System.Numerics.Vector3 guideSentPosition, guideSentInput;
    int guideSentId;

    /// <summary>StateSkillMagicControl's state id (0x41), the state the guide's record carries.</summary>
    const byte GuideControlState = 0x41;

    /// <summary>
    /// CSceneStateGame::OnGuideObject (scenestategame.cpp:12256-12366) for type 2. Create (mode 0): the owner pc found by its
    /// character id, else dropped (:12268); CSkillMagicControlGuide::vfunc_127 releases the owner's current guide, puts the new one
    /// in its slot, and for the local player turns the camera to it (MyPC::FocusConstructionGuideCamera), for another player
    /// makes a magic model per tag at the guide (<see cref="RemoteLayer.OnMagicGuideCreate"/>). Remove (mode 1, vfunc_128):
    /// ReleaseGuide when it is the owner's current guide, then RemoveCasterModels(tag, 1, 1). Sync (mode 2): another player's
    /// guide takes the last record's point and facing. Release (mode 3): ReleaseGuide, the camera back on the local player.
    /// Returns whether the packet was a skill magic guide's (handled here).
    /// </summary>
    bool OnMagicGuideObject(GuideObjectMessage m)
    {
        var guides = MagicGuides;
        switch (m)
        {
            case GuideObjectMessage.Create c when c.Type == GuideObjectMessage.TypeSkillMagic:
            {
                if (guides == null || c.Magic == null) return true;
                bool local = c.OwnerUid == CharacterId;
                if (local ? player == null || !IsInstanceValid(player) : remote?.HasCharacter(c.OwnerUid) != true) return true;
                var skill = CaptionTables().Skills.GetSkillData((uint)c.Magic.SkillId);
                var at = new System.Numerics.Vector3(c.Position.X, c.Position.Y, c.Position.Z);
                var dir = new System.Numerics.Vector3(c.Direction.X, c.Direction.Y, c.Direction.Z);
                var g = guides.Create(c.GuideId, c.OwnerUid, local, at, dir, c.Magic, skill, out var released);
                if (local)
                {
                    guideSentId = 0;
                    FocusMagicGuideCamera(g);
                }
                else remote.OnMagicGuideCreate(c.OwnerUid, skill, c.Magic, at, dir, CaptionTables().MagicPaths);
                if (LiveCheck) GD.Print($"live: magic guide create {c.GuideId} tag {c.Magic.TagId} skill {c.Magic.SkillId} {(local ? "own" : "other")} at ({at.X:F0},{at.Y:F0},{at.Z:F0}) speed {g.Speed} range {g.MaxDistance}{(released != null ? $", released {released.GuideId}" : "")}");
                return true;
            }
            case GuideObjectMessage.Remove rm:
            {
                var g = guides?.Get(rm.GuideId, rm.OwnerUid);
                if (g == null) return false;   // not a skill guide: the construction guide's remove
                bool current = guides.Current(rm.OwnerUid) == g;
                guides.Remove(rm.GuideId, rm.OwnerUid);
                if (g.Local && current) UnfocusMagicGuideCamera();
                int ended = g.Local ? 0 : remote.RemoveMagicCaster(g.TagId);
                if (g.Local) MagicCasterRemoved?.Invoke(g.TagId);
                if (LiveCheck) GD.Print($"live: magic guide remove {rm.GuideId} tag {g.TagId} {(g.Local ? "own" : $"other, {ended} magic(s) ended")}");
                return true;
            }
            case GuideObjectMessage.Sync sy:
            {
                var g = guides?.Get(sy.GuideId);
                if (g == null) return false;
                if (!g.Local && sy.Records.Count > 0)
                {
                    var r = sy.Records[sy.Records.Count - 1];
                    g.Position = new System.Numerics.Vector3(r.Position.X, r.Position.Y, r.Position.Z);
                    float yaw = Mathf.DegToRad(r.Rotation / 10f);
                    g.Forward = new System.Numerics.Vector3(MathF.Sin(yaw), -MathF.Cos(yaw), 0f);
                }
                return true;
            }
            case GuideObjectMessage.Release rl:
            {
                var g = guides?.Release(rl.GuideId, rl.OwnerUid);
                if (g == null) return guides?.Get(rl.GuideId, rl.OwnerUid) != null;
                if (g.Local) UnfocusMagicGuideCamera();
                if (LiveCheck) GD.Print($"live: magic guide release {rl.GuideId} tag {g.TagId} {(g.Local ? "own" : "other")}");
                return true;
            }
        }
        return false;
    }

    /// <summary>StateSkill::vfunc_5 (stateskill.cpp:556-561): the end of the own cast <paramref name="castId"/> releases the own
    /// guide whose tag is that cast id, and the camera goes back to the local player.</summary>
    public void ReleaseOwnMagicGuide(long castId)
    {
        var g = MagicGuides?.ReleaseCast(castId);
        if (g == null) return;
        UnfocusMagicGuideCamera();
        if (LiveCheck) GD.Print($"live: magic guide {g.GuideId} released by the end of cast {castId}");
    }

    /// <summary>MyPC::FocusConstructionGuideCamera: CameraMgr::SetTarget(the guide, 0), the eye eased over to it. The target reads
    /// the guide each frame (game axes to Godot's), so a removed guide leaves the camera where it is.</summary>
    void FocusMagicGuideCamera(SkillMagicGuide g)
    {
        triggerFieldOf(this)?.SetCameraTarget(new Field.OtherCameraTarget(
            () => MagicGuides?.Get(g.GuideId, g.OwnerUid) == g ? new Vector3(g.Position.X, g.Position.Z, -g.Position.Y) : null,
            () => MagicGuides?.Get(g.GuideId, g.OwnerUid) == g ? Mathf.RadToDeg(MathF.Atan2(g.Forward.X, -g.Forward.Y)) : null,
            _ => { }, _ => { }), false);
    }

    /// <summary>ReleaseGuide of the local player's guide: CameraMgr::SetTarget(the local player, 1).</summary>
    void UnfocusMagicGuideCamera() => triggerFieldOf(this)?.SetCameraTarget(null, true);

    /// <summary>
    /// One frame of the local player's guide: StateSkillMagicControl::vfunc_3 (stateskillmagiccontrol.cpp:83-100) steps it by the
    /// move input (<see cref="SkillMagicGuide.Step"/>), and StatePcGuideObjectController::vfunc_0 (state.cpp:510-526) sends its
    /// record (state 0x41, its point, facing, move input and camera) at most each 100 ms while it changes. No allocation but
    /// the send's.
    /// </summary>
    void TickMagicGuide(double delta)
    {
        var g = MagicGuides?.OwnCurrent();
        if (g == null || player == null || !IsInstanceValid(player)) return;
        var input = player.SkillSteer;
        var moveInput = new System.Numerics.Vector3(-input.X, input.Y, 0f);   // MoveInputDir: the record's move input
        g.Step(player.SteerDirection(input), moveInput, (float)delta);
        ulong now = Time.GetTicksMsec();
        if (now - guideSyncAtMs < GuideSyncIntervalMs) return;
        if (guideSentId == g.GuideId && g.Position == guideSentPosition && moveInput == guideSentInput) return;
        guideSyncAtMs = now;
        guideSentId = g.GuideId;
        guideSentPosition = g.Position;
        guideSentInput = moveInput;
        SendMagicGuideSync(g, moveInput);
    }

    void SendMagicGuideSync(SkillMagicGuide g, System.Numerics.Vector3 moveInput)
    {
        var r = guideSyncRecord;
        r.Position = new Vector3S((short)g.Position.X, (short)g.Position.Y, (short)g.Position.Z);
        short yaw = (short)(Mathf.RadToDeg(MathF.Atan2(g.Forward.X, -g.Forward.Y)) * 10f);
        r.Rotation = r.Rotation2 = yaw;
        r.Animation = Ms2.Net.Replay.SyncRecord.PackMove(moveInput.X, moveInput.Y, out float f1, out float f2);
        r.Float1 = f1; r.Float2 = f2;
        var cam = player.CameraEuler;
        r.Speed = new Vector3S((short)cam.X, (short)cam.Y, (short)cam.Z);
        r.Unknown1 = (byte)(player.CameraModeType?.Invoke() ?? 2);
        r.Unknown3 = 0;
        var records = guideSyncOut.Records;
        records.Clear();
        records.Add((r, game.Session.ElapsedMs));
        Send(guideSyncOut);
        if (LogPackets) GD.Print($"live: GuideObjectSync sent, guide {g.GuideId} pos ({r.Position.X},{r.Position.Y},{r.Position.Z}) move 0x{r.Animation:x2}");
    }
}
