using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Items;
using Ms2Godot.Look;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/carried_model.tscn) of the carried model (Look.CarriedModel, Unk_PCCubeCraft::FUN_1410a9630):
/// on the male and the female body, a lift craft (cube mode 2, craft mode 2) of the tutorial lift items 30000856 (an npc
/// pack NIF) and 30000441 (a map pack NIF) hangs the item's install model, with meshes, at half scale on the body's
/// Extra_Point01 bone; the fitting doll item 50400016 hangs its doll there instead (FUN_1410ad6a0, :484-489); a craft of mode 1 and a craft dropped (cube mode 0) leave the body without it. Each body's action set
/// resolves the cube mode's motions (UGC_CRAFT_IDLE, CRAFT_IDLE, CRAFT_RUN, CRAFT_WALK, CRAFT_JUMP_UP, CRAFT_JUMP_DOWN,
/// CRAFT_JUMP_LAND) on demand. With MS2_SHOT_DIR set and a window, saves carried.png (the female body in CRAFT_IDLE
/// carrying 30000856). Quits with 0 when all hold, else 1.
/// </summary>
public partial class CarriedModelCheck : Node3D
{
    const int FittingDoll = 50400016;   // a fitting doll item on both data sets (ConstructionGuideDollTests)
    readonly List<string> fails = new();
    static readonly string ShotDir = System.Environment.GetEnvironmentVariable("MS2_SHOT_DIR");
    int frames;
    PackSet packs;
    ModelBuilder builder;
    ItemDataTable items;
    Node3D female;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        items = new ItemDataTable(packs);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    static CubeCraftState Craft(int cubeMode, int craftMode, int itemId)
    {
        var c = new CubeCraftState();
        c.NewPc();
        c.ModelAttached();
        c.Set(cubeMode, craftMode, itemId == 0 ? null : new CubeItemInfo { ItemId = itemId, Count = 1 }, dead: false);
        return c;
    }

    readonly Dictionary<Node3D, ActionAnims> anims = new();

    Node3D Body(string dir, string nif)
    {
        var md = builder.LoadModel($"{dir}/{nif}");
        var body = builder.Build(md, dir);
        AddChild(body);
        var player = body.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        var aa = anims[body] = ActionAnims.Load(packs, builder, md, player, dir);
        foreach (var a in new[] { ActionAnims.Act.UgcCraftIdle, ActionAnims.Act.CraftIdle, ActionAnims.Act.CraftRun, ActionAnims.Act.CraftWalk,
                     ActionAnims.Act.CraftJumpUp, ActionAnims.Act.CraftJumpDown, ActionAnims.Act.CraftJumpLand })
        {
            string name = aa.Name(a);
            GD.Print($"carried model: {dir} {a} = {name ?? "(none)"}");
            Expect(name != null && player.HasAnimation(name), $"{dir}: {a} does not resolve");
        }
        return body;
    }

    void Check(string bodyName, Node3D body)
    {
        var skel = body.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName);
        Expect(skel.FindBone(CarriedModel.Point) >= 0, $"{bodyName}: no {CarriedModel.Point} bone");
        foreach (int id in new[] { 30000856, 30000441 })
        {
            bool built = CarriedModel.Sync(body, Craft(2, 2, id).Current, builder, packs, items.Get);
            var att = skel.GetNodeOrNull<BoneAttachment3D>("CubeGuide2_attach");
            var root = att?.GetChildOrNull<Node3D>(0);
            int meshes = root == null ? 0 : root.FindChildren("*", nameof(MeshInstance3D), true, false).Count;
            float scale = root?.Transform.Basis.Scale.X ?? 0;
            GD.Print($"carried model: {bodyName} item {id} ({items.Get(id)?.InstallAsset}): built {built}, bone {att?.BoneName}, {meshes} meshes, scale {scale}");
            Expect(built && CarriedModel.Carries(body) && meshes > 0 && Mathf.IsEqualApprox(scale, CarriedModel.Scale) && att.BoneName == CarriedModel.Point,
                $"{bodyName} item {id}: built {built}, {meshes} meshes, scale {scale}");
            Expect(skel.FindChildren("CubeGuide2_attach", "", false, false).Count == 1, $"{bodyName} item {id}: the rebuild left one model");
        }
        // a fitting doll item (FUN_1410ad6a0) carries its doll (CreateDoll, cubecraft_2.cpp:484-489), not its install asset
        int dolls = 0;
        var models = new CarriedModel.GuideModels
        {
            ObjectData = GameTables.Shared(packs, GameOptions.StringLanguage).ObjectDataOf,
            FittingDoll = id => { dolls++; return Ms2Godot.Net.FittingDollLayer.BuildGuideDoll(builder, id); },
        };
        bool doll = CarriedModel.Sync(body, Craft(2, 2, FittingDoll).Current, builder, packs, items.Get, models);
        var dollRoot = skel.GetNodeOrNull<BoneAttachment3D>("CubeGuide2_attach")?.GetChildOrNull<Node3D>(0);
        int dollMeshes = dollRoot == null ? 0 : dollRoot.FindChildren("*", nameof(MeshInstance3D), true, false).Count;
        GD.Print($"carried model: {bodyName} item {FittingDoll}: built {doll}, doll made {dolls}, {dollMeshes} meshes, scale {dollRoot?.Transform.Basis.Scale.X ?? 0}");
        Expect(doll && dolls == 1 && dollMeshes > 0 && Mathf.IsEqualApprox(dollRoot.Transform.Basis.Scale.X, CarriedModel.Scale),
            $"{bodyName} item {FittingDoll}: built {doll}, doll made {dolls}, {dollMeshes} meshes");
        CarriedModel.Sync(body, Craft(2, 2, 30000856).Current, builder, packs, items.Get, models);
        Expect(dolls == 1, $"{bodyName}: 30000856 is no fitting doll ({dolls} dolls made)");
        Expect(!CarriedModel.Sync(body, Craft(2, 1, 30000856).Current, builder, packs, items.Get) && !CarriedModel.Carries(body), $"{bodyName}: craft mode 1 carries nothing");
        CarriedModel.Sync(body, Craft(2, 2, 30000856).Current, builder, packs, items.Get);
        Expect(!CarriedModel.Sync(body, Craft(0, 0, 0).Current, builder, packs, items.Get) && !CarriedModel.Carries(body), $"{bodyName}: the put-down drops it");
    }

    public override void _Process(double delta)
    {
        frames++;
        try
        {
            switch (frames)
            {
                case 2:
                    Check("male", Body("male", "m_body.nif"));
                    female = Body("female", "f_body.nif");
                    Check("female", female);
                    CarriedModel.Sync(female, Craft(2, 2, 30000856).Current, builder, packs, items.Get);
                    if (anims[female].Name(ActionAnims.Act.CraftIdle) is { } idle) female.GetNode<AnimationPlayer>("Model/AnimationPlayer").Play(idle);
                    if (ShotDir != null)
                    {
                        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) });
                        var cam = new Camera3D { Position = new Vector3(0, 120, 300) };
                        AddChild(cam);
                        cam.LookAt(new Vector3(0, 90, 0));
                        cam.Current = true;
                    }
                    break;
                case 10:
                    if (ShotDir != null && DisplayServer.GetName() != "headless")
                    {
                        RenderingServer.ForceDraw(false);
                        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(ShotDir, "carried.png"));
                    }
                    Finish();
                    break;
            }
        }
        catch (System.Exception e) { fails.Add($"{e.InnerException ?? e}"); Finish(); }
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"carried model: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
