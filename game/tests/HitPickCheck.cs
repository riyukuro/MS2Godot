using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/hit_picks.tscn) of every sequence StateHit picks, for the own player (PlayerHit.cs) and
/// another player (RemotePcHit.cs) on the male and female bodies:
/// - vfunc_4 (@0x1417ca370, statehit.cpp:86-110): Jump_FlyDamg_A for a lifting hit, else the HIT action, vfunc_123(0x35),
///   whose name PCActionList::RandomIndex draws as rand() % count (actioncontainer.cpp:146) from pcactiondata.xml group 0;
///   the data's animation replaces either when the body has it; a name the body lacks leaves no sequence, and vfunc_9
///   (:148-152) then goes on to StateIdle. Each draw of the list is walked.
/// - PlayAnimation (CAnimationManager @0x14099e1a0, animationmanager.cpp:248-265) plays the weapon prefix + the name when
///   the body has it, else the name: the other player is walked without a prefix and with each actionprefix of
///   weaponaction.xml (SetWeaponPrefix; the own player's held weapon rig): the HIT action's names, the data's animation,
///   the fly sequence and Damg_C alike.
/// - the data animations the skills carry (SkillDamage pushAnimation, every skill's levels, motions and attacks), each with
///   every prefix.
/// - the ends: EndOfSequence (@0x1417caaf0, :155-175) plays the fly sequence again from its start until the end time;
///   vfunc_3 (@0x1417ca8a0, :116-130) at the end time plays Damg_C with down (its end then goes on to StateIdle), else
///   StateIdle.
/// - a dead PC takes no hit (PC::vfunc_124, pc.cpp:1199).
/// Prints the count of each kind. Quits with 0 when all hold, else 1.
/// </summary>
public partial class HitPickCheck : Node3D
{
    const float Dt = 1f / 60f;
    const string NoSuchSequence = "NoSuchSequence";
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    readonly SortedDictionary<string, int> counts = new(StringComparer.Ordinal);
    readonly List<Subject> subjects = new();
    readonly List<RemotePc> remotes = new();
    PackSet packs;
    string[] hitNames;
    List<string> prefixes;
    List<string> pushAnimations;
    int frame;

    /// <summary>The HIT action's names (pcactiondata.xml group 0, the PC's group), the list vfunc_123(0x35) draws from.</summary>
    public static string[] HitNames(PackSet packs)
    {
        var x = PackXml.Parse(packs.Read("Xml", "table/pcactiondata.xml"));
        var v = x.Root?.Elements("group").FirstOrDefault(g => (string)g.Attribute("groupID") == "0")?
            .Elements("v").FirstOrDefault(e => (string)e.Attribute("type") == "HIT");
        return ((string)v?.Attribute("names") ?? "").Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
    }

