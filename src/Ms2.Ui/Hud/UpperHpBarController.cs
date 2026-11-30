using System.Globalization;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIUpperHpBar (ms2/client/ms2/uiupperhpbar.cpp, "UpperHpBar"), the C++ side of uiupperhpbar: the target HP bar at the
/// top of the screen. Four entities (accumulated damage, boss, elite, normal), each a clip the movie's createHpBar makes
/// on first use and fed through setHP / update / destroyEntity; the movie tweens, times out and hides them.
/// </summary>
public sealed class UpperHpBarController : UiController
{
    public override string Movie => "uiupperhpbar";
    protected override string EntityMethod => "createHpBar";
    protected override bool IsDialog => false;          // a UIHeadUpDisplay
    public override int LoadLayer => CommonDepth.UpperHpBar;   // m_2c = 18 (uiupperhpbar.cpp:249)
    /// <summary>m_58 = 0 in the UIUpperHpBar ctor (uiupperhpbar.cpp:249): hidden at load (vfunc_8(m_58)).</summary>
    public override bool VisibleOnLoad => false;

    /// <summary>What the bar reads from an actor (PCBase / CNpc / PC).</summary>
    public sealed class Actor
    {
        public int ObjectId;
        public bool IsNpc, IsPc, Dead;
        /// <summary>CNpcData GetClass (4/6 boss slot, 3/7 elite slot) and property tags 4 (boss: no timer) and 5 (accumulated damage).</summary>
        public int NpcClass;
        public bool Tag4, Tag5;
        /// <summary>CNpcData::IsBoss (npcdata.cpp:819: not friendly, class 3 or more), MyPC::vfunc_112's attacker check, and
        /// the row's corpseHitAble (CNpc::vfunc_112 drops a hit on such a corpse).</summary>
        public bool IsBoss, CorpseHitAble;
        /// <summary>Stat 4 (HP): FUN_141670a00 the current, FUN_141670a60 the total max, FUN_141670a30 the base max.</summary>
        public long Hp, MaxHp, BaseMaxHp;
        /// <summary>CNpc FUN_141095270: the damage accumulated on an accumulated-damage npc.</summary>
        public long AccumDamage;
        /// <summary>vfunc_77 the name, vfunc_79 the level (0 for an npc with property tag 3, CNpc::vfunc_79); the type text
        /// (FUN_141b4d710, uiupperhpbar.cpp:412) is string table 6 by <see cref="SubJob"/> for a PC, 17 by <see cref="Race"/> for an npc.</summary>
        public string Name = "";
        public int Level, SubJob, NpcId, Race;
        /// <summary>CNpc IsClass4Or6 &amp;&amp; vfunc_65 (the m_delayHide case of UpdateHp). vfunc_65 reads PCBase m_unk_160
        /// (pcbase.cpp:1284), the battle emotion; the field sets it from the npc's stance events.</summary>
        public bool DelayHide;

        /// <summary>The npc's row as the bar reads it (CNpcData through CNpc): class, property tags 4 and 5, IsBoss,
        /// corpseHitAble, the name (CNpc::vfunc_77, unit_14108e1e0_npcactorandvibrate.cpp:821: GetName when no m_strW918 is
        /// set), the level (vfunc_79, 0 with tag 3) and the race. STILL-OPEN: m_strW918's writer is not recovered, so an npc
        /// given its own name shows the row's.</summary>
        public void FromRow(Ms2.Formats.World.NpcRow row)
        {
            IsNpc = true; IsPc = false; NpcId = row.Id; NpcClass = row.Class;
            Tag4 = row.AlwaysDisplayUpperHpBar; Tag5 = row.HasDamagedHpBarTag; IsBoss = row.IsBoss; CorpseHitAble = row.CorpseHitAble;
            Name = row.Name ?? ""; Level = row.HpBarLevel; Race = row.Race;
        }
    }

    /// <summary>The field's actors as the bar reads them, by object id: filled by the field (<see cref="Track"/>) from the
    /// add packet and its stat, hit and death events, dropped when the actor leaves (<see cref="Untrack"/>).</summary>
    readonly Dictionary<int, Actor> actors = new();

    /// <summary>WorldService::FindObjectById: the tracked actors unless a test hands its own.</summary>
    public Func<int, Actor> FindActor;

    public UpperHpBarController() => FindActor = id => actors.TryGetValue(id, out var a) ? a : null;

    /// <summary>The tracked actor of the object id, made on first use (the field fills its fields).</summary>
    public Actor Track(int objectId)
    {
        if (!actors.TryGetValue(objectId, out var a)) actors[objectId] = a = new Actor { ObjectId = objectId };
        return a;
    }

