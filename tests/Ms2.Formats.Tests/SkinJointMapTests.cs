using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The bones a skinned mesh binds (<see cref="SkinJointMap"/>): only the ones its vertices are weighted to, with the joints
/// renumbered so that every nonzero weight still reaches its own bone.
/// </summary>
[DataFixture]
public class SkinJointMapTests
{
    [Test]
    public void KeepsOnlyWeightedBonesInOrder()
    {
        // two vertices, 4 slots each; bone 9 only on a zero weight, bone 2 on a nonzero one
        int[] joints = { 5, 2, 9, 0, 5, 7, 0, 0 };
        float[] weights = { 0.5f, 0.5f, 0, 0, 0.25f, 0.75f, 0, 0 };
        var map = SkinJointMap.Of(joints, weights);
        Assert.That(map.Used, Is.EqualTo(new[] { 2, 5, 7 }));
        for (int i = 0; i < joints.Length; i++)
        {
            Assert.That(map.Compact[i], Is.InRange(0, map.Used.Length - 1));
            if (weights[i] != 0) Assert.That(map.Used[map.Compact[i]], Is.EqualTo(joints[i]), $"slot {i}");
        }
    }

    [Test]
    public void NoWeightKeepsOneBind()
    {
        var map = SkinJointMap.Of(new[] { 3, 0, 0, 0 }, new float[4]);
        Assert.That(map.Used, Is.EqualTo(new[] { 3 }));
        Assert.That(map.Compact, Is.EqualTo(new[] { 0, 0, 0, 0 }));
        Assert.That(SkinJointMap.Of(null, new float[4]), Is.Null);
        Assert.That(SkinJointMap.Of(new int[4], null), Is.Null);
    }

    /// <summary>
    /// A real body: every skinned mesh of f_body binds fewer bones than the model has (before, each bound all of them), and
    /// every nonzero weight's compact joint names its own bone, so a vertex sums the same bind matrices as with a bind per bone.
    /// </summary>
    [Test, GameData]
    public void BodyMeshesBindFewerBones()
    {
        var (packs, spec) = NifEnv.Open();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read("Resource/Model/Character", "female/f_body.nif")));
        int skinned = 0;
        foreach (var m in md.Meshes)
        {
            if (m.Joints == null || m.Weights == null) continue;
            skinned++;
            var map = m.SkinJoints;
            Assert.That(map, Is.Not.Null);
            Assert.That(map.Used.Length, Is.LessThan(md.Bones.Count), $"mesh {m.Name}");
            for (int k = 1; k < map.Used.Length; k++) Assert.That(map.Used[k], Is.GreaterThan(map.Used[k - 1]));
            Assert.That(map.Compact.Length, Is.EqualTo(m.Joints.Length));
            for (int i = 0; i < m.Joints.Length; i++)
            {
                if (m.Weights[i] != 0) Assert.That(map.Used[map.Compact[i]], Is.EqualTo(m.Joints[i]), $"mesh {m.Name} slot {i}");
                else Assert.That(map.Compact[i], Is.InRange(0, map.Used.Length - 1));
            }
            Assert.That(ReferenceEquals(map, m.SkinJoints), "made once");
        }
        Assert.That(skinned, Is.GreaterThan(0));
    }
}
