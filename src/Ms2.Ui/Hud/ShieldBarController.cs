using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIShieldBar (client/ms2/uishieldbar.cpp, UI 0x4f77, "ShieldBar"), the C++ side of uishieldbar: the shield gauge over an
/// actor's head. A UIHudEntity like <see cref="BuffBalloonController"/>: one movie for every actor, whose root makes one
/// "UIShieldBar" clip per actor (createEntity); a released actor's entity goes to a pool and is handed to the next actor.
/// Each clip (ShieldBar) shows on open(cur, max) and sets m_shield.m_gauge.gauge's width to cur / max of its full width.
/// <para>
/// Who has one: the owner's vfunc_81. MyPC's (@0x141523480) while the DisplayMyShieldGauge option is on; another PC's
/// (PC::vfunc_81 @0x141656f80) while it is in the local player's party and DisplayPartyShieldGauge is on; an npc has none
/// (PCBase::vfunc_81 returns null, CNpc does not override it). The buff list feeds it: AddBuffUI
/// (additionalcli_2.cpp:1253-1254) gives a shield level's value to PCBase::UpdateShieldBar (<see cref="Entity.Set"/> and
/// <see cref="Entity.SetShown"/>), a value change (DecodeModifyPacket flag 2, additionalcli_1.cpp:200-206, then
/// AdditionalCli::UpdateShieldBar :583) goes to <see cref="Entity.Change"/>, which stops the bar at 0, and RemoveBuffUI
/// (:1281-1285) stops it (<see cref="Entity.Stop"/>).
/// </para>
/// </summary>
public sealed class ShieldBarController : UiController
{
    public const int UiId = 0x4f77;

    public override string Movie => "uishieldbar";
    protected override string EntityMethod => "createEntity";
    protected override bool IsDialog => false;              // a UIHudEntity (UIHeadUpDisplay)
    public override string TypeName => "ShieldBar";          // GetTypeName (@0x140e862a0)
    public override int LoadLayer => CommonDepth.HpBar;       // LoadSwf(3) (uiservice.cpp:939-940)

    /// <summary>m_70 (the ctor @0x140e861f0): the movie class of each actor's clip.</summary>
    public const string EntityClass = "UIShieldBar";

    /// <summary>What the bar reads from an actor (PCBase).</summary>
    public sealed class Actor
    {
        public int ObjectId;
        /// <summary>PCBase IsDead: vfunc_8 hides the bar of a dead actor, and UpdateShieldBar does nothing for one.</summary>
        public bool Dead;
        /// <summary>PCBase::FUN_141670390 (pcbase.cpp:2328): the HP bar's height over the actor (OffsetPcHpbar, the emotion
        /// offset and the mount's hpBarOffsetY), vfunc_9's base.</summary>
        public float Offset;
        /// <summary>GameObject m_unk_bc: the distance to the local player (Entity::FUN_140f48e20).</summary>
        public float Distance;
        /// <summary>The action state 0x3f test of Entity::vfunc_8 (uihudentity.cpp @0x140f490b0).</summary>
        public bool StateHidden;
        /// <summary>The riding and FUN_141674bc0 tests of Entity::vfunc_8.</summary>
        public bool Hidden;
    }

    /// <summary>FUN_140e860f0 (@0x140e860f0), per frame: the option gate of the actor's bar (the local player's by
    /// DisplayMyShieldGauge, a party PC's by DisplayPartyShieldGauge, another PC's none, anything else on); 0 hides it.</summary>
    public Func<Actor, bool> Gate = _ => true;
    /// <summary>IsUpperTargetId (@0x140930110): the object is the local player's.</summary>
    public Func<int, bool> IsUpperTarget = _ => false;
    /// <summary>HpBarDistance (constants +0x2c8, 400 by default), m_54 of every entity (the Entity ctor @0x140e855f0).</summary>
    public float VisibleDistance = 400;
    /// <summary>ShieldBarOffsetY (constants +0xe610, -10 by default), added to the actor's offset (vfunc_9 @0x140e85e60).</summary>
    public float OffsetY = -10;

