using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2Godot.Look;

/// <summary>
/// The face item's emotion group on a body a view built without a <see cref="Player"/> (character select, character create,
/// the fitting doll, the UGC edit preview): the rest face shows from the start and blinks, as it does on every pc the client
/// dresses. The client puts the group on with the face item (CEquipItem::FUN_1411dd150, equipitem.cpp:472-480 ->
/// PCBase::FUN_14166f380) and ticks the face in the pc's step (PCBase::vfunc_53); without it the face mesh draws its own
/// default texture (round eyes, no liner). The node is a child of the body, so it goes with it.
/// </summary>
public sealed partial class FaceRest : Node
{
    /// <summary>The node's name under the body.</summary>
    public const string NodeName = "FaceRest";

    Node3D visual;
    ModelBuilder builder;
    PackSet packs;
    int gender;
    int faceItem = int.MinValue;       // the worn face item the emotion was made for

    /// <summary>The face emotion, null with no face part to draw on.</summary>
    public FaceEmotion Face { get; private set; }

    /// <summary>The face item's emotion group the rest face plays from (PC::vfunc_69), null with none.</summary>
    public Ms2.Formats.World.EmotionGroup Group { get; private set; }

    /// <summary>
    /// Puts the rest face on <paramref name="visual"/> (the face item <see cref="EquipApplier.FaceItem"/> returned for it) and
    /// returns the node, the one already there when the body has it.
    /// </summary>
    public static FaceRest Attach(Node3D visual, ModelBuilder builder, PackSet packs, int gender, int wornFace)
    {
        if (visual == null || packs == null) return null;
        var node = visual.GetNodeOrNull<FaceRest>(NodeName);
        if (node == null)
        {
            node = new FaceRest { Name = NodeName, visual = visual, builder = builder, packs = packs, gender = gender };
            visual.AddChild(node);
        }
        node.Dress(wornFace);
        return node;
    }

    /// <summary>The body was dressed again: a different face item has its own emotion group and mesh, so the face is made anew
    /// (the same face item keeps its state, as the client's equip of an unchanged face does nothing).</summary>
    public void Dress(int wornFace)
    {
        if (wornFace == faceItem && Face != null) return;
        faceItem = wornFace;
        visual.SetMeta(FaceTexture.FaceItemMeta, wornFace);
        long now = (long)Time.GetTicksMsec();
        var (face, group) = FaceTexture.For(visual, builder, packs, gender);
        Face = face;
        Group = group;
        Face?.SetBattle(false, now);
        Face?.SetGroup(group, now);
    }

    public override void _Process(double delta) => Face?.Tick((long)Time.GetTicksMsec());
}