    /// <summary>The tracked actor of the object id, or null.</summary>
    public Actor Tracked(int objectId) => actors.TryGetValue(objectId, out var a) ? a : null;

    /// <summary>The actor left the field (the entity event's slot 2, <see cref="Remove"/>), then it is no longer found.</summary>
    public void Untrack(int objectId)
    {
        if (!actors.Remove(objectId, out var a)) return;
        Remove(a);
    }

    /// <summary>The field changed: every tracked actor leaves, each as <see cref="Untrack"/>.</summary>
    public void UntrackAll()
    {
        foreach (var a in actors.Values) Remove(a);
        actors.Clear();
    }

    /// <summary>
    /// A damage record's hit on <paramref name="targetId"/> by <paramref name="attackerId"/> (vfunc_112 of the target):
    /// <list type="bullet">
    /// <item>the own PC (MyPC::vfunc_112, mypc.cpp:4914-4933): the attacker npc, when it is a boss and alive, with its own id;</item>
    /// <item>an npc (CNpc::vfunc_112, unit_14108e1e0_npcactorandvibrate.cpp:777-782): nothing on a dead corpse-hittable npc, else</item>
    /// <item>any other actor (PCBase::vfunc_112, pcbase.cpp:2867-2884): the bar's Hit with the attacker id.</item>
    /// </list>
    /// </summary>
    public void Damaged(int targetId, int attackerId, int selfId)
    {
        if (targetId == selfId)
        {
            if (FindActor(attackerId) is { IsNpc: true, IsBoss: true, Dead: false } boss) Hit(boss, attackerId);
            return;
        }
        if (FindActor(targetId) is not { } a) return;
        if (a.IsNpc && a.Dead && a.CorpseHitAble) return;
        Hit(a, attackerId);
    }

    /// <summary>CNpc spawn (unit_14108e1e0_npcactorandvibrate.cpp:578-580): a living npc with property tag 4 brings its bar up
    /// as a hit by <see cref="LocalTargetId"/>.</summary>
    public void Spawned(int objectId)
    {
        if (FindActor(objectId) is { IsNpc: true, Tag4: true, Dead: false } a) Hit(a, LocalTargetId);
    }
    /// <summary>g_upperTargetId: the attacker id a hit must come from to bring a new target up.</summary>
    public int LocalTargetId;
    /// <summary>CUIService IsDialogOpen(0x4e96) || IsDialogOpen(0x4ec4): no target bar while either is open.</summary>
    public Func<bool> BlockingDialogOpen = () => false;
    /// <summary>CGameOption status m_hp: the HP number on the bar.</summary>
    public bool DisplayHpValue = true;
    /// <summary>FUN_1401aa6a0(npcId) (uiupperhpbar.cpp:80,85): the text the accumulated-damage tag formats, the npc's
    /// "title name" (<see cref="GameTables.NpcNameWithTitle"/>) unless a test hands its own.</summary>
    public Func<int, string> AccumTagName;

    /// <summary>UpperHpBarEntity (uiupperhpbar.cpp:85-200).</summary>
    sealed class Entity
    {
        public string Name; public int Kind;
        public int Id; public long Hp;
        public bool Visible;
        public object Clip;
    }

    // the constructor (:203): FUN_141b4c4c0 per slot, by kind
    readonly Entity[] entities =
    {
        new() { Name = "m_accumDamage", Kind = 0 }, new() { Name = "m_boss", Kind = 1 },
        new() { Name = "m_elite", Kind = 2 }, new() { Name = "m_normal", Kind = 3 },
    };
    Entity current;            // m_current

    /// <summary>OnLoadComplete (:209): initData({displayHpValue}), no current entity. The buff filter (FUN_141b4ceb0) has no buffs here.</summary>
    public override void OnLoadComplete()
    {
        Host.Invoke("initData", Host.Obj(("displayHpValue", DisplayHpValue)));
        current = null;
    }

    /// <summary>vfunc_43 (:269): the root aligned top centre (vfunc_2(1, 0, 0)) and shown through vfunc_4, the display
    /// flag only (no AS3 show event).</summary>
    public override void Layout(double stageW, double stageH)
    {
        Host.Align(Host.Entity, 1, 0, 0);
        Host.SetDisplayVisible(Host.Entity, true);
    }

