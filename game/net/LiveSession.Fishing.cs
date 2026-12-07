using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>
/// CFishingManager's session side (fishingmanager.cpp): the Fishing packet's modes (FUN_140cd9840 @0x140cd9840, :546) go to
/// <see cref="Fishing"/> and to the HUD (<see cref="FishingMessageReceived"/>); the per-frame Update (@0x140cdb920, :928) is
/// <see cref="TickFishing"/>; the casts and stops are the sends of FUN_140cdae30 / SendFishingMode1 / SendFishingMode10 and the float
/// game's result (OnCastingFinished @0x140cdab60). The own fishing guide (type 1) gives the float's position the cell key is made of.
/// <para>STILL-OPEN: the fishing states' animations of StateFishingData (the state is kept per player, no visual),
/// the float line and cube marks, the auto fishing bait use (every 1000 ms) and m_record.AddAttempt.</para>
/// </summary>
public partial class LiveSession
{
    /// <summary>The own fishing state (CFishingManager's flags, cubes and bite).</summary>
    public readonly Ms2.Ui.FishingState Fishing = new();
    /// <summary>Every Fishing packet mode the client reads, after <see cref="Fishing"/> and the book took it (the HUD's notices, rewards, result).</summary>
    public event Action<FishingMessage> FishingMessageReceived;
    /// <summary>A great bite ended with a cube at the float's cell: the HUD opens the float game over it (Update :960-1003).</summary>
    public event Action<FishingMessage.Cube> FishingFloatRequested;
    /// <summary>The float dialog's getResult while it is open; null while it is closed (OnCastingFinished sends only when open).</summary>
    public Func<bool?> FishingFloatResult;
    /// <summary>StateFishingData (OnStateFishingData @0x14173b080): the object id, the state and the sub state of a known player.</summary>
    public event Action<StateFishingDataPacket> StateFishingDataReceived;
    /// <summary>The state each known player was last put in by StateFishingData (object id to state, sub state).</summary>
    public readonly Dictionary<int, (int State, int SubState)> FishingPlayerStates = new();

    /// <summary>The cast bar's listener of the float game: OnCastingFinished sends mode 8 with the game's result, OnCastingCancelled nothing.</summary>
    public ICastingEventListener FishingCaster => fishingCaster ??= new FishingCastListener(this);
    FishingCastListener fishingCaster;

    sealed class FishingCastListener : ICastingEventListener
    {
        readonly LiveSession s;
        public FishingCastListener(LiveSession s) => this.s = s;
        public void OnCastingFinished() => s.FishingCastFinished();
        public void OnCastingCancelled() { }
    }

    long fishingGuideId;
    long fishingStartAt;   // the Environment.TickCount64 a cast was sent at; 0 while no start timer runs
    long fishingStopSentFor;
    long fishingWaitStart;     // the clock the float was put down or changed cell at (the fish line's wait timer); 0 without a float
    long fishingResultStart;   // the clock of the last result (m_resultTimer); 0 when none
    int fishingWaitCell;

    /// <summary>The fishing map's poll (FishingAction::vfunc_1 @0x14095cf80 → FUN_140cdb250): the cast key applies.</summary>
    public bool PollFishingCast() => Fishing.CanCast(System.Environment.TickCount64, fishingWaitStart, fishingResultStart);

    /// <summary>FishingAction::vfunc_2 (@0x14095cfb0 → SendFishingMode9 @0x140cdb1e0): mode 9 with the float's cell key.</summary>
    public void UseFishingCast()
    {
        if (!PollFishingCast()) return;
        Send(FishingRequest.Start(Fishing.FloatCell));
    }

    /// <summary>The float's cell changed: the wait timer starts again (Unk_FishLine :292, :361).</summary>
    void FishingFloatMoved()
    {
        int cell = Fishing.FloatCell;
        if (Fishing.FloatPosition == null) { fishingWaitStart = 0; fishingWaitCell = 0; return; }
        if (fishingWaitStart != 0 && cell == fishingWaitCell) return;
        fishingWaitCell = cell;
        fishingWaitStart = System.Environment.TickCount64;
    }

