using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2Godot.Net;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/avatar_face_rest.tscn) of the window avatar's face at rest, over every face item (itemmodel 103)
/// on each body whose gender it fits. The client puts the face item's emotion group on with the face item
/// (CEquipItem::FUN_1411dd150, equipitem.cpp:472-480: PCBase::FUN_14166f380), the avatar pc too, so the character window's doll
/// shows the item's rest face (its "default" texture layer) from the start; a doll whose face waited for the first emotion
/// showed the face mesh's own default texture (other eyes, brows and liner).
/// For each face: an AvatarView of a look wearing it (the offline starter look without its face and decal), up to three frames, then
/// the face rests on "default" and the shown mesh the layer targets (the "default" texture animation's target, "FA") draws one
/// of that animation's frames. Counted apart: faces whose rest frame is the mesh's own texture (the check cannot tell them
/// from an undrawn layer) and faces with no shown target mesh (the client finds no node to draw on, textureanimationdata.cpp:440-463).
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Prints the counts; quits with 0 when every face holds, else 1.
/// </summary>
public partial class AvatarFaceRestCheck : Node3D
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"avatar face rest: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var started = DateTime.UtcNow;
        var packs = PackSet.Shared(Settings.DataDir);
        var files = new ItemFiles(packs);
        int GenderOf(int id)
        {
            var e = files.Item(id);
            var limit = e?.Element("environment")?.Element("limit") ?? e?.Descendants("limit").FirstOrDefault();
            return int.TryParse((string)limit?.Attribute("genderLimit"), out int g) ? g : 2;
        }
        var faces = files.Models(103).Select(e => (int)e.Attribute("id")).Distinct().OrderBy(i => i).ToList();
        if (faces.Count == 0) fails.Add("no face in itemmodel 103");
        var control = new AvatarControl(new AvatarRotateLimit(0, 360), 0, 0, AvatarControl.PlayerStartZ);
        var skin = new SkinColor(new Rgba(0xC8, 0xD2, 0xE6, 0xFF), new Rgba(0xC8, 0xD2, 0xE6, 0xFF));
        int looks = 0, layered = 0, ownFrame = 0, noTarget = 0;
        var builder = ModelBuilder.Ui(packs, Settings.NifXml);
        var emotions = new EmotionTable(packs, EmotionTable.Item);
        long createTicks = 0;               // AvatarView.Create (the dress and the face with it), main thread

        foreach (int gender in new[] { 0, 1 })
        {
            var (items, _) = Look.StarterLook.Build(packs, gender, 10, new Dictionary<string, int>(), 0);
            for (int i = 0; i < items.Count; i++) if (items[i].Uid == 0) items[i].Uid = 2001 + i;
            var start = items.Where(i => i.Slot != EquipSlot.FA && i.Slot != EquipSlot.FD).ToList();
            foreach (int f in faces.Where(f => GenderOf(f) is var g && (g == 2 || g == gender)))
            {
                var worn = start.Append(new EquipItem { Id = f, Uid = 1001, Slot = EquipSlot.FA, Amount = 1 }).ToList();
                var look = new CharacterLook(3, "face", (byte)gender, 0, worn, skin);
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                var view = AvatarView.Create(packs, Settings.NifXml, new Vector2I(64, 64), control, other: look);
                createTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                string at = $"{(gender == 0 ? "male" : "female")} face {f}";
                if (view == null) { fails.Add($"{at}: no avatar view"); continue; }
                AddChild(view);
                looks++;
                var group = emotions.Group((uint)FaceEmotion.FaceItem(f, true, packs, gender));
                var ani = group?.Find("default")?.Texture;
                if (ani == null || ani.Frames.Count == 0) { fails.Add($"{at}: no \"default\" texture animation in the face item's emotion group"); view.QueueFree(); await Frame(); continue; }
                var frames = ani.Frames.Select(fr => builder.TextureEntry(EmotionTextureFrame.Archive, fr.BaseEntry(group.ItemCode)))
                    .Where(t => t != null).ToHashSet();
                List<MeshInstance3D> target = null;
                Texture2D drawn = null, own = null;
                // the view's first tick shows the frame on the mesh's material as built (the first view of the process ticks one
                // frame later than the others)
                for (int k = 0; k < FrameLimit; k++)
                {
                    await Frame();
                    target = view.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()
                        .Where(m => m.IsVisibleInTree() && m.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                                    && (m.HasMeta("mesh") ? (string)m.GetMeta("mesh") == ani.Target : m.Name.ToString() == ani.Target)).ToList();
                    drawn = target.Count == 0 ? null : BaseTex(target[0].GetActiveMaterial(0));
                    own = target.Count == 0 ? null : BaseTex(target[0].Mesh?.SurfaceGetMaterial(0));
                    if (target.Count == 0 || (drawn != null && frames.Contains(drawn))) break;
                }
                if (view.FaceRest != "default") fails.Add($"{at}: the face rests on '{view.FaceRest}', not default");
                if (target.Count == 0) noTarget++;
                else if (frames.Count == 0) fails.Add($"{at}: none of the \"default\" frames is in the data");
                else if (drawn == null || !frames.Contains(drawn))
                    fails.Add($"{at}: {target[0].Name} draws {TexName(drawn)}, not a \"default\" frame (own {TexName(own)})");
                else if (drawn == own) ownFrame++;
                else layered++;
                view.QueueFree();
                await Frame();
            }
        }
        GD.Print($"avatar face rest: {looks} face looks, {layered} with the rest layer drawn, {ownFrame} whose rest frame is the mesh's own texture, "
                 + $"{noTarget} with no target mesh, {(DateTime.UtcNow - started).TotalSeconds:F0} s; create "
                 + $"{createTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, looks):F2} ms a look");
        if (looks == 0) fails.Add("no face look");
    }

    const int FrameLimit = 3;   // frames a view is given to show its rest face

    static Texture2D BaseTex(Material m) => m is ShaderMaterial sm ? sm.GetShaderParameter(ShaderParam.BaseTex).As<Texture2D>() : null;

    static string TexName(Texture2D t) => t == null ? "none" : t.ResourceName.Length > 0 ? t.ResourceName
        : t.ResourcePath.Length > 0 ? t.ResourcePath : $"texture #{t.GetInstanceId()}";

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
}
