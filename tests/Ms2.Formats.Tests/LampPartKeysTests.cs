using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A traced lamp's lit parts (game/scripts/LampPartKeys.cs, FieldBuilder.PartsEmit and TraceLamps): the field build
/// reads a skinned part as its posed copy, and FieldProps draws an animated prop from the model's own mesh, so the part's kind
/// is found from both.</summary>
public class LampPartKeysTests
{
    const int HeadPart = 2;

    [Test]
    public void SkinnedTracedPartIsFoundFromTheModelsOwnMesh()
    {
        var md = new ModelData();
        md.Bones.Add(new ModelBone { Name = "root", World = Xform.Identity });
        var skinned = new ModelMesh
        {
            Name = "lens", Skinned = true,
            Positions = new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f },
            Joints = new int[12], Weights = new[] { 1f, 0, 0, 0, 1f, 0, 0, 0, 1f, 0, 0, 0 },
        };
        var rigid = new ModelMesh { Name = "pole", Positions = new[] { 0f, 0f, 0f } };
        md.Meshes.Add(skinned);
        md.Meshes.Add(rigid);
        // the field build's meshes: the skinned one posed (a copy), the rigid one as it is
        var drawn = new[] { md.Posed(skinned), rigid };
        Assert.That(drawn[0], Is.Not.SameAs(skinned));

        var lit = new List<ModelMesh>();
        for (int i = 0; i < drawn.Length; i++) LampPartKeys.Add(lit, md, i, drawn[i]);
        var parts = new Dictionary<ModelMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var m in lit) parts[m] = HeadPart;

        // FieldProps looks up md.Meshes[mi]; BuildFieldMesh looks up the drawn mesh
        Assert.That(parts.TryGetValue(md.Meshes[0], out int own) ? own : 0, Is.EqualTo(HeadPart), "skinned part, model's own mesh");
        Assert.That(parts.TryGetValue(drawn[0], out int posed) ? posed : 0, Is.EqualTo(HeadPart), "skinned part, posed copy");
        Assert.That(parts.TryGetValue(rigid, out int r) ? r : 0, Is.EqualTo(HeadPart), "rigid part");
        Assert.That(lit, Has.Count.EqualTo(3), "a rigid part is added once");
    }
}