    /// <summary>The start timer's length after a cast (FUN_140cdae30 :883-889).</summary>
    public const int FishingStartTimerMs = 1000;

    /// <summary>OnCastingFinished (@0x140cdab60): with the float dialog open mode 8 carries its result; the reel sound stops either way.</summary>
    void FishingCastFinished()
    {
        if (FishingFloatResult?.Invoke() is { } result) Send(FishingRequest.Catch(result));
        FishingReelSound?.Invoke(false);
    }

    /// <summary>The reel sound's stop (FUN_1411a6060 on m_nReelSound: OnCastingFinished, SendFishingMode10, Update's bite step, FUN_140cdd030);
    /// the bite's start (FUN_140cdd1f0) is the HUD's. Only false is raised.</summary>
    public event Action<bool> FishingReelSound;

    /// <summary>The field is left (WorldService::FUN_141bbc580, worldservice_1.cpp:10132 → FUN_140cdac20 @0x140cdac20, :747): fishing ends
    /// as FUN_140cdd030 ends it, without a send. The own guide goes with the field.</summary>
    void FishingFieldLeft()
    {
        fishingGuideId = 0;
        Fishing.FloatPosition = null;
        fishingWaitStart = 0; fishingWaitCell = 0;
        fishingStopSentFor = 0;
        if (!Fishing.Fishing) return;
        Fishing.End();
        CastingBar?.Cancel();
        FishingReelSound?.Invoke(false);
    }

    /// <summary>The Fishing packet (0xC4): feature 0xb is tested before the mode is read; the book keeps modes 7 and 8, the state and the HUD the rest.</summary>
    void OnFishing(Maple2.PacketLib.Tools.ByteReader reader)
    {
        bool feature = FishingFeature();
        var m = FishingBook.Receive(reader, feature, out var changed);
        if (m == null) return;
        // FUN_140cdce70 (:1300): a rod the bag does not hold (FindItemByUid) starts nothing
        if (m is FishingMessage.Prepare prep && Items.Get(prep.RodUid) == null) return;
        bool wasFishing = Fishing.Fishing;
        Fishing.Apply(m);
        if (changed) FishingReceived?.Invoke(m);
        switch (m)
        {
            case FishingMessage.Prepare:
                break;
            case FishingMessage.Result:
                fishingResultStart = System.Environment.TickCount64;   // OnFishingResult :1384, m_resultTimer.Start(2000)
                break;
            case FishingMessage.Stop:
                fishingStopSentFor = 0;
                CastingBar?.Cancel();
                FishingReelSound?.Invoke(false);   // FUN_140cdd030 :1333
                break;
            case FishingMessage.Error e:
                if (Ms2.Ui.FishingState.ErrorStringId(e.Code) is var id and not 0) SystemNoticeSink?.Invoke(Ms2.Ui.Hud.MessageBoxData.Common(id));
                break;
            case FishingMessage.AutoFishing { On: true }:
                Send(FishingRequest.Start(Fishing.FloatCell));   // mode 10: the float is already in the water, tell the server its cell
                break;
        }
        FishingMessageReceived?.Invoke(m);
        if (LiveCheck) GD.Print($"live: fishing {m.GetType().Name} fishing={Fishing.Fishing}{(wasFishing != Fishing.Fishing ? " (changed)" : "")}");
    }

    /// <summary>OnStateFishingData: only a known player takes the state (FindPCById); the visual states are not ported.</summary>
    void OnStateFishingData(StateFishingDataPacket m)
    {
        bool known = m.ObjectId == (int)CharacterId || remote?.HasCharacter(m.ObjectId) == true;
        if (!known) return;
        FishingPlayerStates[m.ObjectId] = (m.State, m.SubState);
        StateFishingDataReceived?.Invoke(m);
        if (LiveCheck) GD.Print($"live: state fishing data {m.ObjectId} state {m.State} sub {m.SubState}");
    }

