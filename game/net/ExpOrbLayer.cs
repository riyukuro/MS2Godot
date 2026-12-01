using Godot;
using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// The exp orbs of a live field (CGetExp, getexp.cpp): an npc's death sequence ends with its exp (<see cref="Add"/>), and
/// CH/Common/Eff_Exp.xml (the commonResource EFFECT_GET_EXP) flies from the npc to the player's dummy along <see cref="ExpOrbs"/>' curve.
/// On arrival the orb's effect stops at once, EFFECT_GET_EXP_END plays once on the player and the player's colour boost starts
/// (CExpEffectInfo::Finish, @0x141273680). One node per orb comes from a pool and moves each frame without allocating.
/// The orb is a visual only: nothing here grants exp.
/// </summary>
public sealed partial class ExpOrbLayer : Node3D
{
    sealed class OrbVisual
    {
        public Node3D Node;
        public int Effect;
    }

    readonly ExpOrbs orbs;
    readonly ExpOrbConstants constants;
    readonly Stack<Node3D> spare = new();
    readonly Ms2.Ui.Skills.ColorBoost boost = new();
    readonly List<ShaderMaterial> boostMaterials = new();
    float clock;
    bool gather;

    /// <summary>The orb's effect path (commonResource EFFECT_GET_EXP); empty when the data has none (no orb is shown).</summary>
    public Func<string> EffectPath = () => "";
    /// <summary>The kept effect on a node (FUN_1411a49c0 with the npc as the actor): the path, the node and the npc's object kind; its id, 0 when it did not spawn.</summary>
    public Func<string, Node3D, int, int> SpawnEffect = (_, _, _) => 0;
    /// <summary>CEffectService::FUN_1411a6060: a kept effect stopped at once.</summary>
    public Action<int> StopEffect = _ => { };
    /// <summary>WorldService::FUN_141bd19d0: an object's kind (5 an npc, 6 a boss).</summary>
    public Func<int, int> ObjectKind = _ => 0;
    /// <summary>The player's GetExpTargetPCDummyName point in client coordinates (CExpEffectInfo::GetTargetPos); null without a local player.</summary>
    public Func<System.Numerics.Vector3?> Target = () => null;
    /// <summary>GameObject::GetScale of the player.</summary>
    public Func<float> PlayerScale = () => 1f;
    /// <summary>The arrival's EFFECT_GET_EXP_END on the player (InsertEffect, owner kind 1).</summary>
    public Action PlayEnd = () => { };
    /// <summary>The player's models the colour boost writes to (the player's own and the ridee's); either may be null.</summary>
    public Func<Node3D> PlayerVisual = () => null, MountVisual = () => null;

    /// <summary>The orbs on their way (for the checks).</summary>
    public IReadOnlyList<ExpOrb> Live => orbs.Live;
    /// <summary>The player's colour-boost scale the arrivals set (1 without one running).</summary>
    public float BoostScale => boost.Scale;
    /// <summary>Orbs started and arrived over the layer's life (for the checks).</summary>
    public int Started { get; private set; }
    public int Arrivals { get; private set; }
    /// <summary>Orbs whose effect spawned, and the end effects that spawned on the player (for the checks).</summary>
    public int EffectsSpawned { get; private set; }
    public int EndEffectsSpawned { get; set; }

    public ExpOrbLayer(ExpOrbConstants constants)
    {
        this.constants = constants;
        orbs = new ExpOrbs(constants);
        orbs.Started = OnStarted;
        orbs.Arrived = OnArrived;
        Name = "ExpOrbs";
        SetProcess(false);
    }

    /// <summary>MyPC::FUN_1415294f0's CGetExp::AddEffect(objectId, exp): the orb of the npc that died at <paramref name="source"/> (client
    /// coordinates); none for exp 0, without a player or without the effect.</summary>
    public bool Add(int npcObjectId, long exp, System.Numerics.Vector3 source)
    {
        if (exp <= 0 || npcObjectId == 0 || Target() is not { } target || string.IsNullOrEmpty(EffectPath())) return false;
        var orb = orbs.AddEffect(npcObjectId, exp, source, target);
        if (orb == null) return false;
        SetProcess(true);
        return true;
    }

