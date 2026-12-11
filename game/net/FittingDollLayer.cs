using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2Godot.Look;

namespace Ms2Godot.Net;

/// <summary>
/// 3D mannequin renderer for <see cref="FittingDollStore"/> (FittingDollPC, client/ms2/fittingdollslot_1.cpp:258-364):
/// builds a dressed PC body at each doll's position (+10 Z hover, vfunc_19 @0x14121c1c0) and re-dresses it on Equip / Unequip.
/// </summary>
public sealed partial class FittingDollLayer : Node3D
{
    readonly ModelBuilder builder;
    readonly PackSet packs;
    readonly EquipApplier equip;
    readonly FittingDollStore store;
    readonly Dictionary<int, ModelData> bodyModels = new();
    readonly Dictionary<long, (Node3D Root, Node3D Visual)> spawned = new();

    public FittingDollLayer(Node parent, ModelBuilder builder, FittingDollStore store)
    {
        Name = "FittingDolls";
        this.builder = builder;
        this.store = store;
        packs = PackSet.Shared(Settings.DataDir);
        equip = new EquipApplier(packs, builder) { Palettes = ColorPalettes.Of(packs) };
        parent.AddChild(this);
        store.Spawned += OnSpawned;
        store.Removed += OnRemoved;
        store.EquipmentChanged += OnEquipmentChanged;
        foreach (var d in store.All) OnSpawned(d);
    }

    public override void _ExitTree()
    {
        store.Spawned -= OnSpawned;
        store.Removed -= OnRemoved;
        store.EquipmentChanged -= OnEquipmentChanged;
        foreach (var kv in spawned.Values)
            if (GodotObject.IsInstanceValid(kv.Root)) kv.Root.QueueFree();
        spawned.Clear();
    }

    void OnSpawned(FittingDollEntity doll)
    {
        if (doll == null || !IsInsideTree()) return;
        OnRemoved(doll.ObjectId, doll.InstanceId);
        try
        {
            int gender = doll.Gender == 0 ? 0 : 1;
            string dir = gender == 0 ? "male" : "female";
            if (!bodyModels.TryGetValue(gender, out var md))
                bodyModels[gender] = md = builder.LoadModel($"{dir}/{(gender == 0 ? "m_body.nif" : "f_body.nif")}");
            var visual = builder.Build(md, gender == 0 ? "Male" : "Female");
            var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
            var slots = new BeautyItemSlots(tables.Items.Get, tables.ItemModels.Get);
            var items = doll.VisualEquips(slots.SlotOfId);
            Rgba? primary = doll.SkinColor.Primary.R != 0 || doll.SkinColor.Primary.G != 0 || doll.SkinColor.Primary.B != 0
                ? doll.SkinColor.Primary : null;
            Rgba? secondary = doll.SkinColor.Secondary.R != 0 || doll.SkinColor.Secondary.G != 0 || doll.SkinColor.Secondary.B != 0
                ? doll.SkinColor.Secondary : null;
            equip.Apply(visual, md, gender, items, primary, secondary);
            Look.FaceRest.Attach(visual, builder, packs, gender, equip.FaceItem(visual));   // the face item's rest face (FUN_14166f380)
            var root = new Node3D { Name = $"FittingDoll_{doll.ObjectId}" };
            root.AddChild(visual);
            // FittingDollPC::vfunc_19 (@0x14121c1c0): +10 Z hover in MS2 axes -> Godot (X, Z + 10, -Y)
            root.Position = new Vector3(doll.Position.X, doll.Position.Z + FittingDollEntity.HoverZ, -doll.Position.Y);
            root.Rotation = new Vector3(0f, Mathf.DegToRad(doll.Rotation.Z), 0f);
            AddChild(root);
            spawned[doll.InstanceId] = (root, visual);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"fitting doll {doll.ObjectId}: {ex.Message}");
        }
    }

    void OnEquipmentChanged(FittingDollEntity doll)
    {
        if (doll == null || !spawned.TryGetValue(doll.InstanceId, out var entry) || !GodotObject.IsInstanceValid(entry.Visual)) return;
        var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
        var slots = new BeautyItemSlots(tables.Items.Get, tables.ItemModels.Get);
        equip.Reapply(entry.Visual, doll.VisualEquips(slots.SlotOfId));
        entry.Visual.GetNodeOrNull<Look.FaceRest>(Look.FaceRest.NodeName)?.Dress(equip.FaceItem(entry.Visual));
    }

    void OnRemoved(int objectId, long uid)
    {
        if (spawned.Remove(uid, out var entry) && GodotObject.IsInstanceValid(entry.Root))
            entry.Root.QueueFree();
    }
}