    /// <summary>The float game's end by the player (SendFishingMode10 @0x140cdb2d0): mode 10, the cast bar off, the reel sound stops.</summary>
    public void FishingFailMinigame()
    {
        Send(FishingRequest.FailMinigame());
        CastingBar?.Cancel();
        FishingReelSound?.Invoke(false);
    }

    /// <summary>SendFishingMode1 (@0x140cdb0a0): only while fishing.</summary>
    public void FishingStop()
    {
        if (!Fishing.Fishing) return;
        Send(FishingRequest.Stop());
    }

    /// <summary>The FishingRod item function (unit_140d1ae30_itemfunctiondispatch.cpp:1326): not fishing casts with the rod, fishing stops.</summary>
    public void ToggleFishing(Ms2.Ui.Items.Item rod)
    {
        if (!Fishing.Fishing) FishingCast(rod);
        else FishingStop();
    }

    /// <summary>FUN_140cdae30 (@0x140cdae30, fishingmanager.cpp:792-831): local player, not fishing, start timer expired,
    /// then the prechecks in client order (no-fishing field 0xbe6, rod 0xbdf, state + ground ray 0xbdd, fluid spot 0xbde,
    /// dismount 0xbe4). Sends mode 0 with the rod's uid and starts the 1000 ms start timer.</summary>
    public void FishingCast(Ms2.Ui.Items.Item rod)
    {
        if (game == null || Fishing.Fishing) return;
        if (player == null || !IsInstanceValid(player)) return;
        long now = System.Environment.TickCount64;
        if (fishingStartAt != 0 && now - fishingStartAt < FishingStartTimerMs) return;
        bool noFishingField = CurrentFieldData()?.MapType == Ms2.Ui.FishingState.NoFishingMapType;
        bool riding = player.Mount != null;
        int curState = riding ? 0x21 : player.ClientStateId;
        int curSub = player.MoveSubStateId;
        int rideeState = riding ? player.MoveStateId : 0;
        bool stateAllows = Ms2.Ui.FishingState.CanFishInState(curState, curSub, rideeState);
        bool groundAllows = stateAllows && StandingGroundAllowsFishing();
        var g = player.GlobalPosition;
        var ms2Pos = new System.Numerics.Vector3(g.X, -g.Z, g.Y);
        var cells = player.Cubes.Cells;
        bool hasSpot = stateAllows && groundAllows && Ms2.Ui.FishingState.HasFishingSpot(
            ms2Pos, player.FacingRotZ, cell => cells.TryCubeAtCell(cell, out var t) ? t.Kind : null);
        int notice = Ms2.Ui.FishingState.CastPrecheckNotice(
            noFishingField, rod != null, stateAllows, groundAllows, hasSpot, riding, TryDismountForFishing);
        if (notice != 0)
        {
            SystemNoticeSink?.Invoke(Ms2.Ui.Hud.MessageBoxData.Common(notice));
            return;
        }
        Send(FishingRequest.Cast(rod.Uid));
        fishingStartAt = now;
    }

    readonly RayQuery fishingGroundRay = RayQuery.CastRay();

    /// <summary>CFishingManager::FUN_140cdc520 (@0x140cdc520, fishingmanager.cpp:1157-1183): downward ray from 10 cm above the
    /// player's feet must hit non-Fluid (not WaterGroup / not CubeType 0x40) ground.</summary>
    bool StandingGroundAllowsFishing()
    {
        if (player == null || !IsInstanceValid(player) || !player.IsInsideTree()) return false;
        if (player.OnWater) return false;
        var world = player.GetWorld3D();
        if (world == null) return false;
        var from = player.GlobalPosition + new Vector3(0f, 10f, 0f);
        var q = fishingGroundRay.Query;
        q.From = from;
        q.To = from + new Vector3(0f, -200f, 0f);
        if (!RayQuery.Cast(world.DirectSpaceState, q, out var hit, out _)) return false;
        // the field's colliders are FieldBody objects, not nodes: the hit shape's PropCollisionGroup comes from its tag
        var collider = GodotObject.InstanceFromId(hit.ColliderId);
        if (ColliderTags.EntityGroup(collider, ColliderTags.Of(collider, hit.Shape)) == Movement.MoveConfig.WaterGroup)
            return false;
        var hitPos = hit.Position;
        var hitNormal = hit.Normal;
        if (player.Cubes.CubeAt(hitPos - hitNormal) is { } cell && player.Cubes.Cells.TryCubeAtCell(cell, out var traits)
            && traits.Kind == Ms2.Ui.FishingState.FluidCubeKind)
            return false;
        return true;
    }

