using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Look;
using Ms2Godot.Net;

namespace Ms2Godot.Ui.Create;

public sealed partial class CreateLook
{
    /// <summary>The root node's name in the last built body's file (the effect dummies' "Scene Root" parent).</summary>
    public string RootName { get; private set; }

    /// <summary>The preview body: the gender's body NIF with idle, dressed through EquipApplier with the skin colour.</summary>
    public (Node3D Visual, AnimationPlayer Anim) Build(ModelBuilder builder)
    {
        string dir = Gender == 0 ? "male" : "female";
        var md = builder.LoadModel($"{dir}/{(Gender == 0 ? "m_body.nif" : "f_body.nif")}");
        RootName = md.RootName;
        var visual = builder.Build(md, Gender == 0 ? "Male" : "Female");
        var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        var lib = anim.GetAnimationLibrary("");
        lib.AddAnimation("idle", ModelBuilder.BuildAnimation(builder.LoadKf($"{dir}/idle_a.kf"), md));
        try
        {
            var equip = new EquipApplier(packs, builder) { Palettes = palettes };
            var skin = Skin;
            equip.Apply(visual, md, Gender, Equips(), skin?.Primary, skin?.Secondary);
            FaceRest.Attach(visual, builder, packs, Gender, equip.FaceItem(visual));      // the face item's rest face (FUN_14166f380)
        }
        catch (Exception ex) { GD.PushWarning("create look: " + ex.Message); }
        return (visual, anim);
    }
}
