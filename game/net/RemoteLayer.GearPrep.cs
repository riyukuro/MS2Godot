using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;

namespace Ms2Godot.Net;

/// <summary>
/// Another player's gear read ahead of its dress (<see cref="EquipApplier.Prepare"/>): the prep starts as the FieldAddUser
/// is read (<see cref="FieldTracker.UserAdded"/>), and <see cref="Drain"/> holds that add, with the events that name that
/// player only (its moves, stats, states, buffs and casts), until the workers are done; every other event drains as it
/// comes, so the field goes on and the frame goes on drawing. The held player's events run after its dress in their order;
/// its remove ends the hold (no dress), and a record that hits it, a packet that catches up to it (<see cref="CatchUp"/>) or
/// a packet that changes it (<see cref="TakeUser"/>) dresses it at once (the rest is read on the main thread as before). A
/// prep that takes longer than <see cref="GearHoldMs"/> is taken too. Lookups never dress it: they read the shown players,
/// and the ones that ask whether a player is here or where it stands (a pet's owner, a hold, couple or ride partner) read
/// the held add too (<see cref="HasUserOrHeld"/>, <see cref="PositionOf"/>).
/// </summary>
public sealed partial class RemoteLayer
{
    /// <summary>The longest an add waits for its gear prep. Past it the dress waits for the workers on the main thread: the
    /// frame stops and the player comes no sooner than by waiting on. So it only covers a worker that never ends (one that
    /// fails ends its prep by itself); a prep usually ends in a few frames, on a loaded machine or a slow disk past a second.</summary>
    public const double GearHoldMs = 10_000;
    /// <summary>Off: every add dresses with the main thread's reads (the shape before, for checks).</summary>
    public static bool GearPrepOff;
    /// <summary>Adds taken at <see cref="GearHoldMs"/> with their workers still on them (for logs and checks).</summary>
    public static int GearHoldTimeouts;
    /// <summary>Held adds dressed before their prep was done: a record hit them or a packet caught up to them or changed them
    /// (for logs and checks; each one waited for its workers on the main thread).</summary>
    public static int GearForcedTakes;
    /// <summary>Checks only: no prep counts as done until cleared, so an add, or a gear change (the own one too), stays held across frames.</summary>
    public static bool GearPrepPaused;

    /// <summary>An add waiting for its gear prep and the events that named its player meanwhile, in their order.</summary>
    sealed class HeldUser
    {
        public readonly UserAddedEvent Add;
        public readonly Queue<ReplayEvent> Pending = new();
        /// <summary>Counts up with each hold: the players ready in one frame are dressed as they came.</summary>
        public readonly long Order;
        /// <summary>Its body, once its first piece is made.</summary>
        public BodyWork Body;
        /// <summary>When its files were here, its place in the order (<see cref="SortReady"/>), and that its last piece waited a frame.</summary>
        public long ReadySince;
        public ulong ReadyFrame;
        /// <summary>It wears nothing (null: not looked at).</summary>
        public bool? Bare;
        public int Rank;
        public float Away;
        public bool Waited;
        public HeldUser(UserAddedEvent add, long order) { Add = add; Order = order; }
    }

    /// <summary>The time of one frame that goes to the bodies of players who came into view, with all else that comes into play
    /// (<see cref="ArrivalTime"/>): past it the next piece waits for the next frame, so neither a crowd nor one richly dressed player
    /// stops a frame. At least one piece is made a frame. A replayed gate run dresses them all at once (its frames must not
    /// depend on the machine).</summary>
    public static double DressMs = Ui.HudScene.GateTickMs == null ? ArrivalTime.FrameMs : double.PositiveInfinity;
    /// <summary>The most players one frame showed, and the pieces a frame left to the next (for logs and checks).</summary>
    public static int DressedAtOnce, DressesPutOff;
    int dressed;           // the players this frame showed
    bool inFrame;          // the frame's own drain: a packet that catches up to a player is not put off
    long holds;

    /// <summary>The frame has spent its dressing time (behind a loading cover nobody sees a long frame: no limit).</summary>
    bool DressLater()
    {
        if (!Spreads || steps == 0 || ArrivalTime.Ms < frameShare) return false;
        DressesPutOff++;
        return true;
    }

