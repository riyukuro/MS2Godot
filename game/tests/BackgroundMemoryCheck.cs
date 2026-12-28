using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/background_memory.tscn) of what a phone's game gives back while it is not in front
/// (<see cref="BackgroundMemory"/>; the pause itself comes on Android only, so the check calls it):
/// <list type="bullet">
/// <item>gone: a model and a texture nothing uses, the recent images, the kept atlases, the pixels of atlases read ahead;</item>
/// <item>kept: the image and the atlas something draws (the same textures as before, the same pixels), a model a field uses, the classes
/// that never expire;</item>
/// <item>in front again the atlases are read ahead once more, and a frame takes them without a read of its own;</item>
/// <item>Android's low-memory calls: UI_HIDDEN and a second call within a minute do nothing; one in front lets the caches go and leaves
/// the pixels read ahead alone.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class BackgroundMemoryCheck : Node
{
    static readonly string[] Movies = { "uiquestdialog", "uioptiondialog", "uiinventorydialog", "uiskilldialog", "uiworldmapdialog", "uishopdialog" };
    const string Shown = "map/minimap/02000001.dds", Unshown = "map/minimap/02000023.dds";

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var ui = World.FieldContents.Ui(packs);
        long budget = UiAssets.AtlasKeepBudget, largest = UiAssets.AtlasKeepLargest;
        try
        {
            UiAssets.AtlasKeepBudget = UiAssets.AtlasKeepLargest = 64L << 20;
            var image = new Sprite2D { Texture = ui.ImageFile(Shown) };
            AddChild(image);
            byte[] imagePixels = image.Texture?.GetImage()?.GetData();
            Is(imagePixels != null && ui.ImageFile(Unshown) != null, "two images load");

            // one movie's atlases: the first is drawn, the others wait for a frame
            List<string> files = null;
            foreach (var m in Movies)
            {
                try { files = Files(ui.LoadLayout(m)).Where(f => packs.FindByFileName("Resource/Gfx", f) != null).ToList(); } catch (Exception) { continue; }
                if (files.Count >= 3) break;
            }
            Is(files is { Count: >= 3 }, "a movie with 3 atlases");
            if (files is not { Count: >= 3 }) return;
            var atlas = new Sprite2D { Texture = ui.Atlas(files[0]) };
            AddChild(atlas);
            byte[] atlasPixels = atlas.Texture.GetImage().GetData();
            var reads = ui.ReadAtlases(files.Skip(1).ToList(), "check");
            UiAssets.WaitRead(reads);
            long ahead = ui.ReadAheadBytes;
            int ready = reads.Snapshot().Held;

            NifCache.Clear();
            var lease = new NifCache.Lease();
            NifCache.Model<object>(null, "field", NifCache.CacheClass.DependTime, lease, () => new object());
            NifCache.Model<object>(null, "free", NifCache.CacheClass.DependTime, null, () => new object());
            NifCache.Model<object>(null, "own skill", NifCache.CacheClass.MySkill, null, () => new object());
            NifCache.Texture(null, "free", NifCache.CacheClass.DependTime, () => ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8)));
            Is(ahead > 0 && ready > 0 && ui.RecentImageBytesHeld > 0 && ui.KeptAtlases.Count > 0 && NifCache.Count == (3, 1),
                $"before: {ahead} bytes read ahead, {ui.RecentImageBytesHeld} of images, {ui.KeptAtlases.Count} atlases, {NifCache.Count} in the model cache");

            // in front: a call that says nothing about memory, the first that does, and the next one
            BackgroundMemory.Asked(20);
            Is(ui.RecentImageBytesHeld > 0, "UI_HIDDEN let the images go");
            BackgroundMemory.Asked(15);
            Is(ui.RecentImageBytesHeld == 0 && ui.KeptAtlases.Count == 0 && NifCache.Count == (2, 0), $"short of memory in front: {ui.RecentImageBytesHeld} bytes of images, {ui.KeptAtlases.Count} atlases, {NifCache.Count} kept");
            Is(ui.ReadAheadBytes == ahead, "in front the atlases read ahead were let go");
            ui.ImageFile(Unshown);
            BackgroundMemory.Asked(15);
            Is(ui.RecentImageBytesHeld > 0, "a second call within a minute let the images go");

            // the pause: on the desktop nothing comes after the delay
            BackgroundMemory.Paused();
            BackgroundMemory.Asked(20);
            Is(ui.ReadAheadBytes == ahead, "UI_HIDDEN in the background gave memory back");
            BackgroundMemory.Asked(40);
            Is(ui.ReadAheadBytes == 0 && reads.Snapshot().Held == 0, $"{ui.ReadAheadBytes} bytes read ahead stay in the background");
            Is(ui.RecentImageBytesHeld == 0 && ui.KeptAtlases.Count == 0, "images or atlases stay in the background");
            Is(NifCache.Count == (2, 0), $"{NifCache.Count} in the model cache, want the field's and the own skill's");
            Is(ReferenceEquals(ui.ImageFile(Shown), image.Texture) && ReferenceEquals(ui.Atlas(files[0]), atlas.Texture), "what is drawn was made again");
            Is(image.Texture.GetImage().GetData().AsSpan().SequenceEqual(imagePixels) && atlas.Texture.GetImage().GetData().AsSpan().SequenceEqual(atlasPixels), "what is drawn changed");

            BackgroundMemory.Resumed();
            UiAssets.WaitRead(reads);
            Is(ui.ReadAheadBytes == ahead, $"in front again {ui.ReadAheadBytes} bytes are read ahead, {ahead} before");
            int main = UiAssets.AtlasMainReads;
            Is(ui.Atlas(files[1]) != null && UiAssets.AtlasMainReads == main, "an atlas read ahead again was read on the main thread");
            UiAssets.DropAtlasReads(reads);

            GC.KeepAlive(lease);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        finally
        {
            (UiAssets.AtlasKeepBudget, UiAssets.AtlasKeepLargest) = (budget, largest);
            NifCache.Clear();
            foreach (var f in fails) GD.PrintErr("background memory: " + f);
            GD.Print(fails.Count == 0 ? "background memory: OK" : $"background memory: {fails.Count} FAILED");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
    }

    static IEnumerable<string> Files(System.Text.Json.Nodes.JsonObject layout) => AtlasReadAheadCheck.Files(layout);
}
