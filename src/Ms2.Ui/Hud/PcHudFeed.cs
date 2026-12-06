namespace Ms2.Ui.Hud;

/// <summary>
/// What UIHudEntity::Entity::vfunc_8 (@0x140f490b0, uihudentity.cpp:185-214) reads from a PC, with n = its IsDead as every
/// PC part passes it (the chat balloon @0x1418fb5e0, the profile image @0x141a8f920, the buff balloon @0x14128ec60, the HP
/// bar @0x141991da0, the name tag @0x141a5ebe0): the current action state 0x3f (GetCurStateId, StateObserver) hides the
/// part, dead or not; the hidden flag (GameObject::FUN_14123c660, m_unk_b0: any PCBase hide reason, a rider counting only
/// when its ridee is hidden too) and the buff list's hide (PCBase::FUN_141674bc0, AdditionalCliList::IsHidden) hide it
/// only while n is 0.
/// </summary>
public readonly record struct PcHudState(bool StateHidden, bool Hidden, bool Dead)
{
    /// <summary>The state of a PC in action state <paramref name="state"/>, dead or not, culled (the hidden flag as the
    /// test reads it) and hidden by its buffs.</summary>
    public static PcHudState Of(int state, bool dead, bool culled, bool buffHidden) =>
        new(state == FieldSightBand.StateObserver, culled || buffHidden, dead);

    /// <summary>Entity::vfunc_8's PC tests: 1 (hide) for state 0x3f, or for a living PC that is hidden.</summary>
    public bool HidesPart => StateHidden || (Hidden && !Dead);

    /// <summary>
    /// UIHudEntity::Entity::vfunc_10 (@0x140f491e0, uihudentity.cpp:223-250): the part hangs from the actor's node (m_28,
    /// PCBase::FUN_141675150), or from its ridee's (PCBase::GetRidee) when the actor is hidden (FUN_14123c660) and rides.
    /// </summary>
    public static bool AnchorOnRidee(bool hidden, bool riding) => hidden && riding;
}

/// <summary>
/// The field's PC feed of the HUD entity parts: the field layer sets a PC's <see cref="PcHudState"/> on each change (the
/// state packets' state change, death and revival, a hide reason, ride on and off, the buff list's hide), and every part
/// attached for that PC takes it at once. A part attached later takes the state already known. Nothing is polled per frame.
/// </summary>
public sealed class PcHudFeed
{
    sealed class Entry
    {
        public PcHudState State;
        public bool Known;
        public ChatBalloonController.Actor Balloon;
        public PopupProfileImageController.Actor Profile;
        public List<Action<PcHudState>> Parts;
    }

    readonly Dictionary<int, Entry> map = new();

    /// <summary>Called with every changed state (after the parts took it): the name tag and other feeds by object id.</summary>
    public Action<int, PcHudState> Changed;

    /// <summary>The PC's last state; the default (shown, alive) when none was set.</summary>
    public PcHudState Of(int objectId) => map.TryGetValue(objectId, out var e) ? e.State : default;

    /// <summary>The field layer: the PC's state now. Nothing happens when it did not change.</summary>
    public void Set(int objectId, PcHudState state)
    {
        if (!map.TryGetValue(objectId, out var e)) map[objectId] = e = new Entry();
        else if (e.Known && e.State == state) return;
        e.State = state;
        e.Known = true;
        Apply(e);
        Changed?.Invoke(objectId, state);
    }

    /// <summary>The HUD: the PC's chat balloon and profile image actors (either may be null), given the known state.</summary>
    public void Attach(int objectId, ChatBalloonController.Actor balloon, PopupProfileImageController.Actor profile)
    {
        if (!map.TryGetValue(objectId, out var e)) map[objectId] = e = new Entry();
        e.Balloon = balloon;
        e.Profile = profile;
        if (e.Known) Apply(e);
    }

    /// <summary>Another part of the PC (the buff balloon, the shield bar): <paramref name="take"/> gets the known state now and
    /// each change after, until <see cref="DetachPart"/>.</summary>
    public void AttachPart(int objectId, Action<PcHudState> take)
    {
        if (take == null) return;
        if (!map.TryGetValue(objectId, out var e)) map[objectId] = e = new Entry();
        (e.Parts ??= new List<Action<PcHudState>>()).Add(take);
        if (e.Known) take(e.State);
    }

    /// <summary>The part let go (its actor released).</summary>
    public void DetachPart(int objectId, Action<PcHudState> take)
    {
        if (map.TryGetValue(objectId, out var e)) e.Parts?.Remove(take);
    }

    /// <summary>The HUD let the PC's chat balloon and profile image go; the state stays until the field layer removes the PC.</summary>
    public void Detach(int objectId)
    {
        if (map.TryGetValue(objectId, out var e)) { e.Balloon = null; e.Profile = null; }
    }

    /// <summary>The PC left the field.</summary>
    public void Remove(int objectId) => map.Remove(objectId);

    /// <summary>Every PC gone (a field change).</summary>
    public void Clear() => map.Clear();

    static void Apply(Entry e)
    {
        var s = e.State;
        if (e.Balloon is { } b) { b.StateHidden = s.StateHidden; b.Hidden = s.Hidden; b.Dead = s.Dead; }
        if (e.Profile is { } p) { p.StateHidden = s.StateHidden; p.Hidden = s.Hidden; p.Dead = s.Dead; }
        if (e.Parts != null) foreach (var take in e.Parts) take(s);
    }
}