    /// <summary>CFishingManager::FUN_140cdae30 (:821): pPC->SendRequestRideMode1(0) when mounted before casting.</summary>
    bool TryDismountForFishing()
    {
        if (player?.Mount == null) return true;
        var ride = player.Mount.Data;
        var outcome = Ms2.Ui.RideOff.Request(true, ride != null, ride?.Type ?? 0, ride?.EnableRideOffUI ?? false,
            0, false, new RideOffSkillRequest(new RideOffAction(0, 0)), Send);
        if (outcome == Ms2.Ui.RideOff.Outcome.CantRide)
        {
            SystemNoticeSink?.Invoke(Ms2.Ui.Hud.MessageBoxData.Common(Ms2.Ui.RideOff.CantRideNoticeId));
            return false;
        }
        return outcome is Ms2.Ui.RideOff.Outcome.Sent or Ms2.Ui.RideOff.Outcome.NotRiding;
    }

    /// <summary>Update (:928) once per frame.</summary>
    void TickFishing()
    {
        if (Fishing.BiteEnd == 0 && Fishing.RodUid == 0) return;
        bool rodThere = Fishing.RodUid == 0 || Items.Get(Fishing.RodUid) != null;
        switch (Fishing.Tick(ServerTick, rodThere, out var cube))
        {
            case Ms2.Ui.FishingState.Step.OpenFloat:
                FishingReelSound?.Invoke(false);
                FishingFloatRequested?.Invoke(cube);
                break;
            case Ms2.Ui.FishingState.Step.BiteMissed:
                CastingBar?.Cancel();
                Send(FishingRequest.Catch(true));
                FishingReelSound?.Invoke(false);
                break;
            case Ms2.Ui.FishingState.Step.StopFishing:
                if (Fishing.Fishing && fishingStopSentFor != Fishing.RodUid)
                {
                    fishingStopSentFor = Fishing.RodUid;
                    Send(FishingRequest.Stop());
                }
                break;
        }
    }

    /// <summary>OnGuideObject type 1 (the fishing guide): the own guide's position is the float's. Returns true for a create of this type
    /// (nothing else takes it); a remove or sync is left to the other handlers after the float is updated.</summary>
    bool OnFishingGuide(GuideObjectMessage m)
    {
        switch (m)
        {
            case GuideObjectMessage.Create c when c.Type == GuideObjectMessage.TypeFishing:
                if (c.OwnerUid != CharacterId) return true;
                fishingGuideId = c.GuideId;
                Fishing.FloatPosition = new System.Numerics.Vector3(c.Position.X, c.Position.Y, c.Position.Z);
                FishingFloatMoved();
                return true;
            case GuideObjectMessage.Remove rm when rm.GuideId == fishingGuideId && fishingGuideId != 0:
                fishingGuideId = 0;
                Fishing.FloatPosition = null;
                FishingFloatMoved();
                return false;
            case GuideObjectMessage.Sync sy when sy.GuideId == fishingGuideId && fishingGuideId != 0 && sy.Records.Count > 0:
            {
                var pos = sy.Records[^1].Position;
                Fishing.FloatPosition = new System.Numerics.Vector3(pos.X, pos.Y, pos.Z);
                FishingFloatMoved();
                return false;
            }
        }
        return false;
    }
}
