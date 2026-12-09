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
/// a later ImageFile of a dropped entry reads the archive itself;</item>
/// <item>a texture is shared while something holds it; once nothing does, a recent image survives a collection (its next
/// ImageFile reads and decodes nothing), and one that left the recent images' budget is let go by a collection, so its
/// next ImageFile reads the file again (the image cache no longer keeps every image the session showed).</item>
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
        var held = Hold(assets, taken, sizes, Is);   // drawn: the shared textures stay while something holds them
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

        // nothing draws them any more: the recent ones outlive a collection; past the budget a collection lets them go,
        // and the next ImageFile reads the file again
        LetGo(assets, taken[0], portraits[5], sizes[0], held, Is);

        GD.Print($"image prefetch: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static List<Texture2D> Hold(UiAssets assets, List<string> taken, List<Vector2?> sizes, Action<bool, string> Is)
    {
        var held = new List<Texture2D>();
        for (int i = 0; i < taken.Count; i++)
        {
            held.Add(assets.ImageFile(taken[i]));
            Is(held[i]?.GetSize() == sizes[i], $"{taken[i]}: the read-ahead texture differs from the plain read");
        }
        return held;
    }

    /// <summary>The hold and let-go halves, out of the async body: a Debug build keeps that body's temporaries until it returns.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void LetGo(UiAssets assets, string first, string other, Vector2? size, List<Texture2D> held, Action<bool, string> Is)
    {
        int heldCount = held.Count, live = assets.LiveImageCount;
        Is(live >= heldCount, $"{live} live images while {heldCount} are held");
        Is(Shared(assets, first, held), "a held texture was read again instead of shared");
        held.Clear();
        Collect();
        Is(assets.LiveImageCount >= heldCount, $"{assets.LiveImageCount} of {heldCount} recent images live after a collection");
        int before = assets.ImageArchiveReads, decodes = assets.ImageDecodes;
        Is(ReadSize(assets, first) == size && assets.ImageArchiveReads == before && assets.ImageDecodes == decodes,
            $"a recent image was read again after a collection ({assets.ImageArchiveReads - before} reads, {assets.ImageDecodes - decodes} decodes)");

        assets.RecentBudget = 0;
        Is(ReadSize(assets, other) != null, $"{other} loads");   // the next ImageFile trims the recent images to the budget
        Is(assets.RecentImageBytesHeld == 0, $"{assets.RecentImageBytesHeld} recent image bytes held past a 0 budget");
        Collect();
        Is(assets.LiveImageCount == 0, $"{assets.LiveImageCount} images still live after nothing holds them and the budget let them go");
        before = assets.ImageArchiveReads;
        Is(ReadSize(assets, first) == size && assets.ImageArchiveReads > before, "a let-go image was not read again from the archive");
    }

    static void Collect() { System.GC.Collect(); System.GC.WaitForPendingFinalizers(); System.GC.Collect(); }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static bool Shared(UiAssets assets, string entry, List<Texture2D> held) => assets.ImageFile(entry) == held[0];

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static Vector2? ReadSize(UiAssets assets, string entry) => assets.ImageFile(entry)?.GetSize();
}
