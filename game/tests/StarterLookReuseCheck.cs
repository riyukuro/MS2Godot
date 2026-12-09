using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/starter_look_reuse.tscn, game data) that a starter look built again does not read the item
/// files again. An offline character's body is dressed in its starter look at every avatar window open (PlayerLook.Build has
/// no server look), and the item reader behind the look is held weakly, so a full collection between two opens made the
/// second open parse the item and model files again (some 20 MB on KMS data, each open). The look is built, a full
/// collection runs, and the same look is built again: the second build must allocate under 256 KB, return the same items,
/// and hand out new item objects (callers set uids on them). Quits with 0 when all hold, else 1.
/// </summary>
public partial class StarterLookReuseCheck : Node
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var palettes = Look.ColorPalettes.Of(packs);
        var rows = new Dictionary<string, int> { ["HR"] = 3 };
        var fails = new List<string>();

        var (first, firstSkin) = Look.StarterLook.Build(packs, palettes, 1, 10, rows, 0);
        if (first.Count == 0) fails.Add("the female knight's starter look has no items");
        for (int i = 0; i < first.Count; i++) first[i].Uid = 2001 + i;

        System.GC.Collect(System.GC.MaxGeneration, System.GCCollectionMode.Forced, true, true);
        System.GC.WaitForPendingFinalizers();
        System.GC.Collect(System.GC.MaxGeneration, System.GCCollectionMode.Forced, true, true);

        long a0 = System.GC.GetAllocatedBytesForCurrentThread();
        var (again, againSkin) = Look.StarterLook.Build(packs, palettes, 1, 10, new Dictionary<string, int> { ["HR"] = 3 }, 0);
        long bytes = System.GC.GetAllocatedBytesForCurrentThread() - a0;

        if (bytes > 256 * 1024) fails.Add($"the second build after a collection allocated {bytes} bytes");
        if (!again.Select(i => (i.Id, i.Slot, i.Color)).SequenceEqual(first.Select(i => (i.Id, i.Slot, i.Color))))
            fails.Add("the second build returned other items");
        if (againSkin != firstSkin) fails.Add("the second build returned another skin colour");
        if (again.Any(i => i.Uid != 0) || again.Any(i => first.Contains(i))) fails.Add("the second build shares item objects with the first");

        GD.Print($"starter look reuse: {first.Count} items, second build {bytes} bytes");
        GD.Print($"starter look reuse: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
