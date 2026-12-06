using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/ui_assets_share.tscn) of what the UiAssets of one pack set share:
/// <list type="bullet">
/// <item>the fonts: two UiAssets get the same font of a class, plain and readable; a readable font is the class's outlines
/// with light hinting at the asked oversampling; the class's TTF bytes are let go once the engine holds them;</item>
/// <item><see cref="UiAssets.Shared"/> is one object per pack set, and the string table is read once per language;</item>
/// <item>the atlases: a texture something draws stays the one every UiAssets gets; once nothing holds it, a collection lets
/// it go and the next <see cref="UiAssets.Atlas"/> makes it again, with the same pixels.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class UiAssetsShareCheck : Node
{
    const string FontClass = "$Font_SD_Neo_3";

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var a = new UiAssets(packs);
        var b = new UiAssets(packs);

        var plain = a.FontFor(FontClass);
        Is(plain is FontFile, $"{FontClass} is a game font (got {plain?.GetType().Name})");
        Is(ReferenceEquals(plain, b.FontFor(FontClass)), "two UiAssets made two plain fonts");
        var readable = a.FontFor(FontClass, true, 1.25f);
        Is(ReferenceEquals(readable, b.FontFor(FontClass, true, 1.25f)), "two UiAssets made two readable fonts");
        Is(!ReferenceEquals(readable, plain), "the readable font is the plain one");
        if (readable is FontFile rf)
            Is(rf.Hinting == TextServer.Hinting.Light && Mathf.IsEqualApprox(rf.Oversampling, 1.25f), $"readable font: hinting {rf.Hinting}, oversampling {rf.Oversampling}");
        if (plain is FontFile pf)
            Is(pf.Hinting == TextServer.Hinting.None && pf.Antialiasing == TextServer.FontAntialiasing.Gray, $"plain font: hinting {pf.Hinting}, antialiasing {pf.Antialiasing}");
        Is(!a.FontBytesHeld(FontClass), "the TTF bytes are still held after the font was made");
        // the same glyphs: a line shaped with either font measures the same at the same size
        var w1 = plain.GetStringSize("Maple 123", HorizontalAlignment.Left, -1, 12);
        var w2 = readable.GetStringSize("Maple 123", HorizontalAlignment.Left, -1, 12);
        Is(w1.X > 0 && Mathf.Abs(w1.X - w2.X) < 2, $"plain and readable widths differ ({w1.X} / {w2.X})");

        Is(ReferenceEquals(UiAssets.Shared(packs), UiAssets.Shared(packs)), "UiAssets.Shared made two instances");
        Is(a.Str("$") == "" && a.Str("$") == b.Str("$"), "the string table's \"$\" entry");

        string file = null;
        foreach (var m in new[] { "commonresource", "MessageBoxLayer", "Tooltip" })
        {
            try { file = Files(a.LoadLayout(m)).FirstOrDefault(f => packs.FindByFileName("Resource/Gfx", f) != null); }
            catch (Exception) { }
            if (file != null) break;
        }
        Is(file != null, "an atlas file of the common movies");
        if (file != null)
        {
            var sprite = new Sprite2D { Texture = a.Atlas(file) };
            AddChild(sprite);
            var size = sprite.Texture?.GetSize();
            Is(size != null, $"{file} loads");
            ulong held = sprite.Texture?.GetInstanceId() ?? 0;
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            Is(b.Atlas(file)?.GetInstanceId() == held, "a drawn atlas was made again");

            sprite.Texture = null;
            sprite.QueueFree();
            sprite = null;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            Is(!IsInstanceValid(InstanceFromId(held)), "an atlas nothing draws was kept");
            var again = b.Atlas(file);
            Is(again != null && again.GetInstanceId() != held && again.GetSize() == size, $"{file} made again after it was let go");
        }

        GD.Print($"ui assets share: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static IEnumerable<string> Files(System.Text.Json.Nodes.JsonObject layout)
    {
        IEnumerable<System.Text.Json.Nodes.JsonNode> images = (layout?["images"] as System.Text.Json.Nodes.JsonArray ?? new()).AsEnumerable();
        if (layout?["library"] is System.Text.Json.Nodes.JsonObject lib)
            foreach (var (_, v) in lib) images = images.Concat(v?["images"] as System.Text.Json.Nodes.JsonArray ?? new());
        foreach (var n in images)
            if (n?["file"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var f) && f.Length > 0) yield return f;
    }
}
