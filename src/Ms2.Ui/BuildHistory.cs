using System;
using System.Collections.Generic;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui;

/// <summary>What the build history tells the player in one short line (<see cref="BuildHistory.Say"/>).</summary>
public enum BuildHistoryNote
{
    /// <summary>The change was to a piece with contents or settings of its own, which taking it back would lose.</summary>
    KeepsState,
    /// <summary>The place no longer holds what the change left there.</summary>
    ChangedSince,
    /// <summary>The piece is not in the furnishing storage, so placing it again would buy it.</summary>
    NotStored,
    /// <summary>The change would be paid from the home's budget: only the owner's storage gives a piece for free.</summary>
    OwnerOnly,
    /// <summary>A bought piece was taken back: it is in the furnishing storage, the price does not come back.</summary>
    BoughtStays,
    /// <summary>The server did not answer.</summary>
    NoAnswer,
}

/// <summary>
/// Own addition, the client has none: undo and redo of this player's own building. The list is fed only by the server's answers to
/// requests sent by hand, and a step is taken back or done again with the ordinary building requests, one at a time: the next
/// goes out after the answer to the one before and never sooner than <see cref="EditMs"/> after it.
/// <para>It never buys. A piece goes back to a cell only from the furnishing storage: a stack with a free piece of the same item
/// and design is looked for before the hold request and again when its answer is here, which the server sends after everything
/// the edit before it changed. In a planner (plot mode 1 or 3) nothing is taken or paid.</para>
/// <para>The hold answers of a run do not reach the build tool: the craft keeps the piece the player holds, and the run ends by
/// asking the server for that piece again, so both sides hold the same one.</para>
/// </summary>
public sealed class BuildHistory
{
    public const int MaxSteps = 50;
    /// <summary>The least time between two edits: a turning cube is held that long too (<see cref="CubeCellMap.RotateMilliseconds"/>).</summary>
    public const int EditMs = 200;
    /// <summary>How long a step waits for its piece to show up in the storage: the answer to a removal can come before the stack.</summary>
    public const int StoredWaitMs = 1000;
    public const int AnswerMs = 5000;
    /// <summary>How long an edit made by hand can still become a step; a press waits for it <see cref="AnswerMs"/> only.</summary>
    public const int ForgetMs = 30000;

    /// <summary>What a cell holds: nothing, the map's own cube (item id 0), or a placed piece.</summary>
    internal readonly record struct Piece(bool Any, CubeItemInfo Item, float Yaw)
    {
        public bool Placed => Any && Item is { ItemId: not 0 };

        public bool SameItem(Piece o) => Placed == o.Placed && (!Placed || Item.ItemId == o.Item.ItemId && Item.IsSameItem(o.Item));

        public bool Same(Piece o) => SameItem(o) && Any == o.Any && (!Placed || SameYaw(Yaw, o.Yaw));
    }

    sealed class Step
    {
        public int Key;
        public Piece Before, After;
        /// <summary>The placed piece was not in the storage: the server sold it.</summary>
        public bool Bought;
        /// <summary>A helper's change: a piece placed again would be paid from the home's budget.</summary>
        public bool Helper;
        /// <summary>Somebody else changed the cell since.</summary>
        public bool Stale;
        /// <summary>No step at all, only the reason: the press says it and takes the entry off the list.</summary>
        public BuildHistoryNote? Closed;
    }

    enum Edit { Place, Remove, Rotate }

    readonly record struct Asked(Edit Kind, int Key, bool Bought, long At);

    enum Phase { Idle, Stored, Hold, Ready, Answer, Restore }

    readonly CubeCraftState craft;
    readonly FurnishingStock stock;
    readonly Action<IOutPacket> send;
    readonly List<Step> done = new(), undone = new();
    readonly List<Asked> asked = new();
    readonly List<Asked> overdue = new();   // asked for longer than AnswerMs ago: no press waits for them

    /// <summary>The short line to show.</summary>
    public Action<BuildHistoryNote> Say;
    /// <summary>Raised when a button would change: <see cref="CanUndo"/>, <see cref="CanRedo"/> or <see cref="Busy"/>.</summary>
    public Action Changed;