    /// <summary>GetEntity (:322): accumulated damage (tag 5), boss class 4/6 or a PC, elite class 3/7, else normal.</summary>
    Entity EntityOf(Actor a)
    {
        if (a.IsNpc)
        {
            if (a.Tag5) return entities[0];
            return a.NpcClass switch { 4 or 6 => entities[1], 3 or 7 => entities[2], _ => entities[3] };
        }
        return a.IsPc ? entities[1] : entities[3];
    }

    /// <summary>FUN_141b4d710 (uiupperhpbar.cpp:412): a PC's job name (string table 6 by sub job), an npc's race name
    /// (table 17 by race), else empty.</summary>
    string TypeText(Actor a) =>
        a.IsPc ? Model.Tables.JobNameOrEmpty(a.SubJob) : a.IsNpc ? Model.Tables.RaceName(a.Race) ?? "" : "";

    static string IdText(int id) => id.ToString(CultureInfo.InvariantCulture);   // FUN_141b4d690

    /// <summary>
    /// GetHpBarValues (:47): max and current HP (0 when dead) with the current as plain digits; for the accumulated-damage
    /// slot a tag-5 npc shows the damage past one bar (or what is left of the first) and its stage.
    /// </summary>
    (int Stage, long Cur, long Max, string HpText, string Shield) Values(Actor a, bool accum)
    {
        // the same values as CurOf; the texts are made only here, when the bar is set or its HP changed
        long max = a.MaxHp, cur = a.Dead ? 0 : a.Hp;
        string hp = IdText64(cur), shield = "";
        int stage = 0;
        if (accum && a.IsNpc && a.Tag5)
        {
            long total = a.AccumDamage, unit = a.BaseMaxHp;
            stage = unit == 0 ? 0 : (int)(total / unit + 1);
            if (total > unit)
            {
                long over = total - unit;
                cur = unit == 0 ? 0 : over % unit;
                hp = IdText64(over);
                shield = Format("s_upper_hp_bar_accum_damage", AccumTag(a.NpcId));
            }
            else
            {
                cur = unit - total;
                hp = IdText64(cur);
                shield = Format("s_upper_hp_bar_accum_damage_shield", AccumTag(a.NpcId));
            }
            max = cur;
        }
        return (stage, cur, max, hp, shield);
    }

    /// <summary>GetHpBarValues' current value alone (no text), what UpdateHp compares with the slot's m_hp.</summary>
    static long CurOf(Actor a, bool accum)
    {
        long cur = a.Dead ? 0 : a.Hp;
        if (accum && a.IsNpc && a.Tag5)
        {
            long total = a.AccumDamage, unit = a.BaseMaxHp;
            cur = total > unit ? (unit == 0 ? 0 : (total - unit) % unit) : unit - total;
        }
        return cur;
    }

    // m_delayHide is set every frame while the HP holds (UpdateHp :191): the movie clears it itself on each disappear tick
    // (UpperHPBarEntity.onDisappear: if m_delayHide, restart the timer and clear it), so a once-per-change set would let the
    // bar hide one tick later. The set goes through a cached name and the state Guard: no label string, no closure.
    static readonly Ms2.Avm2.Name DelayHideName = Ms2.Avm2.Name.Public("m_delayHide");

    void SetDelayHide(object clip) =>
        Host.RT.Guard("set", "m_delayHide", (Host.RT, clip), static s => s.RT.SetProperty(s.clip, DelayHideName, Ms2.Avm2.Rt.True));

    string AccumTag(int npcId) => AccumTagName != null ? AccumTagName(npcId) : Model.Tables.NpcNameWithTitle(npcId);

    static string IdText64(long v) => v.ToString(CultureInfo.InvariantCulture);
    string Format(string key, string arg) => (Model.Tables.Common(key) ?? "").Replace("{0}", arg);