    /// <summary>UIShieldBar::Entity (@0x140e855f0) over UIHudEntity::TimerEntity and Entity.</summary>
    public sealed class Entity : IShieldBar
    {
        internal ShieldBarController Owner;
        public Actor Actor;          // m_1c
        public object Clip;          // m_38
        /// <summary>What stands for the clip while the bars are drawn without the movie (<see cref="Make"/>).</summary>
        public IShieldSign Sign;
        /// <summary>m_a0 / m_a8: the shield's current and maximum value.</summary>
        public long Cur, Max;
        /// <summary>m_b0 (FUN_140e85ed0): the shield is shown; vfunc_8 hides the bar without it.</summary>
        public bool ShieldShown;
        /// <summary>m_b4: the value changed since the gauge was last set (vfunc_6).</summary>
        public bool Changed;
        /// <summary>m_b8: the gauge clip's full width, read at the open (vfunc_5).</summary>
        public int GaugeWidth;
        public bool Reopen;          // m_48: open on the next shown frame
        public bool Active;          // m_4c
        public bool Hidden;          // m_58
        public bool Held;            // m_60 (TimerEntity): shown without the timer
        public bool ClipVisible;     // the clip's visibility (FUN_140f48dc0)
        public int Opens, Hides;
        public float X, Y;           // the clip's place, stage units
        public bool Placed;
        /// <summary>m_shield.m_gauge and its gauge, found once (the movie's timeline children do not change).</summary>
        internal object GaugeClip, GaugeBar;
        /// <summary>GetWidthCeil / 2 of the clip, read again when the gauge changes.</summary>
        internal int HalfWidth = -1;

        /// <summary>FUN_140e85f10 (@0x140e85f10): m_b4 = whether the pair differs (or was already changed), the pair kept,
        /// held (FUN_140f49470: m_60 = 1) and started (TimerEntity::vfunc_2: m_48 = m_4c = 1; the timer runs for m_64, which is
        /// never set, so the bar stays up by m_60).</summary>
        public void Set(long cur, long max)
        {
            Changed = Changed || Cur != cur || Max != max;
            Cur = cur;
            Max = max;
            Held = true;
            Reopen = true;
            Active = true;
        }

        /// <summary>FUN_140e85ed0 (@0x140e85ed0): m_b0.</summary>
        public void SetShown(bool shown) => ShieldShown = shown;

        /// <summary>FUN_140e85fc0 (@0x140e85fc0): the pair kept; when active and changed, an empty shield stops the bar
        /// (vfunc_3), else the gauge is set on the next frame (m_b4).</summary>
        public void Change(long cur, long max)
        {
            bool changed = Changed || Cur != cur || Max != max;
            Cur = cur;
            Max = max;
            if (!Active || !changed) return;
            if (Cur == 0) Stop();
            else Changed = true;
        }

        /// <summary>vfunc_3 (@0x140e856f0): TimerEntity::vfunc_3 (m_48 = m_4c = 0, m_60 = 0, the timer expired), then
        /// vfunc_7.</summary>
        public void Stop()
        {
            Reopen = false; Active = false; Held = false;
            Owner.Close(this);
        }
    }

    readonly Dictionary<int, Entity> entities = new();    // m_a8
    readonly LinkedList<Entity> pool = new();             // m_78

    /// <summary>The entities by actor id, for the shots and tests.</summary>
    public IReadOnlyDictionary<int, Entity> Entities => entities;
    /// <summary>Makes the drawing of a bar; null while the movie's clips show the bars.</summary>
    public Func<IShieldSign> Make;
    /// <summary>The clips made by createEntity so far.</summary>
    public int ClipsMade { get; private set; }

    /// <summary>OnLoadComplete (@0x140e862f0): CreateEntityCache(m_68), with UIHudEntity's count of 0: no clip is made ahead.</summary>
    public override void OnLoadComplete() { }