    int wanted;             // presses still to do: above 0 undo, below 0 redo
    Phase phase;
    Step step;
    bool undoing;
    int turns;
    long since;             // when the phase began
    long lastEdit = long.MinValue / 2;
    CubeItemInfo holding;   // the piece the run asked the server to hold
    CubeItemInfo late;      // a hold that was given up: its answer must not reach the build tool
    bool handChanged;       // the server holds another piece than the craft
    bool boughtSaid;
    long now;

    // what the list belongs to: another craft, cube map or plot mode is another building session
    CubeCraftState.Craft seenCraft;
    CubeCellMap seenMap;
    int seenPlotMode;

    public BuildHistory(CubeCraftState craft, FurnishingStock stock, Action<IOutPacket> send)
    {
        this.craft = craft;
        this.stock = stock;
        this.send = send;
    }

    public int UndoCount => done.Count;
    public int RedoCount => undone.Count;

    /// <summary>A run is on its way: the build tool sends nothing until it is over.</summary>
    public bool Busy => phase != Phase.Idle || wanted != 0 || handChanged;

    /// <summary>A step has begun; before that the run still waits for the edits made by hand.</summary>
    public bool Running => phase != Phase.Idle || handChanged;

    public bool CanUndo => done.Count > 0;
    public bool CanRedo => undone.Count > 0;

    CubeCellMap Map => craft.BuildContext?.Cubes;

    /// <summary>The field is a room where the server builds for free: nothing comes from or goes to the storage.</summary>
    public Func<bool> FreeRoom;

    // a planner or a free room: no piece is needed, bought or given back
    bool Free => seenPlotMode is 1 or 3 || FreeRoom?.Invoke() == true;

    static bool SameYaw(float a, float b)
    {
        float d = MathF.Abs(a - b) % 360f;
        return d < 1f || d > 359f;
    }

    /// <summary>Whether a piece of the item has contents, settings or a state of its own that its removal loses, or is one the
    /// client asks about before it is removed (<see cref="CubeCraftState.RemoveKey(bool, Func{int, bool}, out CubeCraftState.RemoveConfirm, out CubeRemoveRequest)"/>):
    /// notes, portals, triggers, mannequins, banks, passwords, growing plants and animals, hired maids. Without item data: yes.</summary>
    public static bool KeepsState(CubeBuildContext c, int itemId)
    {
        if (c?.ItemDataOf?.Invoke(itemId) is not { } data || data.HasMaidId) return true;
        if (data.InstallObjCode == 0 || c.ObjectDataOf?.Invoke(data.InstallObjCode) is not { } obj) return false;
        if (obj.Config is { Enabled: not 0 }) return true;
        if (obj.Cube is not { Enabled: true } fc) return false;
        return fc.UiFunction is 1 or 2 or 4 or 6                       // trigger tool, mannequin, bank, password
            || fc.ControlType is 6 or 7 or 8 or 0xb or 0xc or 0xd       // portal, breeding, farming, installed npc, notice, nurturing
            || (fc.ForbidClimb | fc.ForbidJump | fc.ForbidSkill | fc.ForbidPlayInstrument) != 0;
    }

    Piece PieceAt(int key)
    {
        if (Map is not { } map || !map.TryCubeItemAtKey(key, out var item) || item == null) return default;
        float yaw = map.TryRotation(key, out float r) ? r : 0;
        return new Piece(true, item.ItemId == 0 ? item : Copy(item), yaw);
    }

    static CubeItemInfo Copy(CubeItemInfo i) => new() { ItemId = i.ItemId, InstanceId = i.InstanceId, Count = i.Count, Look = i.Look };

    static int KeyOf(int packedCell)
    {
        var (x, y, z) = CubeCell.Unpack(packedCell);
        return CubeCell.Key(x, y, z);
    }