    readonly Dictionary<int, HeldUser> heldUsers = new();
    readonly List<HeldUser> readyHeld = new();

    /// <summary>Players whose add waits for its gear prep.</summary>
    public int HeldUsers => heldUsers.Count;

    /// <summary>The add of a player held for its gear prep; null when none of the id is held.</summary>
    FieldAddUser HeldAdd(int objectId) => heldUsers.Count > 0 && heldUsers.TryGetValue(objectId, out var h) ? h.Add.User : null;

    /// <summary>WorldService::FindPCById for a question that changes nothing (is the player here): a shown player, or one
    /// whose add is held for its gear prep (it is in the field; its body comes when the prep is done).</summary>
    public bool HasUserOrHeld(int objectId) => users.ContainsKey(objectId) || HeldAdd(objectId) != null;

    /// <summary>The held player's PCBase IsDead as its dress will find it: no current health in the add (scenestategame.cpp:11185),
    /// then what its waiting packets change (the stat, death and revival handlers). False when none of the id is held.</summary>
    bool HeldDead(int objectId)
    {
        if (heldUsers.Count == 0 || !heldUsers.TryGetValue(objectId, out var h)) return false;
        long hp = h.Add.User.Stats[2].Health;
        bool dead = hp == 0, down = false;   // down: in the death state 12, where a death sets no dead flag (RemotePcStates.Die)
        foreach (var ev in h.Pending)
            switch (ev)
            {
                case UserStateEvent us when us.State is 12 or 0x18 || !dead && hp != 0: down = us.State == 12; break;
                case UserStatEvent st when st.Stat.TryGet(PcStat.Health, out long _, out long cur): hp = cur; break;
                case UserDeadEvent: dead |= hp == 0 && !down; break;
                case UserRevivalEvent: dead = false; break;
            }
        return dead;
    }

    /// <summary>The held add of that character id, or null (read only, the by-character twin of <see cref="HeldAdd"/>).</summary>
    FieldAddUser HeldOfCharacter(long characterId)
    {
        if (heldUsers.Count == 0 || characterId == 0) return null;
        foreach (var h in heldUsers.Values)
            if (h.Add.User.User.CharacterId == characterId) return h.Add.User;
        return null;
    }

    /// <summary>The shown player a packet changes (FindPCById, then the change): a player of the id held for its gear prep is
    /// dressed first, so the change lands on its body as with no hold. Only packet handlers call it: a per-frame lookup never
    /// dresses (it may run while the shown players are walked).</summary>
    bool TakeUser(int objectId, out Remote r)
    {
        TakeHeldId(objectId);
        return users.TryGetValue(objectId, out r);
    }

    /// <summary><see cref="TakeUser"/> for a packet that names the player by its character id.</summary>
    void TakeHeldByCharacter(long characterId)
    {
        if (HeldOfCharacter(characterId) is { } add) TakeHeldId(add.ObjectId);
    }

    /// <summary><see cref="TakeUser"/> for a packet that names the player by its name.</summary>
    void TakeHeldByName(string name)
    {
        if (heldUsers.Count == 0 || string.IsNullOrEmpty(name)) return;
        foreach (var h in heldUsers.Values)
            if (h.Add.User.User.Name == name) { TakeHeld(h); return; }
    }