    static Vector3 G(System.Numerics.Vector3 p) => new(p.X, p.Z, -p.Y);

    /// <summary>
    /// CExpEffectInfo::SetPosition (@0x141273590) and UpdateOrientation's SetRotate (getexp.cpp:195-219, @0x1412728f0): the node takes the orb's point and
    /// the matrix whose columns are the orb's axes, so the effect's parts (the ball and its swoosh trail between two of its nodes) face
    /// the flight. Client columns (c0, c1, c2) are the godot basis (G(c0), G(c2), G(-c1)). An orb with no flight direction (the npc
    /// on the dummy) has zero axes in the client too; its node keeps the identity there, as a zero basis cannot be inverted here.
    /// </summary>
    static void Place(Node3D node, ExpOrb orb)
    {
        var basis = orb.Axis0 == System.Numerics.Vector3.Zero ? Basis.Identity : new Basis(G(orb.Axis0), G(orb.Axis2), G(-orb.Axis1));
        node.Transform = new Transform3D(basis, G(orb.Position));
    }

    void OnStarted(ExpOrb orb)
    {
        Started++;
        var node = spare.Count > 0 ? spare.Pop() : new Node3D { Name = "ExpOrb" };
        if (node.GetParent() == null) AddChild(node);
        Place(node, orb);
        node.Visible = true;
        int kind = ObjectKind(orb.ObjectId);
        int effect = SpawnEffect(EffectPath(), node, kind == 0 ? 5 : kind);
        if (effect > 0) EffectsSpawned++;
        orb.Tag = new OrbVisual { Node = node, Effect = effect };
    }

    void OnArrived(ExpOrb orb)
    {
        Arrivals++;
        if (orb.Tag is OrbVisual v)
        {
            ReleaseVisual(v);
            orb.Tag = null;
        }
        // Finish: the colour boost on the player (and the ridee), then the end effect on the player
        boost.Add(clock, constants.BoostScale, constants.BoostDuration, constants.BoostAccumRatio);
        gather = true;
        PlayEnd();
    }

    void ReleaseVisual(OrbVisual v)
    {
        if (v.Effect > 0) StopEffect(v.Effect);
        if (v.Node != null && IsInstanceValid(v.Node)) { v.Node.Visible = false; spare.Push(v.Node); }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        clock += dt;
        if (orbs.Live.Count > 0 && Target() is { } target)
        {
            orbs.Update(dt, target, PlayerScale());
            for (int i = 0; i < orbs.Live.Count; i++)
            {
                var orb = orbs.Live[i];
                if (orb.State == 0 && orb.Tag is OrbVisual v) Place(v.Node, orb);
            }
        }
        // PCBase::vfunc_53 (pcbase.cpp:3733): UpdateBoosts, which writes the scale only when it changed
        if (boost.Count > 0 && boost.Update(clock)) WriteBoost();
        if (orbs.Live.Count == 0 && boost.Count == 0) SetProcess(false);
    }

    void WriteBoost()
    {
        if (gather)
        {
            gather = false;
            boostMaterials.Clear();
            if (PlayerVisual() is { } p && IsInstanceValid(p)) NpcLayer.GatherBoostMaterials(p, boostMaterials);
            if (MountVisual() is { } m && IsInstanceValid(m)) NpcLayer.GatherBoostMaterials(m, boostMaterials);
        }
        foreach (var m in boostMaterials) m.SetShaderParameter(ShaderParam.ColorBoost, boost.Scale);
    }

    public override void _ExitTree()
    {
        // the field is freed: the orbs' effects go with it
        for (int i = 0; i < orbs.Live.Count; i++)
            if (orbs.Live[i].Tag is OrbVisual v && v.Effect > 0) StopEffect(v.Effect);
    }
}