    /// <summary>The list is emptied: the end of the build mode, another map, a new size, a layout or a clear. A request on its way
    /// stays sent; its answer makes no step.</summary>
    public void Reset()
    {
        bool shown = done.Count + undone.Count > 0 || Busy;
        done.Clear();
        undone.Clear();
        asked.Clear();
        overdue.Clear();
        wanted = 0;
        step = null;
        boughtSaid = false;
        if (phase == Phase.Hold) late = holding;
        if (phase != Phase.Restore) phase = Phase.Idle;
        if (shown) Changed?.Invoke();
    }

    // another building session: the server dropped the held piece with the old one
    bool Follow()
    {
        var c = craft.InCubeMode ? craft.Current : null;
        var map = Map;
        int mode = map?.PlotMode ?? 0;
        if (ReferenceEquals(c, seenCraft) && ReferenceEquals(map, seenMap) && mode == seenPlotMode)
        {
            if (map is { Loading: true }) Reset();
            return c != null && map != null;
        }
        bool newCraft = !ReferenceEquals(c, seenCraft) || !ReferenceEquals(map, seenMap);
        seenCraft = c;
        seenMap = map;
        seenPlotMode = mode;
        Reset();
        if (newCraft)
        {
            handChanged = false;
            late = null;
            phase = Phase.Idle;
        }
        return c != null && map != null;
    }

    /// <summary>A building request the player sent by hand; only its answer can make a step. Other packets are passed over.</summary>
    public void Sent(IOutPacket packet)
    {
        if (!Follow()) return;
        switch (packet)
        {
            case CubePlaceRequest p: AskedPlace(p.CellKey, p.Item); break;
            // a piece hung on a wall: its answer is a place answer with the wall's angle, and a plain place puts it back so
            case CubeAttachRequest p: AskedPlace(p.CellKey, p.Item); break;
            case CubeRemoveRequest p: asked.Add(new Asked(Edit.Remove, p.CellKey, false, now)); break;
            case CubeRotateRequest p: asked.Add(new Asked(Edit.Rotate, p.CellKey, false, now)); break;
        }
    }

    void AskedPlace(int key, CubeItemInfo item) => asked.Add(new Asked(Edit.Place, key, !Free && FreePiece(item) == null, now));

    /// <summary>Asks for one step back; the presses are done one after the other. False when there is none.</summary>
    public bool Undo() => Press(1, done.Count);

    /// <summary>Asks for one step to be done again.</summary>
    public bool Redo() => Press(-1, undone.Count);

    bool Press(int sign, int steps)
    {
        if (!Follow() || !Takes) return false;
        // a press the other way takes back one that waits
        if (wanted * sign < 0 && (step == null || Math.Abs(wanted) > 1)) { wanted += sign; Changed?.Invoke(); return true; }
        if (wanted * sign < 0) steps++;      // the running step will be on this list
        if (wanted * sign >= steps) return false;
        wanted += sign;
        if (wanted == 0) wanted = sign;
        Changed?.Invoke();
        return true;
    }

    // a dead builder and a held lift edit nothing
    bool Takes => Dead?.Invoke() != true && craft.Current is { HoldsLift: false };

    /// <summary>The local player is dead: the build tool takes no edit then.</summary>
    public Func<bool> Dead;

    /// <summary>The player wants to build by hand while a run is on: the presses that wait are dropped.</summary>
    public void StopAfterThis()
    {
        if (wanted == 0) return;
        wanted = step == null ? 0 : undoing ? 1 : -1;
        Changed?.Invoke();
    }

    void Stop()
    {
        wanted = 0;
        step = null;
        phase = Phase.Idle;
        Changed?.Invoke();
    }

    void Drop(Step s, BuildHistoryNote why)
    {
        (undoing ? done : undone).Remove(s);
        Stop();
        Say?.Invoke(why);
    }

    void Enter(Phase p)
    {
        phase = p;
        since = now;
    }