    /// <summary>
    /// FUN_141b4c510 (:229): a hit on an actor. Nothing while dialog 0x4e96 or 0x4ec4 is open; a new target comes up only
    /// for a hit by <see cref="LocalTargetId"/>, else only the shown target is refreshed. The slot's clip is made by
    /// createHpBar on first use, then setHP gets the values (no timer for a tag-4 boss).
    /// </summary>
    public void Hit(Actor a, int attackerId)
    {
        if (Host?.Entity == null || a == null) return;
        if (BlockingDialogOpen()) return;
        var e = EntityOf(a);
        if (!(attackerId == LocalTargetId || (e.Visible && e.Id == a.ObjectId))) return;     // FUN_141b4d630
        if (!TryShowEntity(e)) return;
        if (e.Clip == null)
        {
            e.Clip = Host.Invoke(Host.Entity, "createHpBar", (object)e.Name);
            if (e.Clip is Ms2.Avm2.AsObject clip)
            {
                // SetClip (:92): the clip's visibility and its show / hide events
                e.Visible = Host.Get(clip, "visible") is bool v && v;
                Func<object[], object> onShow = _ => { e.Visible = true; return null; };
                Func<object[], object> onHide = _ => { e.Visible = false; return null; };
                Host.Invoke(clip, "addEventListener", "show", onShow, false, 0, false);
                Host.Invoke(clip, "addEventListener", "hide", onHide, false, 0, false);
            }
        }
        var (stage, cur, max, hp, shield) = Values(a, e.Kind == 0);
        bool timer = !(a.IsNpc && a.Tag4);
        var args = Host.Obj(("id", IdText(a.ObjectId)), ("prev", (double)max), ("cur", (double)cur), ("max", (double)a.BaseMaxHp),
            ("strName", a.Name), ("strType", TypeText(a)), ("level", a.Level), ("timer", timer), ("isShowTag", a.IsNpc),
            ("tagName", shield), ("jobCode", (uint)(a.IsPc ? a.SubJob : 0)), ("step", stage), ("hpText", hp));
        e.Id = a.ObjectId;
        e.Hp = cur;
        if (e.Clip != null) Host.Invoke(e.Clip, "setHP", args);
        current = e;
    }

    /// <summary>TryShowEntity (:333): a shown tag-4 boss keeps the bar; a normal target does not replace a shown boss or
    /// elite; else every slot hides and the target's shows.</summary>
    bool TryShowEntity(Entity target)
    {
        if (current != null && current.Visible && FindActor(current.Id) is { IsNpc: true, Tag4: true }) return false;
        if (target.Kind == 3)
        {
            if (entities[1].Visible && FindActor(entities[1].Id) is { IsNpc: true }) return false;
            if (entities[0].Visible && FindActor(entities[0].Id) is { IsNpc: true }) return false;
            if (entities[2].Visible) return false;
        }
        foreach (var e in entities) SetVisible(e, false);           // HideAllEntities
        SetVisible(target, true);
        return true;
    }

    /// <summary>UpperHpBarEntity::SetVisible (:213): the clip's display flag only (SetDisplayInfo). The entity's AS3
    /// visible setter would send its hide event, whose onClose clears the shown target id, so the next setHP would take
    /// the same mob as a new target and set the bar with no tween.</summary>
    void SetVisible(Entity e, bool show)
    {
        if (e.Clip == null) return;
        if (e.Visible != show) Host.SetDisplayVisible(e.Clip, show);
        e.Visible = show;
    }

    /// <summary>vfunc_o70_2 (:221): an actor left the field; its slot's destroyEntity when it shows that actor.</summary>
    public void Remove(Actor a)
    {
        if (Host?.Entity == null || a == null) return;
        var e = EntityOf(a);
        if (e.Id != a.ObjectId) return;                            // DestroyEntity (:101)
        e.Id = 0; e.Hp = 0;
        if (e.Clip != null) Host.Invoke(e.Clip, "destroyEntity", IdText(a.ObjectId));
        current = null;
    }

    /// <summary>vfunc_15 (:219) every frame: UpdateHp (:153) per shown slot, update(cur, hpText, stage, tag) when the HP changed.</summary>
    public void Process()
    {
        if (Host?.Entity == null) return;
        foreach (var e in entities)
        {
            if (e.Clip == null || e.Id == 0 || !e.Visible) continue;
            var a = FindActor(e.Id);
            if (a == null) { e.Id = 0; e.Hp = 0; continue; }
            long now = CurOf(a, e.Kind == 0);
            if (e.Hp == now)
            {
                if (a.IsNpc && now > 0 && a.DelayHide) SetDelayHide(e.Clip);
                continue;
            }
            var (stage, cur, _, hp, shield) = Values(a, e.Kind == 0);
            Host.Invoke(e.Clip, "update", (double)cur, hp, stage, shield);
            e.Hp = cur;
        }
    }

    /// <summary>FUN_141b4ce20 (:315): the HP number on every slot (the option changed).</summary>
    public void SetHpTextVisible(bool show)
    {
        foreach (var e in entities)
            if (e.Clip != null && Host.Child("m_gauge", e.Clip) is { } g && Host.Child("m_hp", g) is { } hp) Host.SetVisible(hp, show);
    }

    /// <summary>The object id of the target the bar shows (m_current), or 0.</summary>
    public int Shown => current is { Visible: true } c ? c.Id : 0;
    /// <summary>The shown entry's movie entity (UpperHPBarEntity), or null.</summary>
    public object ShownClip => current is { Visible: true } c ? c.Clip : null;
}