    /// <summary>A player of that name has come into the field and is not shown yet: its add is queued or held.</summary>
    public bool AwaitsDress(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var h in heldUsers.Values) if (h.Add.User.User.Name == name) return true;
        foreach (var ev in Tracker.Events) if (ev is UserAddedEvent u && u.User.User?.Name == name) return true;
        return false;
    }

    readonly Dictionary<UserAddedEvent, EquipApplier.GearPrep> gearPreps = new(ReferenceEqualityComparer.Instance);
    int mainThread;

    void HookGearPrep()
    {
        mainThread = System.Environment.CurrentManagedThreadId;
        Tracker.UserAdded = e => { if (System.Environment.CurrentManagedThreadId == mainThread && !PrepLater(e)) StartGearPrep(e); };
    }

    /// <summary>PC::CanUseItem of the added PC (pc.cpp:4683): the add record's PC bang grade (scenestategame.cpp:11151),
    /// premium time and wedding state (m_n1190 / m_n1220) and character id; the bind and the PCBang / VIP tags of
    /// FUN_1411e46b0 read it.</summary>
    Ms2.Ui.Hud.PcItemUse.WornRule RuleOf(FieldAddUser u, out Ms2.Ui.Hud.PcItemUse.Pc itemUse)
    {
        var pc = itemUse = new Ms2.Ui.Hud.PcItemUse.Pc { PcBangGrade = u.User.PcBangGrade, PremiumTime = u.PremiumTime, WeddingState = u.WeddingState,
            CharacterId = u.User.CharacterId, ServerTime = () => ServerNow() };
        return Ms2.Ui.Hud.PcItemUse.WornRule.Of(LiveSession.ItemDataOf, () => pc);
    }

    readonly Dictionary<(int Face, byte Gender), Task> faceTables = new();

    /// <summary>The worker's read of what <see cref="Spawn"/> asks the tables beside the models: the worn face's emotions and the
    /// body's effect points. One per face and gender.</summary>
    Task TablesOf(List<EquipItem> worn, byte gender)
    {
        int face = worn.FindLast(i => i.Slot == EquipSlot.FA)?.Id ?? 0;
        if (!faceTables.TryGetValue((face, gender), out var t))
            faceTables[(face, gender)] = t = Task.Run(() => { EmotionGroup(face, gender); Ms2.Formats.World.EffectDummyTable.Load(packs); });
        return t;
    }

    /// <summary>The worker's read of the levels of the buffs the player comes with (<see cref="AddUserBuffs"/>).</summary>
    Task BuffsOf(FieldAddUser u)
    {
        var of = levelOf ??= Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Additional.GetLevel;
        return Task.Run(() => { foreach (var b in u.Buffs) of(unchecked((uint)b.SkillId), unchecked((ushort)b.Level)); });
    }

    /// <summary>The items the add's dress wears (<see cref="Spawn"/>'s look).</summary>
    IEnumerable<EquipItem> WornOf(FieldAddUser u) => WornEquips.Look(u.Equips, u.Outfit2, OutfitShown(u.SkinTabStart, u.SkinTabEnd));

    /// <summary>The time a frame gives to the preps' own steps on the main thread (each names a player's files, sequences and buffs for
    /// the workers), in ms: the rest of the frame's share is for the bodies.</summary>
    public static double PrepMs = ArrivalTime.FrameMs / 2;
    ulong prepFrame;
    double prepMs;
    /// <summary>Checks: the preps a frame left to the next.</summary>
    public static int PrepsPutOff;

    void PrepTook(long since)
    {
        ArrivalTime.Add(since);
        if (prepFrame != Engine.GetProcessFrames()) { prepFrame = Engine.GetProcessFrames(); prepMs = 0; }
        prepMs += System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
    }

    /// <summary>This frame's time for preps is spent: the player's turn comes in a later one (<see cref="GearReady"/>), in the order they
    /// came. One who wears nothing has little to name.</summary>
    bool PrepLater(UserAddedEvent e)
    {
        if (!Seen || GearPrepOff || prepFrame != Engine.GetProcessFrames() || prepMs < PrepMs || !WearsAny(e.User)) return false;
        PrepsPutOff++;
        return true;
    }

    /// <summary>The player wears an item that is shown; one who does not is a small body.</summary>
    bool WearsAny(FieldAddUser u)
    {
        foreach (var i in WornOf(u)) if (i.Slot != EquipSlot.SK) return true;
        return false;
    }

    void StartGearPrep(UserAddedEvent e)
    {
        if (GearPrepOff || e.User.User.CharacterId == selfCharacter || gearPreps.ContainsKey(e) || !IsInsideTree()) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        SpawnCost.Enter(SpawnCost.Part.Prep);
        byte gender = e.User.User.Gender;
        var worn = WornOf(e.User).ToList();   // perf-ok: once per player who comes into view, and the prep keeps it
        // a player who wears nothing waits for no read: its body, when it is the first, is read by the spawn
        bool dressed = worn.Exists(i => i.Slot != EquipSlot.SK);
        var also = dressed ? TablesOf(worn, gender) : null;
        if (e.User.Buffs.Count > 0) also = also == null ? BuffsOf(e.User) : System.Threading.Tasks.Task.WhenAll(also, BuffsOf(e.User));
        gearPreps[e] = equip.Prepare(worn, gender, RuleOf(e.User, out _), e.User.InBattle, e.User.Ride?.RideId ?? 0,
            !dressed || bodies.ContainsKey(gender) ? default : (BodyDir(gender), BodyNif(gender), FirstActs), also, () => ReadPoses(e.User, worn));
        SpawnCost.Leave();
        PrepTook(t0);
    }

    /// <summary>What a player plays within moments of its add, beside <see cref="FirstActs"/>: a fall, and the bores its idle draws.</summary>
    internal static readonly Movement.ActionAnims.Act[] ArrivalActs = [.. FirstActs, Movement.ActionAnims.Act.JumpFall, Movement.ActionAnims.Act.Bore];
    /// <summary>What it plays once it draws its weapon.</summary>
    static readonly Movement.ActionAnims.Act[] StanceActs = [Movement.ActionAnims.Act.BattleIdle, Movement.ActionAnims.Act.Run];
    static readonly Movement.ActionAnims.Act[] BattleArrivalActs = [.. ArrivalActs, Movement.ActionAnims.Act.BattleIdle];
    readonly HashSet<(byte Gender, string Prefix, Movement.ActionAnims.Act[] Acts)> actsRead = new();
    /// <summary>Those asked for before a player had the body: read once it is there (<see cref="ReadWaitingActs"/>).</summary>
    readonly List<(byte Gender, string Prefix, Movement.ActionAnims.Act[] Acts)> actsWaiting = new();
    readonly Ms2.Ui.Items.SetNameWatch arrivalSet = new();

    /// <summary>Workers read the sequences the player stands, walks and jumps with (its weapon's in battle, else its set's) and those it
    /// rides with, for the skeleton's library and the engine's poses; null when they were asked for before, or no player has
    /// the body yet. A weapon that is not drawn has its stance read too, and nobody waits for that.</summary>
    Task ReadPoses(FieldAddUser u, List<EquipItem> worn)
    {
        byte gender = u.User.Gender;
        var rider = u.Ride != null ? ReadRider(gender, u.Ride.RideId) : null;
        string weapon = equip.WeaponPrefixOf(worn), set = "";
        if (LiveSession.SetItemTable() is { } table)
        {
            arrivalSet.Reset();
            arrivalSet.Fill(u.Equips, u.Outfit2, LiveSession.WornLayer, LiveSession.SetItemIdOf, ServerNow());
            arrivalSet.Commit(table);
            set = arrivalSet.Name ?? "";
        }
        bool drawn = u.InBattle && weapon != null;
        var acts = ReadActs(gender, drawn ? weapon : set, drawn ? BattleArrivalActs : ArrivalActs);
        if (!drawn && weapon != null) ReadActs(gender, weapon, StanceActs);
        return rider == null ? acts : acts == null ? rider : Task.WhenAll(rider, acts);
    }

    /// <summary>The acts' sequences with that name in front, read once per body and name.</summary>
    Task ReadActs(byte gender, string prefix, Movement.ActionAnims.Act[] acts)
    {
        if (!actsRead.Add((gender, prefix, acts))) return null;
        if (!bodies.TryGetValue(gender, out var body) || body.anims == null) { actsWaiting.Add((gender, prefix, acts)); return null; }
        var seqs = body.anims.PlayedBy(acts, prefix);
        var tracks = body.anims.PrefetchNow(seqs);
        var clips = poses?.Expect(gender, seqs, "");
        return clips == null ? tracks : tracks == null ? clips : Task.WhenAll(clips, tracks);
    }

    /// <summary>The body's first player is here: the sequences the adds before it asked for are read now.</summary>
    void ReadWaitingActs(byte gender)
    {
        for (int i = actsWaiting.Count - 1; i >= 0; i--)
        {
            if (actsWaiting[i].Gender != gender) continue;
            var w = actsWaiting[i];
            actsWaiting.RemoveAt(i);
            actsRead.Remove(w);
            ReadActs(w.Gender, w.Prefix, w.Acts);
        }
    }

    /// <summary>A replayed gate run shows a player this many frames after its add, and waits there for its workers: the frame they are
    /// done in differs from run to run, and with it which of the players' effects end in time to be used again. 0: as soon as they are done.</summary>
    static readonly ulong GateHoldFrames = Ui.HudScene.GateTickMs == null ? 0ul : 8;

    /// <summary>The add may run: its prep is done or past <see cref="GearHoldMs"/>.</summary>
    bool GearReady(UserAddedEvent e)
    {
        if (GearPrepOff || e.User.User.CharacterId == selfCharacter) return true;
        if (!gearPreps.TryGetValue(e, out var p))
        {
            if (inFrame && PrepLater(e)) return false;
            StartGearPrep(e);
            if (!gearPreps.TryGetValue(e, out p)) return true;
        }
        if (GearPrepPaused) return false;
        if (inFrame && p.Stage < 3 && PrepLater(e)) return p.Ms >= GearHoldMs;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        SpawnCost.Enter(SpawnCost.Part.Prep);
        bool due = Engine.GetProcessFrames() - p.Began >= GateHoldFrames;
        bool done = equip.Advance(p, GateHoldFrames > 0 && due) && due;
        SpawnCost.Leave();
        PrepTook(t0);
        if (done) return true;
        if (p.Ms < GearHoldMs) return false;
        if (!p.Late) { p.Late = true; GearHoldTimeouts++; }
        return true;
    }

    /// <summary>The add's prep, taken for its dress (null without one).</summary>
    EquipApplier.GearPrep TakeGear(UserAddedEvent e)
    {
        StartGearPrep(e);   // one asked for before its prep's turn came
        if (!gearPreps.Remove(e, out var p)) return null;
        SpawnCost.Enter(SpawnCost.Part.Prep);
        equip.Take(p);
        SpawnCost.Leave();
        return p;
    }

    /// <summary>
    /// Whether <see cref="Drain"/> leaves the event to a hold: an add whose prep is not done is held; an event that names a
    /// held player (<see cref="HeldPcOf"/>) waits with it. A remove ends the hold and still runs (a shown player of that id,
    /// from an earlier add, leaves); a second add replaces the held one. A damage record that names a held player dresses
    /// it first.
    /// </summary>
    bool HoldFor(ReplayEvent ev)
    {
        switch (ev)
        {
            case UserAddedEvent add:
                if (heldUsers.Remove(add.User.ObjectId, out var replaced)) DropHeld(replaced);
                DropRide(add.User.ObjectId);
                if (add.User.User.CharacterId == selfCharacter || GearReady(add) && !Spreads) return false;
                heldUsers[add.User.ObjectId] = new HeldUser(add, ++holds);
                readyInQueue = true;   // its files may be here: its body starts in this frame
                return true;
            case UserRemovedEvent rem:
                if (heldUsers.Remove(rem.ObjectId, out var gone)) DropHeld(gone);
                DropRide(rem.ObjectId);
                return false;
        }
        if (heldUsers.Count == 0 && heldRides.Count == 0 && heldGear.Count == 0) return false;
        if (ev is SkillDamageEvent dmg) { TakeHeldIn(dmg.Damage); return false; }
        int about = HeldPcOf(ev);
        var waits = heldUsers.TryGetValue(about, out var h) ? h.Pending : heldRides.TryGetValue(about, out var on) ? on.Pending : GearWaits(about, ev);
        waits?.Enqueue(ev);
        return waits != null;
    }

    /// <summary>The one player an event is about (0 for an event about none, or about several: a damage record).</summary>
    static int HeldPcOf(ReplayEvent ev) => ev switch
    {
        UserMovedEvent e => e.ObjectId,
        UserStatEvent e => e.Stat.ObjectId,
        UserBattleEvent e => e.ObjectId,
        UserStateEvent e => e.ObjectId,
        UserDeadEvent e => e.ObjectId,
        UserRevivalEvent e => e.ObjectId,
        UserRevivalConfirmEvent e => e.ObjectId,
        UserTombstoneEvent e => e.ObjectId,
        UserBuffEvent e => e.Buff.OwnerObjectId,
        SkillUsedEvent e => e.Use.ActorId,
        SkillSyncedEvent e => e.Sync.ActorId,
        SkillCancelledEvent e => e.ActorId,
        _ => 0,
    };

    /// <summary>Dresses every held player a damage record names (owner, caster, targets, each projectile's hits and bounces,
    /// released PCs), and a held player riding the owner (a ridee's record finds its rider, <see cref="RiderOf"/>), before it
    /// runs.</summary>
    void TakeHeldIn(SkillDamage d)
    {
        TakeHeldId(d.OwnerId); TakeHeldId(d.TargetId); TakeHeldId(d.CasterId);
        foreach (var t in d.Targets) TakeHeldId(t.TargetId);
        if (d.Projectiles != null)
            foreach (var t in d.Projectiles)
            {
                TakeHeldId(t.TargetId);
                if (t.Links != null) foreach (var l in t.Links) TakeHeldId(l.TargetId);
            }
        if (d.Released != null) foreach (var id in d.Released) TakeHeldId(id);
        TakeHeldRider(d.OwnerId);
    }

    /// <summary>Dresses the held player whose add rides the ridee of this object id.</summary>
    void TakeHeldRider(int rideeId) => TakeHeldId(HeldRiderOf(rideeId));

    /// <summary>The object id of the held player whose add rides the ridee of this object id, -1 for none (read only).</summary>
    int HeldRiderOf(int rideeId)
    {
        if (rideeId == 0) return -1;
        foreach (var h in heldUsers.Values)
            if (h.Add.User.Ride is { } ride && ride.ObjectId == rideeId) return h.Add.User.ObjectId;
        foreach (var h in heldRides.Values) if (h.Action.ObjectId == rideeId) return h.User.ObjectId;
        return -1;
    }

    void TakeHeldId(int objectId)
    {
        if (heldUsers.Count > 0 && heldUsers.TryGetValue(objectId, out var h)) TakeHeld(h);
        TakeHeldRideOf(objectId);
        TakeGearChangeOf(objectId);
    }

    /// <summary>Ends a hold: the add's dress (waiting for its workers when they are still on it), then its player's events.
    /// A hold another take ended already (a handler of an earlier dress in the same pass) is not dressed again.</summary>
    void TakeHeld(HeldUser h, bool ready = false)
    {
        if (!heldUsers.TryGetValue(h.Add.User.ObjectId, out var cur) || cur != h) return;
        heldUsers.Remove(h.Add.User.ObjectId);
        if (!ready && h.Body == null && !GearReady(h.Add)) GearForcedTakes++;
        takenBody = h.Body;
        try { Apply(h.Add); }
        catch (Exception ex) { EventFault(nameof(UserAddedEvent), ex); }
        finally { takenBody = null; }
        while (h.Pending.TryDequeue(out var ev)) ApplyWaited(ev);
    }

    /// <summary>An event that waited: a throw stops its own handling only, as in <see cref="Drain"/>, so the ones behind it are not lost.</summary>
    void ApplyWaited(ReplayEvent ev)
    {
        try { Apply(ev); }
        catch (Exception ex) { EventFault(ev.GetType().Name, ex); }
    }

    void DropHeld(HeldUser h)
    {
        DropBody(h.Body);
        if (gearPreps.Remove(h.Add, out var p)) equip.Drop(p);
    }

    void DropGearPreps()
    {
        DropRides();
        foreach (var h in heldUsers.Values) DropBody(h.Body);
        heldUsers.Clear();
        ArrivalTime.PlayersWait = false;
        equip.DropLoose();
        foreach (var p in gearPreps.Values) equip.Drop(p);
        gearPreps.Clear();
    }
}