    /// <summary>One frame: sends what is due. Costs nothing while no press waits.</summary>
    public void Tick(long milliseconds)
    {
        now = milliseconds;
        if (!Follow()) return;
        if (asked.Count > 0 && now - asked[0].At > AnswerMs)
        {
            overdue.Add(asked[0]);
            asked.RemoveAt(0);
        }
        if (overdue.Count > 0 && now - overdue[0].At > ForgetMs) overdue.RemoveAt(0);
        switch (phase)
        {
            case Phase.Idle:
                if (wanted != 0)
                {
                    // the player's own edits and piece first
                    if (asked.Count == 0 && !craft.Current.RequestPending && Takes) Start();
                }
                else if (handChanged) Restore();
                break;
            case Phase.Stored:
                if (FreePiece(Target.Item) is { } piece) Hold(piece);
                else if (now - since > StoredWaitMs) Drop(step, BuildHistoryNote.NotStored);
                break;
            case Phase.Ready:
                SendEdit();
                break;
            case Phase.Hold:
            case Phase.Answer:
                if (now - since <= AnswerMs) break;
                // what the server did is not known: no step is sure any more
                Reset();
                Say?.Invoke(BuildHistoryNote.NoAnswer);
                break;
            case Phase.Restore:
                if (now - since > AnswerMs) { late = holding; phase = Phase.Idle; Changed?.Invoke(); }
                break;
        }
    }

    Piece Source => undoing ? step.After : step.Before;
    Piece Target => undoing ? step.Before : step.After;

    void Start()
    {
        undoing = wanted > 0;
        var from = undoing ? done : undone;
        if (from.Count == 0) { Stop(); return; }
        step = from[^1];
        turns = 0;
        if (step.Closed is { } why) { Drop(step, why); return; }
        if (step.Stale || !PieceAt(step.Key).Same(Source)) { Drop(step, BuildHistoryNote.ChangedSince); return; }
        if (!Target.Placed || Target.SameItem(Source)) { Enter(Phase.Ready); return; }
        if (step.Helper) { Drop(step, BuildHistoryNote.OwnerOnly); return; }
        if (FreePiece(Target.Item) is { } piece) Hold(piece);
        else Enter(Phase.Stored);
    }

    /// <summary>The piece to hold for a place that costs nothing, null without one: a storage stack of the item and design with
    /// a free piece. In a planner the item alone will do, but a design must be one the player owns, stored or placed.</summary>
    CubeItemInfo FreePiece(CubeItemInfo wantedItem)
    {
        if (wantedItem == null) return null;
        foreach (var s in stock.StorageItems)
        {
            if (s.ItemId != wantedItem.ItemId || s.Count <= 0) continue;
            var info = new CubeItemInfo { ItemId = s.ItemId, InstanceId = s.Uid, Count = wantedItem.Count, Look = s.Look };
            if (wantedItem.IsSameItem(info)) return info;
        }
        if (!Free) return null;
        if (!wantedItem.HasUploadedLook) return Copy(wantedItem);
        return stock.FindStock(wantedItem.InstanceId) is { } placed && placed.ItemId == wantedItem.ItemId ? Copy(wantedItem) : null;
    }

    // Unk_PCCubeCraft::RequestCube (cubecraft_2.cpp:600), as the palette asks: in mode 1 a RequestCube 0 with 0 first
    void Hold(CubeItemInfo piece)
    {
        holding = piece;
        if (craft.Current.Mode == 1 && !handChanged) send(new CubeCraftModeRequest(0));
        handChanged = true;
        send(new CubeCraftItemRequest(piece));
        Enter(Phase.Hold);
    }

    void Restore()
    {
        handChanged = false;
        var c = craft.Current;
        if (c.Mode == 1 || c.Item is not { ItemId: not 0 })
        {
            holding = null;
            send(new CubeCraftModeRequest(c.Mode));
        }
        else
        {
            holding = Copy(c.Item);
            send(new CubeCraftItemRequest(holding));
        }
        Enter(Phase.Restore);
    }

