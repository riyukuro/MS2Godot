using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/image_prefetch.tscn) of the read-ahead of the npc chat balloon portraits
/// (<see cref="UiAssets.PrefetchImages"/>, which NpcEmoticons asks for the npcs with monologues):
/// <list type="bullet">
/// <item>the worker reads the portraits' files; the first <see cref="UiAssets.ImageFile"/> of each then reads nothing from
/// the archive on the main thread and makes the same texture as a plain read;</item>
/// <item>an entry already loaded is not read again, and <see cref="UiAssets.DropPrefetched"/> lets go of what nothing took:
/// a later ImageFile of a dropped entry reads the archive itself.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class ImagePrefetchCheck : Node
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var entry = (string p) => Ms2.Ui.ChatEmoticons.ChatEmoticonTable.ResourceImageEntry(Ms2.Ui.ChatEmoticons.ChatEmoticonTable.ImageUrlPath(p));
        var portraits = NpcTable.For(packs).Rows.Select(r => r.Portrait).Where(p => !string.IsNullOrEmpty(p)).Select(entry)
            .Where(e => packs.Exists("Resource/Image", e)).Distinct().Take(6).ToList();
        Is(portraits.Count == 6, $"6 npc portraits in Resource/Image (found {portraits.Count})");
        var plain = new UiAssets(packs);
        var sizes = portraits.Select(e => plain.ImageFile(e)?.GetSize()).ToList();
        Is(sizes.All(s => s != null), "every portrait loads");

        var assets = new UiAssets(packs);
        var owner = new UiAssets.ImageReadAhead();
        var taken = portraits.Take(4).ToList();
        assets.PrefetchImages(portraits, owner);
        for (int i = 0; i < 600 && owner.Names.Count < portraits.Count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(owner.Names.Count == portraits.Count, $"the worker read every portrait ({owner.Names.Count} of {portraits.Count})");
        int before = assets.ImageArchiveReads;
        for (int i = 0; i < taken.Count; i++)
            Is(assets.ImageFile(taken[i])?.GetSize() == sizes[i], $"{taken[i]}: the read-ahead texture differs from the plain read");
        Is(assets.ImageArchiveReads == before, $"the first ImageFile of a read-ahead portrait read the archive ({assets.ImageArchiveReads - before} reads)");

        var again = new UiAssets.ImageReadAhead();
        assets.PrefetchImages(taken, again);   // loaded already: nothing to read
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(again.Names.IsEmpty, "a loaded entry was read again");

        assets.DropPrefetched(owner);
        before = assets.ImageArchiveReads;
        Is(assets.ImageFile(portraits[4]) != null && assets.ImageArchiveReads > before, "a dropped portrait's ImageFile did not read the archive");
        var late = new UiAssets.ImageReadAhead();
        assets.DropPrefetched(late);
        assets.PrefetchImages(new[] { portraits[5] }, late);   // a dropped owner reads nothing
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(late.Names.IsEmpty, "a dropped owner's request was read");

        GD.Print($"image prefetch: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
