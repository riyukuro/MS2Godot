using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Every makeup item of the data set worn on a starter pc of its gender (EquipApplier.ApplySkinDecal, CEquipment::ApplySkinDecal
/// @0x1411e6b50): the face skin mesh's material has the decal on, with the item's decal file and the DecalMapTransform of its
/// record (x, y, angle, scale), and the tint when the item's colour is on (the record's own colours: an undyed one is black; an item the client
/// made itself, no uid, a shop/package/link preview, takes the palette default, InitColorsFromPalette); taking the item off takes the decal off; an emotion
/// frame shown while the item goes on or off (FaceTexture) leaves the mesh with the decal state the item gives once it stops,
/// and so does a texture override (TextureOverrideEffect, a freeze) on the pc meanwhile.
/// The record's floats are the model's first placement and its &lt;scale value&gt; (the defaults CDecalExtraData vfunc_4 picks
/// from). A decal file the data lacks puts no decal on.
/// </summary>
public partial class MakeupDecalCheck : Node3D
{
    const string Freeze = "additional/freeze/eff_additional_freeze_keep.xml";

    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"makeup decal: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static XDocument Models(PackSet packs, int prefix) =>
        packs.Exists("Xml", $"itemmodel/{prefix}.xml") ? PackXml.Parse(packs.Read("Xml", $"itemmodel/{prefix}.xml"))
            : Ms2.Formats.World.PerFileTable.ItemModels(packs, prefix);

    static Godot.Vector3 Vec(Rgba c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    static bool On(ShaderMaterial m) => m != null && m.GetShaderParameter(ShaderParam.HasDecal).AsBool();

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var files = new ItemFiles(packs);
        int GenderOf(int id)
        {
            var e = files.Item(id);
            var limit = e?.Element("environment")?.Element("limit") ?? e?.Descendants("limit").FirstOrDefault();
            return int.TryParse((string)limit?.Attribute("genderLimit"), out int g) ? g : 2;
        }
        var makeup = (Models(packs, 104)?.Descendants("ItemModel") ?? Enumerable.Empty<XElement>())
            .Select(e => (Id: (int)e.Attribute("id"), Decal: CharacterDecal.Of(e))).Where(m => m.Decal != null)
            .GroupBy(m => m.Id).Select(g => g.First()).OrderBy(m => m.Id).ToList();
        GD.Print($"makeup decal: {makeup.Count} makeup models");
        if (makeup.Count == 0) { fails.Add("no makeup model in itemmodel 104"); return; }
        int madeDefault = 0, worn = 0, on = 0, tinted = 0, paletteDefault = 0, noFile = 0, carried = 0, overridden = 0;
        var freeze = new Ms2.Formats.World.EffectTable(packs).Get(Freeze)?.FirstOrDefault(p => p.TypeId == Ms2.Formats.World.EffectSkipTable.TypeTextureOverride);
        if (freeze == null) fails.Add($"{Freeze}: no texture override part");
        foreach (int gender in new[] { 0, 1 })
        {
            string dir = gender == 0 ? "male" : "female";
            var md = builder.LoadModel($"{dir}/{(gender == 0 ? "m_body.nif" : "f_body.nif")}");
            var v = builder.Build(md, dir);
            AddChild(v);
            var (items, _) = Look.StarterLook.Build(packs, gender, 10, new Dictionary<string, int>(), 0);
            for (int i = 0; i < items.Count; i++) if (items[i].Uid == 0) items[i].Uid = 2001 + i;
            var start = items.Where(i => i.Slot != EquipSlot.FD).ToList();
            var equip = new EquipApplier(packs, builder) { Palettes = Look.ColorPalettes.Of(packs) };
            equip.Apply(v, md, gender, start);
            ShaderMaterial Skin() => equip.SkinDecalMaterial(v);
            await Frame();
            if (Skin() == null) { fails.Add($"{dir}: no shown {EquipApplier.SkinDecalMesh} mesh on the starter look"); continue; }
            if (On(Skin())) fails.Add($"{dir}: a decal on without a makeup item");
            var face = new Look.FaceTexture(v, builder);
            foreach (var (id, decal) in makeup)
            {
                if (GenderOf(id) is var g && g != 2 && g != gender) continue;
                worn++;
                var c = decal.Customs.Count > 0 ? decal.Customs[0] : default;
                float scale = decal.Scale != 0 ? decal.Scale : 1f;
                var item = new EquipItem { Id = id, Uid = 9001, Slot = EquipSlot.FD, Appearance = new[] { c.X, c.Y, scale, c.Angle } };
                var with = start.Append(item).ToList();
                equip.Reapply(v, with);
                var m = Skin();
                var tex = builder.TextureEntry(CharacterDecal.Archive, CharacterDecal.Entry(decal.Texture));
                string at = $"{dir} makeup {id}";
                if (tex == null)
                {
                    noFile++;
                    if (On(m)) fails.Add($"{at}: decal on, its file {decal.Texture} is not in the data");
                }
                else if (!On(m)) fails.Add($"{at}: no decal on the {EquipApplier.SkinDecalMesh} material");
                else
                {
                    on++;
                    if (m.GetShaderParameter(ShaderParam.DecalTex).As<Texture2D>() != tex) fails.Add($"{at}: decal texture is not {decal.Texture}");
                    var t = m.GetShaderParameter(ShaderParam.DecalTransform).AsVector4();
                    if (t != new Vector4(c.X, c.Y, c.Angle, scale)) fails.Add($"{at}: transform {t}, the record's ({c.X}, {c.Y}, {c.Angle}, {scale})");
                    if (m.GetShaderParameter(ShaderParam.DecalTint).AsBool())
                    {
                        tinted++;
                        // the record's colours as they are: an undyed (all zero) record draws black, not the item model's palette default
                        if (equip.DefaultDyeOf(item) != null) paletteDefault++;
                        for (int k = 0; k < 3; k++)
                            if (m.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3() != Godot.Vector3.Zero)
                                fails.Add($"{at}: undyed record, decal colour {k} is {m.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3()}, not black");
                        // an item the client made itself (Uid 0: a shop, package or link preview) draws the palette default, black when the item has none
                        var made = new EquipItem { Id = id, Uid = 0, Slot = EquipSlot.FD, Appearance = item.Appearance };
                        equip.Reapply(v, start.Append(made).ToList());
                        var md0 = Skin();
                        var def = equip.DefaultDyeOf(made);
                        var wantMade = def is { } d0 ? new[] { Vec(d0.Primary), Vec(d0.Secondary), Vec(d0.Tertiary) } : new[] { Godot.Vector3.Zero, Godot.Vector3.Zero, Godot.Vector3.Zero };
                        if (def != null) madeDefault++;
                        for (int k = 0; k < 3; k++)
                            if ((md0.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3() - wantMade[k]).Length() > 1e-4f)
                                fails.Add($"{at}: client-made item (no uid), decal colour {k} is {md0.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3()}, not the palette default {wantMade[k]}");
                        var dyed = new EquipItem { Id = id, Uid = 9002, Slot = EquipSlot.FD, Appearance = item.Appearance,
                            Color = new EquipColor(new Rgba(R: 0x33, G: 0x66, B: 0x99, A: 0), new Rgba(R: 0x99, G: 0x33, B: 0x66, A: 0), new Rgba(R: 0x66, G: 0x99, B: 0x33, A: 0), -1, 0) };
                        equip.Reapply(v, start.Append(dyed).ToList());
                        var md2 = Skin();
                        var want = new[] { new Godot.Vector3(0x33, 0x66, 0x99), new Godot.Vector3(0x99, 0x33, 0x66), new Godot.Vector3(0x66, 0x99, 0x33) };
                        for (int k = 0; k < 3; k++)
                            if ((md2.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3() - want[k] / 255f).Length() > 1e-4f)
                                fails.Add($"{at}: dyed record, decal colour {k} is {md2.GetShaderParameter(ShaderParam.DecalColor[k]).AsVector3()}, not the record's");
                        equip.Reapply(v, with);
                    }
                }
                // off again
                equip.Reapply(v, start);
                if (On(Skin())) fails.Add($"{at}: decal still on after the item came off");
                if (tex == null) continue;
                // an emotion frame showing while the item goes on, then while it comes off
                face.Show(EquipApplier.SkinDecalMesh, "", "");
                equip.Reapply(v, with);
                face.Stop();
                bool keptOn = On(Skin());
                face.Show(EquipApplier.SkinDecalMesh, "", "");
                equip.Reapply(v, start);
                face.Stop();
                bool keptOff = !On(Skin());
                if (keptOn && keptOff) carried++;
                else fails.Add($"{at}: after an emotion frame the decal is {(keptOn ? "" : "not ")}on with the item and {(keptOff ? "off" : "on")} without it");
                if (freeze == null) continue;
                // a texture override on while the item goes on, then while it comes off
                bool Overridden(List<EquipItem> to)
                {
                    var fx = TextureOverrideEffect.Make(freeze, v, builder);
                    v.AddChild(fx);
                    bool over = Skin() is { } sm && sm.GetShaderParameter(ShaderParam.BaseTex).As<Texture2D>() == fx.Texture;
                    if (!over) fails.Add($"{at}: the override does not show on the {EquipApplier.SkinDecalMesh} mesh");
                    equip.Reapply(v, to);
                    v.RemoveChild(fx); fx.Free();
                    return over;
                }
                bool overOn = Overridden(with) && On(Skin());
                equip.Reapply(v, with);
                bool overOff = Overridden(start) && !On(Skin());
                if (overOn && overOff) overridden++;
                else fails.Add($"{at}: after a texture override the decal is {(overOn ? "" : "not ")}on with the item and {(overOff ? "off" : "on")} without it");
            }
            v.QueueFree();
            await Frame();
        }
        GD.Print($"makeup decal: {worn} worn, {on} decals on ({tinted} tinted, {paletteDefault} of them would have had a palette default colour before, {madeDefault} client-made previews draw it), {noFile} with no file in the data, {carried} kept across an emotion frame, {overridden} across a texture override");
        if (worn == 0) fails.Add("no makeup item worn");
    }

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