    void SendEdit()
    {
        if (now - lastEdit < EditMs || craft.CubeTurning?.Invoke(step.Key) == true) return;
        if (!Takes) { Stop(); return; }
        var here = PieceAt(step.Key);
        if (turns == 0 ? !here.Same(Source) : !here.SameItem(Source)) { Drop(step, BuildHistoryNote.ChangedSince); return; }
        if (!Target.Placed) send(new CubeRemoveRequest(step.Key));
        else if (Target.SameItem(Source))
        {
            turns++;
            send(new CubeRotateRequest(step.Key, true));
        }
        else
        {
            // asked again right before the place: this is what keeps it free
            if (!Free && stock.FindStored(holding.InstanceId) is not { Count: > 0 }) { Drop(step, BuildHistoryNote.NotStored); return; }
            send(new CubePlaceRequest(step.Key, Copy(holding), Target.Yaw, here.Any ? CubePlaceRequest.ReplaceMode : CubePlaceRequest.PlaceMode));
        }
        lastEdit = now;
        Enter(Phase.Answer);
    }

    /// <summary>The own pc's answer to a hold request (RequestCube 1). True: it belongs to a run and must not reach the craft.</summary>
    public bool OnHeld(CubeItemInfo item)
    {
        if (!Follow()) return false;
        if (phase is Phase.Hold or Phase.Restore && holding != null && IsHold(item, holding))
        {
            if (phase == Phase.Hold) Enter(Phase.Ready);
            else { phase = Phase.Idle; Changed?.Invoke(); }
            return true;
        }
        if (late != null && IsHold(item, late))
        {
            bool byHand = craft.Current.RequestPending;
            late = null;
            return !byHand;
        }
        return Busy && !craft.Current.RequestPending;
    }

    static bool IsHold(CubeItemInfo a, CubeItemInfo b) => a != null && a.ItemId == b.ItemId && a.InstanceId == b.InstanceId;

    /// <summary>The own pc's answer to a craft mode request (RequestCube 0). True: it belongs to a run.</summary>
    public bool OnMode(int mode)
    {
        if (!Follow() || phase == Phase.Idle) return false;
        if (phase == Phase.Restore && holding == null && mode == craft.Current.Mode) { phase = Phase.Idle; Changed?.Invoke(); }
        return true;
    }

    /// <summary>Before the map takes an answer: what its cell holds. Hand it to <see cref="After"/>.</summary>
    public CellBefore Before(int packedCell)
    {
        int key = KeyOf(packedCell);
        return Follow() ? new CellBefore(key, PieceAt(key), OwnerAt(key)) : default;
    }

    /// <summary>What a cell held before an answer (<see cref="Before"/>).</summary>
    public readonly struct CellBefore
    {
        internal readonly int Key;
        internal readonly Piece Piece;
        internal readonly long Owner;
        internal readonly bool Known;

        internal CellBefore(int key, Piece piece, long owner)
        {
            Owner = owner;
            Key = key;
            Piece = piece;
            Known = true;
        }
    }

    /// <summary>After the map took a place, remove or turn answer without an error. Own: the answer names the own pc.</summary>
    public void After(in CellBefore before, byte mode, bool own)
    {
        if (!before.Known || !Follow()) return;
        var kind = KindOf(mode);
        int key = before.Key;
        if (!own)
        {
            foreach (var s in done) if (s.Key == key) s.Stale = true;
            foreach (var s in undone) if (s.Key == key) s.Stale = true;
            return;
        }
        if (phase == Phase.Answer && step != null && step.Key == key) { Answered(); return; }
        // the answers come in the order of the requests: the late ones first
        var from = overdue;
        int at = overdue.FindIndex(a => a.Kind == kind && a.Key == key);
        if (at < 0) at = (from = asked).FindIndex(a => a.Kind == kind && a.Key == key);
        if (at < 0)
        {
            // not asked for here one by one: a clear or a layout, which take many cubes in the player's name
            Reset();
            return;
        }
        bool bought = from[at].Bought;
        from.RemoveAt(at);
        // a run did not wait for it: the presses still to do were meant for the step before
        if (from == overdue) StopAfterThis();
        Record(before, PieceAt(key), bought);
    }

    static Edit KindOf(byte mode) => mode switch
    {
        ResponseCubeRemove.Mode => Edit.Remove,
        ResponseCubeRotate.Mode => Edit.Rotate,
        _ => Edit.Place,
    };

