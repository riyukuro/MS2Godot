using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/bone_names.tscn) that a model with a node Skeleton3D.AddBone refuses (no name, or a name with ':'
/// or '/') builds every bone, in the model's bone order: the skeleton has as many bones as the model, bone i is the model's bone
/// i (its parent, its rest), a rigid mesh hung on such a node sits on a bone attachment that finds it, and every track of a
/// KF sequence of the model names a bone of the skeleton. The models are the whole list of such nodes in the Map, Npc and
/// Effect archives (BoneNameTests counts them over every archive); entries the data lacks are skipped, one must load.
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class BoneNamesCheck : Node3D
{
    static readonly (string Archive, string Entry)[] Models =
    {
        ("Resource/Model/Npc", "23/23000097/23000097_b_carparadeblackbean.nif"),
        ("Resource/Model/Map", "henesys/indoor/he_in_prop_sheepparasol_b01.nif"),
        ("Resource/Model/Map", "royalcity/indoor/ry_in_prop_chair_b01.nif"),
        ("Resource/Model/Map", "orient/field/or_fi_cubric_bamboohouse_a01_m.nif"),
        ("Resource/Model/Map", "orient/field/or_fi_cubric_bamboohouse_a02_t.nif"),
    };

    public override void _Ready()
    {
        var fails = new List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        int loaded = 0;
        try
        {
            // a refused file name whose '_' form is another bone's file name ("EYA:0" beside "EYA_0"; no shipped model has one, the
            // skeleton gives the second "#" + its block): a lookup by each file name finds its own bone, by a name no node has none
            {
                var md = new ModelData { RootLocal = Xform.Identity };
                string[] names = { "Bip01", "EYA:0", "EYA_0", "", "a/b" };
                for (int i = 0; i < names.Length; i++)
                    md.Bones.Add(new ModelBone { Name = names[i], FileName = names[i], Block = 10 + i, Parent = i == 0 ? -1 : 0, Rest = Xform.Identity, World = Xform.Identity });
                SkeletonNames.Assign(md.Bones);
                var sk = new Skeleton3D();
                ModelBuilder.AddBones(sk, md);
                Check(sk.GetBoneCount() == names.Length, $"synthetic: {sk.GetBoneCount()} bones built of {names.Length}");
                for (int i = 0; i < names.Length; i++)
                    if (names[i].Length > 0) Check(ModelBuilder.FindBone(sk, names[i]) == i, $"synthetic: FindBone('{names[i]}') is {ModelBuilder.FindBone(sk, names[i])}, not bone {i}");
                Check(ModelBuilder.FindBone(sk, "") < 0, "synthetic: FindBone('') finds a bone");
                Check(ModelBuilder.FindBone(sk, "EYA:1") < 0, "synthetic: FindBone('EYA:1') finds a bone though no node has that name");
                GD.Print($"bone names: synthetic collision: {string.Join(", ", Enumerable.Range(0, sk.GetBoneCount()).Select(i => sk.GetBoneName(i)))}");
                sk.Free();
            }
            foreach (var (archive, entry) in Models)
            {
                if (!packs.Exists(archive, entry)) { GD.Print($"bone names: {entry} not in this data, skipped"); continue; }
                var md = mb.LoadModel(archive, entry);
                loaded++;
                var root = mb.Build(md, "m");
                var sk = root.GetNode<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}");
                Check(sk.GetBoneCount() == md.Bones.Count, $"{entry}: {sk.GetBoneCount()} bones built of {md.Bones.Count}");
                int odd = 0, odd2 = 0;
                for (int i = 0; i < Math.Min(sk.GetBoneCount(), md.Bones.Count); i++)
                {
                    if (sk.GetBoneName(i) != md.Bones[i].SkeletonName) odd++;
                    if (sk.GetBoneParent(i) != md.Bones[i].Parent) odd2++;
                }
                Check(odd == 0, $"{entry}: {odd} bones are not the model's bone at their index");
                Check(odd2 == 0, $"{entry}: {odd2} bones have another parent than the model's");
                // a lookup by the file's name (an effect anchor's target node) finds the bone the skeleton took for it
                for (int i = 0; i < md.Bones.Count; i++)
                {
                    var bn = md.Bones[i];
                    if (string.IsNullOrEmpty(bn.Name)) continue;
                    Check(ModelBuilder.FindBone(sk, bn.Name) == i, $"{entry}: FindBone('{bn.Name}') is {ModelBuilder.FindBone(sk, bn.Name)}, not bone {i}");
                }
                // a rigid mesh on a bone attachment: the attachment's bone is its model bone
                int att = 0;
                foreach (var a in sk.GetChildren().OfType<BoneAttachment3D>())
                {
                    att++;
                    Check(sk.FindBone(a.BoneName) >= 0, $"{entry}: attachment {a.Name} names bone '{a.BoneName}', not on the skeleton");
                }
                int rigid = md.Meshes.Count(m => !m.Skinned && m.ParentBone >= 0);
                Check(att == rigid, $"{entry}: {att} attachments for {rigid} rigid meshes on a node");
                // the KF sequences beside the model: every track names a bone of the skeleton
                int tracks = 0, onBad = 0;
                string dir = entry[..entry.LastIndexOf('/')];
                foreach (var kfEntry in packs.List(archive).Where(e => e.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)))
                {
                    Animation anim;
                    try { anim = ModelBuilder.BuildAnimation(Ms2.Formats.Model.KfAnimation.Load(Ms2.Formats.Nif.NifFile.Load(ModelBuilder.SharedSpec(Settings.NifXml), packs.Read(archive, kfEntry))), md); } catch (Exception) { continue; }
                    for (int t = 0; t < anim.GetTrackCount(); t++)
                    {
                        var path = anim.TrackGetPath(t);
                        string text = path.ToString();
                        if (!text.StartsWith(ModelBuilder.SkeletonName + ":", StringComparison.Ordinal)) continue;
                        tracks++;
                        string bone = text[(ModelBuilder.SkeletonName.Length + 1)..];
                        if (sk.FindBone(bone) < 0) Check(false, $"{kfEntry}: track {path} names no bone");
                        else if (!md.Bones[sk.FindBone(bone)].Name.Equals(md.Bones[sk.FindBone(bone)].SkeletonName)) onBad++;
                    }
                }
                GD.Print($"bone names: {entry}: {sk.GetBoneCount()} bones, {md.Bones.Count(b => b.Name != b.SkeletonName)} renamed, {att} attachments, {tracks} tracks ({onBad} on a renamed bone)");
                root.Free();
            }
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        Check(loaded > 0, "none of the models is in this data");
        GD.Print($"bone names: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