    /// <summary>A player the walk drives: the own Player or a RemotePc.</summary>
    sealed class Subject
    {
        public string Who;
        public ActionAnims Anims;
        public AnimationPlayer Anim;
        public Action<StateHitData, bool> Enter;
        public Func<bool> InHit;
        public Func<string> Seq;
        public Action<Func<int>> Draw;
        public Action<float> Tick;
        public Action<bool> Dead;
        public Action Idle;
        public Action<string> Prefix;
        public string Expected(string name, string prefix)
        {
            var anims = Anims;
            string seq = Ms2.Ui.SequenceResolve.Resolve(name, prefix?.ToLowerInvariant(), n => anims.Sequence(n, false) != null);
            return seq != null ? anims.Sequence(seq, false) : "";
        }
    }

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        AddChild(floor);
        hitNames = HitNames(packs);
        pushAnimations = PushAnimations(Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).SkillDamage);
        prefixes = WeaponPrefixes(packs);
        var step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int gender = 0; gender < 2; gender++)
        {
            string dir = gender == 0 ? "male" : "female";
            subjects.Add(Remote(builder, dir, gender, gender * 400f - 600f));
            subjects.Add(Own(builder, dir, gender, gender * 400f + 200f, step));
        }
    }

    /// <summary>The pushAnimation values of every skill's attacks, each once (HitReaction: StateHitData.Animation).</summary>
    static List<string> PushAnimations(SkillDamageTable table)
    {
        var seen = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (uint id in table.SkillIds)
            for (int level = 0; level < 256; level++)
            {
                if (!table.HasLevel((int)id, level)) { if (level > 1) break; continue; }
                for (int m = 0; m < 32; m++)
                    for (int a = 0; table.Get((int)id, level, m, a) is { } d; a++)
                        if (!string.IsNullOrEmpty(d.PushAnimation)) seen.Add(d.PushAnimation);
            }
        return seen.ToList();
    }

    /// <summary>The actionprefix values of weaponaction.xml (CWeaponAction m_strPrefix), each once.</summary>
    static List<string> WeaponPrefixes(PackSet packs)
    {
        string path = packs.Exists("Xml", "table/weaponaction.xml") ? "table/weaponaction.xml" : "table/weaponAction.xml";
        var x = PackXml.Parse(packs.Read("Xml", path));
        return x.Root?.Elements("weapon").Select(w => (string)w.Attribute("actionprefix") ?? "").Where(p => p.Length > 0)
            .Distinct(StringComparer.Ordinal).ToList() ?? new List<string>();
    }

    (Node3D visual, AnimationPlayer anim, ActionAnims anims) Body(ModelBuilder builder, string dir, int gender)
    {
        var md = builder.LoadModel($"{dir}/{(gender == 0 ? "m_body.nif" : "f_body.nif")}");
        var visual = builder.Build(md, gender == 0 ? "Male" : "Female");
        var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        return (visual, anim, ActionAnims.Load(packs, builder, md, anim, dir));
    }

    Subject Remote(ModelBuilder builder, string dir, int gender, float x)
    {
        var (visual, anim, anims) = Body(builder, dir, gender);
        var pc = RemotePc.Create("Pc" + dir, visual, anim, anims, MoveConfig.SceneGravity, new Vector3(x, 0, 0), 0, faceGrids);
        AddChild(pc.Body);
        remotes.Add(pc);
        return new Subject
        {
            Who = $"other {dir}", Anims = anims, Anim = anim,
            Enter = (d, f) => pc.EnterHit(d, f),
            InHit = () => pc.States.Cur == RemotePcStates.StateHit,
            Seq = () => pc.HitAnim,
            Draw = d => pc.HitDraw = d,
            Tick = dt => { pc.Tick(dt); anim.Advance(dt); },
            Dead = d => pc.States.SetDead(d),
            Idle = () => pc.ReactIdle(),
            Prefix = p => pc.SetWeaponPrefix(p),
        };
    }

    Subject Own(ModelBuilder builder, string dir, int gender, float x, MethodInfo step)
    {
        var (visual, anim, anims) = Body(builder, dir, gender);
        var pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = anims;
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.Live = true;
        pc.BoundsMin = new Vector3(-2000, -2000, -1000);
        pc.BoundsMax = new Vector3(2000, 2000, 1000);
        pc.GlobalPosition = new Vector3(x, 5, 0);
        return new Subject
        {
            Who = $"own {dir}", Anims = anims, Anim = anim,
            Enter = (d, f) => pc.EnterHit(d, f),
            InHit = () => pc.State == Player.MoveState.Hit,
            Seq = () => pc.HitAnim,
            Draw = d => pc.HitDraw = d,
            Tick = dt => { step.Invoke(pc, new object[] { (double)dt }); anim.Advance(dt); },
            Dead = d => pc.DeadFlag = d,
            Idle = () => pc.ReactIdle(),
            // Player.WeaponPrefix: the weapon action's prefix while the rig holds the weapons (PC::vfunc_60): a right hand
            // weapon in battle stance, which StateHit keeps in the hands (State::vfunc_15)
            Prefix = p =>
            {
                pc.SetWeapons(p.Length == 0 ? null : new EquipApplier.WeaponRig(Array.Empty<EquipApplier.WeaponBinding>(), null,
                    new WeaponAction(1, 0, 0, p), 1, 0, null));
                pc.SetBattleStance(p.Length > 0);
            },
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        frame++;
        if (frame == 3) foreach (var pc in remotes) pc.Spawn();
        if (frame != 10) return;
        try
        {
            if (hitNames.Length < 2) fails.Add($"the HIT action lists {hitNames.Length} names: {string.Join(",", hitNames)}");
            foreach (var s in subjects)
            {
                foreach (var prefix in prefixes.Prepend(""))
                {
                    s.Prefix(prefix);
                    Picks(s, prefix);
                    Ends(s, prefix);
                }
                s.Prefix("");
                Dead(s);
            }
        }
        catch (Exception e) { fails.Add($"{e.GetType().Name}: {e.Message}"); }
        GD.Print($"hit picks: HIT names {string.Join(",", hitNames)}; prefixes {prefixes.Count}; skill animations "
            + $"{string.Join(",", pushAnimations)}; "
            + string.Join(", ", counts.Select(kv => $"{kv.Key} {kv.Value}")));
        bool ok = fails.Count == 0;
        GD.Print($"hit picks: {(ok ? "ok" : $"FAIL {fails.Count}\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(ok ? 0 : 1);
    }

    void Count(string kind) => counts[kind] = counts.GetValueOrDefault(kind) + 1;

    /// <summary>One hit from idle: the state and the sequence it plays.</summary>
    void Pick(Subject s, string kind, string prefix, StateHitData data, int draw, string want)
    {
        s.Idle();
        s.Draw(() => draw);
        s.Enter(data, true);
        Count(kind);
        string got = s.Seq();
        if (!s.InHit() || got != want)
            fails.Add($"{s.Who} '{prefix}' {kind}: in hit {s.InHit()}, plays '{got}', not '{want}'");
        if (want.Length == 0)
        {
            // vfunc_9: no sequence goes on to StateIdle
            s.Tick(Dt);
            Count("no sequence -> idle");
            if (s.InHit()) fails.Add($"{s.Who} '{prefix}' {kind}: no sequence, still in StateHit a frame later");
        }
    }

    void Picks(Subject s, string prefix)
    {
        string fly = s.Expected(StateHitTimeline.FlySequence, prefix);
        if (fly.Length == 0) fails.Add($"{s.Who}: no {StateHitTimeline.FlySequence}");
        for (int i = 0; i < hitNames.Length; i++)
        {
            string hit = s.Expected(hitNames[i], prefix);
            if (hit.Length == 0) fails.Add($"{s.Who} '{prefix}': the body lacks HIT name {hitNames[i]}");
            // every draw r gives the name r % count: r = i and r = i + count both land on it
            Pick(s, $"hit draw {hitNames[i]}", prefix, new StateHitData { SpeedRate = 1f, Duration = 0.5f }, i, hit);
            Pick(s, $"hit draw {hitNames[i]}", prefix, new StateHitData { SpeedRate = 1f, Duration = 0.5f }, i + hitNames.Length, hit);
            // the data's animation the body lacks leaves the drawn name
            Pick(s, "data animation missing", prefix, new StateHitData { SpeedRate = 1f, Duration = 0.5f, Animation = NoSuchSequence }, i, hit);
        }
        Pick(s, "lift", prefix, new StateHitData { SpeedRate = 1f, Duration = 0.5f, UpDistance = 100f }, 0, fly);
        Pick(s, "lift, data animation missing", prefix,
            new StateHitData { SpeedRate = 1f, Duration = 0.5f, UpDistance = 100f, Animation = NoSuchSequence }, 0, fly);
        // the data's animation the body has replaces the hit action and the fly sequence
        string last = hitNames[^1];
        Pick(s, "data animation", prefix, new StateHitData { SpeedRate = 1f, Duration = 0.5f, Animation = StateHitTimeline.FlySequence }, 0, fly);
        Pick(s, "lift, data animation", prefix,
            new StateHitData { SpeedRate = 1f, Duration = 0.5f, UpDistance = 100f, Animation = last }, 0, s.Expected(last, prefix));
        // the skills' own data animations: the body's sequence (with the prefix when it has one), else the drawn name
        string first = s.Expected(hitNames[0], prefix);
        foreach (var push in pushAnimations)
        {
            string want = s.Expected(push, prefix);
            Pick(s, want.Length > 0 ? "skill data animation" : "skill data animation the body lacks", prefix,
                new StateHitData { SpeedRate = 1f, Duration = 0.5f, Animation = push }, 0, want.Length > 0 ? want : first);
        }
        s.Idle();
    }

    /// <summary>Runs the PC until <paramref name="done"/> or <paramref name="seconds"/> pass; returns the time taken.</summary>
    float Run(Subject s, float seconds, Func<bool> done)
    {
        float t = 0;
        while (t < seconds && !done()) { s.Tick(Dt); t += Dt; }
        return t;
    }

    void Ends(Subject s, string prefix)
    {
        string down = s.Expected(StateHitTimeline.DownSequence, prefix);
        string hit = s.Expected(hitNames[0], prefix);

        // down: the hit action, then Damg_C at the end time, then StateIdle at its end
        s.Idle();
        s.Draw(() => 0);
        s.Enter(new StateHitData { SpeedRate = 1f, Duration = 0.2f, Down = 1 }, true);
        bool sawDown = false;
        Run(s, 6f, () => { if (s.InHit() && down.Length > 0 && s.Seq() == down) sawDown = true; return !s.InHit(); });
        Count("down end");
        if (down.Length == 0) fails.Add($"{s.Who}: no {StateHitTimeline.DownSequence}");
        else if (!sawDown || s.InHit()) fails.Add($"{s.Who} '{prefix}' down: Damg_C seen {sawDown}, in hit {s.InHit()} after 6 s");

        // no down: the hit action's end goes on to StateIdle without Damg_C
        s.Idle();
        s.Enter(new StateHitData { SpeedRate = 1f, Duration = 0.2f }, true);
        string other = null;
        float took = Run(s, 6f, () => { if (s.InHit() && s.Seq() != hit) other ??= s.Seq(); return !s.InHit(); });
        Count("no down end");
        if (other != null || s.InHit())
            fails.Add($"{s.Who} '{prefix}' no down: plays '{other}' after '{hit}', in hit {s.InHit()} after {took:0.00} s");

        // the fly sequence plays again from its start until the end time
        string fly = s.Expected(StateHitTimeline.FlySequence, prefix);
        var clip = fly.Length > 0 ? s.Anim.GetAnimation(fly) : null;
        if (clip == null) { fails.Add($"{s.Who}: no fly clip"); return; }
        float len = (float)clip.Length;
        s.Idle();
        s.Enter(new StateHitData { SpeedRate = 1f, Duration = len * 3f + 0.5f, UpDistance = 100f }, true);
        double prev = -1;
        bool replayed = false;
        Run(s, len * 2f, () =>
        {
            if (!s.InHit() || s.Seq() != fly) return true;
            double pos = s.Anim.CurrentAnimationPosition;
            if (prev > 0 && pos < prev - 0.01) replayed = true;
            prev = pos;
            return replayed;
        });
        Count("fly end replays");
        if (!replayed || !s.InHit() || s.Seq() != fly)
            fails.Add($"{s.Who} '{prefix}' fly end: replayed {replayed}, in hit {s.InHit()}, plays '{s.Seq()}' ({len:0.00} s clip)");
        s.Idle();
    }

    void Dead(Subject s)
    {
        s.Idle();
        s.Dead(true);
        s.Enter(new StateHitData { SpeedRate = 1f, Duration = 0.5f }, true);
        Count("dead takes no hit");
        if (s.InHit()) fails.Add($"{s.Who}: a dead PC took a hit");
        s.Dead(false);
        s.Idle();
    }
}