    void Record(in CellBefore before, Piece here, bool bought)
    {
        int key = before.Key;
        var was = before.Piece;
        if (was.Same(here)) return;
        var c = craft.BuildContext;
        var s = new Step { Key = key, Before = was, After = here, Bought = bought };
        bool turn = was.Placed && was.SameItem(here);
        if (!turn && (was.Placed && KeepsState(c, was.Item.ItemId) || here.Placed && KeepsState(c, here.Item.ItemId)))
            s.Closed = BuildHistoryNote.KeepsState;
        else if (!turn && !here.Placed && !was.Placed) return;    // the map's own cube: nothing the player owns
        // the server pays a place on a plot that is not the account's from the home's budget
        s.Helper = !Free && (here.Placed ? OwnerAt(key) : before.Owner) != c?.AccountId;
        s.Bought |= s.Helper && here.Placed && !turn;
        if (!turn && s.Helper && was.Placed && s.Closed == null) s.Closed = BuildHistoryNote.OwnerOnly;
        if (s.Bought) boughtSaid = false;
        undone.Clear();
        done.Add(s);
        if (done.Count > MaxSteps) done.RemoveAt(0);
        Changed?.Invoke();
    }

    // the owner of the plot a cell's cube is on; the home's for a cell without one
    long OwnerAt(int key)
    {
        if (Map is not { } map) return 0;
        long owner = map.TryTraits(key, out var t) ? map.OwnerIdOf(t.Group, t.Floor) : 0;
        return owner != 0 ? owner : map.Owner;
    }

    void Answered()
    {
        var s = step;
        var here = PieceAt(s.Key);
        bool turning = Target.Placed && Target.SameItem(Source);
        if (turning && here.SameItem(Target) && !here.Same(Target) && turns < 3) { Enter(Phase.Ready); return; }
        (undoing ? done : undone).Remove(s);
        bool reached = Target.Placed ? here.Same(Target) : !here.Placed;
        if (!reached) { Stop(); return; }
        if (undoing) s.Before = here; else s.After = here;
        bool bought = undoing && s.Bought;
        s.Bought = false;
        // a helper's piece would be paid again
        if (turning || !undoing || !s.Helper) (undoing ? undone : done).Add(s);
        if (wanted > 0 == undoing) wanted -= Math.Sign(wanted);   // else the presses that wait are the other way
        step = null;
        phase = Phase.Idle;
        Changed?.Invoke();
        if (bought && !boughtSaid)
        {
            boughtSaid = true;
            Say?.Invoke(BuildHistoryNote.BoughtStays);
        }
    }

    /// <summary>An error answer for the own pc: it names no cell. The run stops there and the step stays on its list; the
    /// caller shows the server's own text. A place's error without a text is no refusal: the piece was bought, and the
    /// place's own answer follows.</summary>
    public void Refused(byte mode, int error)
    {
        if (!Follow()) return;
        if (mode == ResponseCubePlace.ModePlace && error == ResponseCubePlace.ErrorNoText)
        {
            var from = overdue.Exists(a => a.Kind == Edit.Place) ? overdue : asked;
            int sold = from.FindIndex(a => a.Kind == Edit.Place);
            if (sold >= 0) from[sold] = from[sold] with { Bought = true };
            if (phase == Phase.Answer) StopAfterThis();    // a run buys nothing: if a server sells all the same, no further step
            return;
        }
        if (phase == Phase.Hold) { late = null; Stop(); return; }
        if (phase == Phase.Answer)
        {
            // turned part of the way: the step goes on from where the piece stands now
            if (turns > 1 && PieceAt(step.Key) is var here && here.SameItem(Source))
            {
                if (undoing) step.After = here; else step.Before = here;
            }
            Stop();
            return;
        }
        var kind = KindOf(mode);
        int at = overdue.FindIndex(a => a.Kind == kind);
        if (at >= 0) overdue.RemoveAt(at);
        else if ((at = asked.FindIndex(a => a.Kind == kind)) >= 0) asked.RemoveAt(at);
    }
}
