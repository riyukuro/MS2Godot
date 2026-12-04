using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/atlas_readahead.tscn) of a dialog open's atlas read-ahead (<see cref="UiAssets.ReadAtlases"/>,
/// which MovieDialog asks right after the movie's layouts load):
/// <list type="bullet">
/// <item>a worker reads and decodes the atlases the layout names, at most <see cref="UiAssets.AtlasesWaiting"/> ahead of the
/// main thread; the first <see cref="UiAssets.Atlas"/> of each read one reads no cache file on the main thread (the former
/// shape read every atlas there) and makes the same pixels as a plain <see cref="AtlasCache.Load"/>;</item>
/// <item>an atlas made already is not read again, <see cref="UiAssets.DropAtlasReads"/> lets go of what no frame took (a later
/// Atlas of a dropped file reads it on the main thread, the same pixels), and MS2_UICACHE=off reads nothing ahead.</item>
/// </list>
/// The movie's atlas files are written first if missing (the setup step's files: same key, same bytes). Needs MS2_DATA (or
/// local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class AtlasReadAheadCheck : Node
{
    static readonly string[] Movies = { "uiemoticon", "uirevivaldialog", "uirewardnotify", "uiinventorydialog", "uiquestdialog", "uioptiondialog",
        "uicharacterinfodialog", "uiskilldialog", "uimaildialog", "uishopdialog", "uiworldmapdialog", "uisystemtext" };

    public override async void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var assets = new UiAssets(packs);
        var (store, config) = AtlasCache.StoreOf(packs);
        Is(store != null, "the pack set has an atlas store");

        // two movies with three or more atlases each, none shared
        var picked = new List<(string Movie, System.Text.Json.Nodes.JsonObject Layout, List<string> Files)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Movies)
        {
            if (picked.Count == 2) break;
            System.Text.Json.Nodes.JsonObject layout;
            try { layout = assets.LoadLayout(m); } catch (Exception) { continue; }
            // the atlases another picked movie names are made by then (not read again), so only this one's own count
            var files = Files(layout).Where(f => !used.Contains(f) && packs.FindByFileName("Resource/Gfx", f) != null).ToList();
            GD.Print($"atlas read-ahead: {m} names {files.Count} atlases of its own");
            if (files.Count < 3) continue;
            used.UnionWith(files);
            picked.Add((m, layout, files));
        }
        Is(picked.Count == 2, $"two movies with 3+ atlases ({picked.Count})");
        if (store == null || picked.Count < 2) { Finish(fails); return; }

        // the setup step's files for these atlases, and each one's pixels read on the main thread
        var entries = picked.SelectMany(p => p.Files).Select(f => packs.FindByFileName("Resource/Gfx", f)).ToList();
        var built = ImageCache.BuildAll(store, entries, AtlasCache.Piece, n => AtlasCache.KeyOf(n, config), n => packs.Read("Resource/Gfx", n), null,
            (n, e) => fails.Add($"{n}: not built ({e.Message})"));
        var plain = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in used)
            using (var img = AtlasCache.Load(packs, packs.FindByFileName("Resource/Gfx", f))) plain[f] = img?.GetData();
        Is(plain.Values.All(b => b != null), "every atlas loads");

        // the first movie: read ahead, at most AtlasesWaiting ahead of the main thread
        var (movie, first, files1) = picked[0];
        int mainBefore = UiAssets.AtlasMainReads;
        var reads = assets.ReadAtlases(first);
        Is(reads != null && reads.Files.Count == files1.Count, $"{movie}: {files1.Count} atlases to read ahead ({reads?.Files.Count})");
        if (reads == null) { Finish(fails); return; }
        int ahead = Math.Min(files1.Count, UiAssets.AtlasesWaiting);
        for (int i = 0; i < 600 && reads.Read < ahead; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(reads.Read == ahead, $"{movie}: the worker read {reads.Read} atlases before the main thread took one (cap {ahead})");
        for (int i = 0; i < files1.Count; i++)
        {
            var f = reads.Files[i].File;
            var tex = assets.Atlas(f);
            Is(tex != null && tex.GetImage().GetData().AsSpan().SequenceEqual(plain[f]), $"{f}: the read-ahead atlas's pixels differ from the plain read");
            Is(UiAssets.AtlasMainReads == mainBefore, $"{f}: the main thread read the cache file ({UiAssets.AtlasMainReads - mainBefore} reads)");
            // the worker goes on with the next one once one is taken
            for (int k = 0; k < 600 && i + 1 < files1.Count && reads.Files[i + 1].State < 2; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Is(reads.Taken == files1.Count, $"{movie}: every read atlas was taken ({reads.Taken} of {files1.Count})");
        UiAssets.DropAtlasReads(reads);
        Is(assets.ReadAtlases(first) == null, $"{movie}: atlases made already were read again");

        // the second movie: dropped before any is taken
        var (movie2, second, files2) = picked[1];
        var reads2 = assets.ReadAtlases(second);
        for (int i = 0; i < 600 && reads2 != null && reads2.Read < Math.Min(files2.Count, UiAssets.AtlasesWaiting); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        UiAssets.DropAtlasReads(reads2);
        int taken2 = reads2?.Taken ?? -1;
        mainBefore = UiAssets.AtlasMainReads;
        var f2 = reads2?.Files[0].File ?? files2[0];
        var t2 = assets.Atlas(f2);
        Is(reads2 != null && reads2.Files.Count == files2.Count && taken2 == 0 && UiAssets.AtlasMainReads == mainBefore + 1,
            $"{movie2}: a dropped read-ahead was taken or not read on the main thread ({reads2?.Files.Count} named, {taken2} taken)");
        Is(t2 != null && t2.GetImage().GetData().AsSpan().SequenceEqual(plain[f2]), $"{f2}: the main thread's read differs");

        // MS2_UICACHE=off: no read-ahead (the archive is read as before)
        var was = System.Environment.GetEnvironmentVariable("MS2_UICACHE");
        System.Environment.SetEnvironmentVariable("MS2_UICACHE", "off");
        Is(assets.ReadAtlases(second) == null, "MS2_UICACHE=off read ahead");
        System.Environment.SetEnvironmentVariable("MS2_UICACHE", was);

        GD.Print($"atlas read-ahead: {picked[0].Movie} {files1.Count} and {movie2} {files2.Count} atlases, {built.Done} files written");
        Finish(fails);
    }

    static IEnumerable<string> Files(System.Text.Json.Nodes.JsonObject layout)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<System.Text.Json.Nodes.JsonNode> images = (layout["images"] as System.Text.Json.Nodes.JsonArray ?? new()).AsEnumerable();
        if (layout["library"] is System.Text.Json.Nodes.JsonObject lib)
            foreach (var (_, v) in lib) images = images.Concat(v?["images"] as System.Text.Json.Nodes.JsonArray ?? new());
        foreach (var n in images)
            if (n?["file"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var f) && f.Length > 0 && seen.Add(f)) yield return f;
    }

    void Finish(List<string> fails)
    {
        GD.Print($"atlas read-ahead: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