    /// <summary>The root stays where the movie put it, shown.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Host?.Entity != null) Host.SetVisible(Host.Entity, true);
    }

    /// <summary>vfunc_7 (@0x140e85cf0): m_shield plays "_hide" (the clip itself stays visible).</summary>
    void Close(Entity e)
    {
        if (e.Sign != null) { e.Sign.Close(); e.Hides++; return; }
        if (e.Clip == null || Host.Get(e.Clip, "m_shield") is not { } shield || Ms2.Avm2.Rt.IsNullish(shield)) return;
        Host.Invoke(shield, "gotoAndPlay", "_hide");
        e.Hides++;
    }

    /// <summary>FUN_140f48dc0: the clip's visibility.</summary>
    void SetClipVisible(Entity e, bool visible)
    {
        e.ClipVisible = visible;
        e.Sign?.SetVisible(visible);
        if (e.Clip != null) Host.SetVisible(e.Clip, visible);
    }

    /// <summary>FUN_140f48e80: m_58 set; clearing it asks for a new open (FUN_140f48d80).</summary>
    static void SetHidden(Entity e, bool hidden)
    {
        if (e.Hidden == hidden) return;
        if (!hidden) e.Reopen = true;
        e.Hidden = hidden;
    }

    /// <summary>m_38 -> m_shield -> m_gauge -> gauge (FUN_1409b4560 by name), null when one is missing; kept once found.</summary>
    (object Gauge, object Bar) GaugeOf(Entity e)
    {
        if (e.GaugeBar != null) return (e.GaugeClip, e.GaugeBar);
        if (e.Clip == null) return (null, null);
        var shield = Host.Get(e.Clip, "m_shield");
        if (Ms2.Avm2.Rt.IsNullish(shield)) return (null, null);
        var gauge = Host.Get(shield, "m_gauge");
        if (Ms2.Avm2.Rt.IsNullish(gauge)) return (null, null);
        var bar = Host.Get(gauge, "gauge");
        if (Ms2.Avm2.Rt.IsNullish(bar)) return (gauge, null);
        e.GaugeClip = gauge;
        e.GaugeBar = bar;
        return (gauge, bar);
    }

    /// <summary>vfunc_5 (@0x140e85790): Entity::vfunc_5 (the clip shown, m_48 = 0), open(m_a0, m_a8), then m_b8 = the gauge's
    /// width (GetWidthCeil).</summary>
    void Open(Entity e)
    {
        SetClipVisible(e, true);
        e.Reopen = false;
        if (e.Sign != null)
        {
            e.Opens++;
            e.GaugeWidth = e.Sign.Open(e.Cur, e.Max);
            e.HalfWidth = -1;
            return;
        }
        if (e.Clip == null) return;
        e.Opens++;
        Host.Invoke(e.Clip, "open", (double)e.Cur, (double)e.Max);
        if (GaugeOf(e).Bar is { } bar) e.GaugeWidth = (int)Math.Ceiling(Ms2.Avm2.Rt.ToNumber(Host.Get(bar, "width")));
        e.HalfWidth = -1;
    }

    /// <summary>The entity's clip, or what is drawn for it, hidden (the Entity ctor's FUN_140f48dc0(0)).</summary>
    bool Raise(Entity e)
    {
        if (Make != null) e.Sign = Make();
        else
        {
            if (Host?.Entity == null) return false;
            // the flag IsUpperTargetId gives is overwritten with false before the call
            var clip = Host.Invoke(Host.Entity, "createEntity", (double)e.Actor.ObjectId, EntityClass, false);
            if (Ms2.Avm2.Rt.IsNullish(clip)) return false;
            ClipsMade++;
            // the client's next render event (stage.invalidate -> validateNow, UiHost's open note) runs the new clip's configUI
            // (visible = false, m_shield.visible = false) before the first vfunc_5 can open it; our player runs it on its next
            // tick, which can come after an open in this frame and hide the opened bar, so the clip is validated here
            if (!Ms2.Avm2.Rt.ToBoolean(Host.Get(clip, "initialized"))) Host.Invoke(clip, "validateNow");
            e.Clip = clip;
        }
        SetClipVisible(e, false);
        return true;
    }

    /// <summary>The bars drawn anew in the way <see cref="Make"/> names now: one that shows opens again on the next frame.</summary>
    public void Redraw()
    {
        pool.Clear();
        foreach (var e in entities.Values)
        {
            (e.Clip, e.GaugeClip, e.GaugeBar) = (null, null, null);
            e.Sign = null;
            e.Placed = false;
            Raise(e);
            if (e.Active) e.Reopen = true;
        }
    }

    /// <summary>
    /// GetOrCreateEntity (@0x140e86610, through FUN_140e86320 @0x140e86320): none for an actor that is gone; the actor's entity
    /// is released first; a pooled one is handed over (its clip moved by updateEntity when the local player's is involved),
    /// else the root's createEntity(id, m_70, false) makes the clip and a new entity (its clip hidden). FUN_140e86320 then sets
    /// the clip's scale to 100 (FUN_140e86090: SetScaleFloat(100, 100), the display info's percent, 1 in AS3).
    /// </summary>
    public Entity GetEntity(Actor a)
    {
        if (a == null || Make == null && Host?.Entity == null) return null;       // IsActorGone
        Release(a.ObjectId);
        Entity e;
        if (pool.First is { } node)
        {
            pool.RemoveFirst();
            e = node.Value;
            int old = e.Actor?.ObjectId ?? 0;
            if (a.ObjectId != old)
            {
                bool upper = IsUpperTarget(a.ObjectId);
                if (IsUpperTarget(old) || upper)
                {
                    if (e.Sign != null) e.Sign.SetUpper(upper);
                    else if (e.Clip != null) Host.Invoke(Host.Entity, "updateEntity", e.Clip, upper);
                }
            }
            e.Actor = a;               // FUN_140f48ce0
            entities[a.ObjectId] = e;
        }
        else
        {
            e = new Entity { Owner = this, Actor = a };
            if (!Raise(e)) return null;
            entities[a.ObjectId] = e;
        }
        if (e.Clip != null) { Host.Set(e.Clip, "scaleX", 1.0); Host.Set(e.Clip, "scaleY", 1.0); }
        return e;
    }

    /// <summary>
    /// ReleaseEntity (uihudentity.cpp @0x140f49c00; FUN_140e863f0 from PCBase's teardown, pcbase.cpp:890): vfunc_4
    /// (@0x140e85720: Entity::vfunc_4 hides the clip and clears m_1c, m_48, m_4c, m_50, m_58; then the values, m_b0, m_b4 and
    /// m_b8) and the entity pooled. m_60 stays.
    /// </summary>
    public void Release(int actorId)
    {
        if (!entities.Remove(actorId, out var e)) return;
        SetClipVisible(e, false);
        e.Reopen = e.Active = e.Hidden = false;
        e.Actor = null;
        e.Cur = e.Max = 0;
        e.ShieldShown = e.Changed = false;
        e.GaugeWidth = 0;
        pool.AddLast(e);
    }

    // ---- the owners' pointers (MyPC::vfunc_81, PC::vfunc_81) -----------------------------------------------------------

    readonly Dictionary<Actor, Entity> bars = new();      // PCBase m_spA68

    /// <summary>
    /// MyPC::vfunc_81 / PC::vfunc_81: the actor's bar (m_spA68), made by FUN_140e86320(m_unk_70) on first use; none while
    /// the owner's gate (<paramref name="allowed"/>: the option, and a PC's party test) is off, even when one was made.
    /// </summary>
    public Entity BarOf(Actor a, bool allowed)
    {
        if (a == null || !allowed) return null;
        if (bars.TryGetValue(a, out var e)) return e;
        e = GetEntity(a);
        if (e != null) bars[a] = e;
        return e;
    }

    /// <summary>The actor's teardown (PCBase::vfunc_16, pcbase.cpp:880-890): m_spA68 dropped and FUN_140e863f0 releases
    /// its bar.</summary>
    public void Remove(Actor a)
    {
        if (a == null) return;
        bars.Remove(a);
        Release(a.ObjectId);
    }

    // ---- the frame (UIHudEntity::vfunc_15, uihudentity.cpp @0x140f49950) ----------------------------------------------

    /// <summary>
    /// vfunc_8 (@0x140e85dd0): 1 when the gate is off, without an actor, without m_b0 or for a dead actor; else
    /// TimerEntity::vfunc_8 (@0x140f49540): not held and the timer over (it never runs here); then Entity::vfunc_8
    /// (@0x140f490b0): past m_54, the 0x3f state, the riding tests.
    /// </summary>
    int HideTest(Entity e)
    {
        var a = e.Actor;
        if (a == null || !Gate(a)) return 1;
        if (!e.ShieldShown) return 1;
        if (a.Dead) return 1;
        if (!e.Held) return 1;
        if (a.Distance > VisibleDistance) return 1;
        if (a.StateHidden) return 1;
        if (a.Hidden) return 1;
        return 0;
    }

    /// <summary>
    /// Every frame, per entity of an actor still there: an inactive one (m_4c 0) is skipped; one the camera cannot project
    /// (<paramref name="project"/> null) or that the tests hide is hidden once (vfunc_7); else it is opened when asked (m_48,
    /// vfunc_5) and placed (vfunc_6). <paramref name="project"/> gives the actor's anchor (vfunc_10, its "Eff_UI" dummy) on
    /// the stage (the screen point times GetMovieScale) and FUN_1412762d0's camera-pitch shift there.
    /// </summary>
    public void Process(Func<Actor, (float X, float Y, float Shift)?> project)
    {
        if (Make == null && Host?.Entity == null) return;
        foreach (var e in entities.Values)
        {
            if (e.Actor == null || !e.Active) continue;
            var pt = project(e.Actor);
            if (pt == null || HideTest(e) != 0)
            {
                if (!e.Hidden) { SetHidden(e, true); Close(e); }
                continue;
            }
            if (e.Hidden) SetHidden(e, false);
            if (e.Reopen) Open(e);
            Place(e, pt.Value);
        }
    }

    /// <summary>
    /// vfunc_6 (@0x140e85970), with m_shield.m_gauge.gauge there: a changed value sets the gauge's width to (int)(cur / max
    /// * m_b8) (as floats) and plays m_gauge's "defence"; then the actor's offset (vfunc_9: FUN_141670390 + ShieldBarOffsetY)
    /// and the pitch shift of its anchor on y, x moved left by half the clip's whole width (GetWidthCeil / 2), and
    /// SetPositionFloat. The clip's width is read again only after an open or a gauge change (nothing else resizes it).
    /// </summary>
    void Place(Entity e, (float X, float Y, float Shift) pt)
    {
        var (gauge, bar) = GaugeOf(e);
        if (bar == null && e.Sign == null) return;
        if (e.Changed)
        {
            float rate = (float)e.Cur / (float)e.Max;
            int width = (int)(rate * (float)e.GaugeWidth);
            if (e.Sign != null) e.Sign.Defend(width);
            else
            {
                Host.Set(bar, "width", (double)width);
                Host.Invoke(gauge, "gotoAndPlay", "defence");
            }
            e.Changed = false;
            e.HalfWidth = -1;
        }
        if (e.HalfWidth < 0) e.HalfWidth = (e.Sign?.Width ?? (int)Math.Ceiling(Ms2.Avm2.Rt.ToNumber(Host.Get(e.Clip, "width")))) / 2;
        float y = pt.Y + (e.Actor.Offset + OffsetY);
        y += pt.Shift;
        float x = pt.X - e.HalfWidth;
        if (e.Placed && x == e.X && y == e.Y) return;
        e.X = x; e.Y = y; e.Placed = true;
        if (e.Sign != null) { e.Sign.Place(x, y); return; }
        Host.Set(e.Clip, "x", (double)x);
        Host.Set(e.Clip, "y", (double)y);
    }
}
