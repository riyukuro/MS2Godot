using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/atlas_setup.tscn) of the UI atlas cache's keys (<see cref="AtlasCache"/>), on a cache folder of
/// its own that starts empty, on the data MS2_DATA names (run it once on the restore data and once on GMS2 data).
/// <list type="bullet">
/// <item>The setup build writes one file per atlas above <see cref="ImageCache.DirectMost"/>, and takes away the files an earlier
/// version wrote for the others, once, and nothing beside them; a second setup pass finds every file current and builds none (the time of
/// each pass is printed: the first is the cost a library-only update used to charge every player, the second what it costs now).</item>
/// <item>The key names no assembly build (<see cref="AtlasCache.BuildPart"/>): a file whose key is the former shape (the module
/// version id of Ms2.Formats as the build), another form (<see cref="ImageCache.Version"/>) or other data (the config), a
/// torn file and a file with a damaged body are each built again by the setup pass, once, and the stale file is replaced, not
/// kept beside it (the folder holds one file per atlas throughout).</item>
/// <item>A data swap (another archive's config) builds every atlas once and leaves no file of the first data; swapping back
/// builds every atlas once again.</item>
/// <item>An update of the library alone: the Ms2.Formats build id is not in any file's key, so a changed build id changes no
/// key (the key function is called with the id of an assembly that is not the loaded one's: the same key).</item>
/// </list>
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class AtlasSetupCheck : Node
{
    readonly List<string> fails = new();
    string dir;
    PackSet packs;
    CacheStore store;
    string config;
    int atlases;

    public override void _Ready()
    {
        try
        {
            dir = Path.Combine(OS.GetUserDataDir(), "checks", $"atlas-setup-{System.Environment.ProcessId}");
            Directory.CreateDirectory(dir);
            packs = PackSet.Shared(Settings.DataDir);
            store = new CacheStore(dir);
            var gfx = Path.Combine(packs.DataDir, "Resource", "Gfx.m2d");
            config = AtlasCache.ConfigOf(UiCode.Stamps.Hash(gfx), UiCode.Stamps.Hash(Path.ChangeExtension(gfx, ".m2h")));
            Run();
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        Finish();
    }

    string[] Files() => Directory.GetFiles(dir, "atlas-*.bin");

    int Setup(string cfg, out double ms)
    {
        CacheStore.CheckBodies = true;
        var sw = Stopwatch.StartNew();
        try { int n = AtlasCache.BuildAll(packs, store, cfg, null); ms = sw.Elapsed.TotalMilliseconds; return n; }
        finally { CacheStore.CheckBodies = false; }
    }

    void Expect(string what, int built, int want, string cfg)
    {
        if (built != want) fails.Add($"{what}: {built} atlases built, {want} should");
        if (Files().Length != atlases) fails.Add($"{what}: {Files().Length} files, {atlases} should");
        if (Files().Any(f => CacheFile.KeyOf(f) is not { } k || k.Split('|') is not { Length: >= 3 } p || p[1] != AtlasCache.BuildPart || p[2] != cfg))
            fails.Add($"{what}: a file's key is not (piece | form | {cfg})");
    }

    void Run()
    {
        // what an earlier version kept of two atlases that are read from the archive now, and another client's file of one
        var small = packs.List("Resource/Gfx").Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) && packs.SizeOf("Resource/Gfx", n) <= ImageCache.DirectMost)
            .Select(n => packs.FindByFileName("Resource/Gfx", n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var n in small.Take(2)) store.Write(AtlasCache.Piece(n), AtlasCache.KeyOf(n, config), new byte[] { 1, 2, 3, 4 });
        var others = store.PathOf(AtlasCache.Piece(small[0]), AtlasCache.KeyOf(small[0], "another client's"));
        CacheFile.Write(others, AtlasCache.KeyOf(small[0], "another client's"), new byte[] { 1, 2, 3, 4 });
        atlases = 0;
        int first = Setup(config, out double firstMs);
        if (!File.Exists(others)) fails.Add("the setup pass took another client's file away");
        File.Delete(others);
        atlases = Files().Length;
        int large = packs.List("Resource/Gfx").Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)).Select(n => packs.FindByFileName("Resource/Gfx", n))
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() - small.Count;
        if (first == 0 || first != atlases || first != large) { fails.Add($"first setup pass: {first} built, {atlases} files, {large} atlases are large"); return; }
        int second = Setup(config, out double secondMs);
        Expect("second setup pass", second, 0, config);
        GD.Print($"atlas setup check: {atlases} atlases, {small.Count} others need no file; first pass built {first} in {firstMs / 1000:F1} s, a second pass (bodies checked) built {second} in {secondMs / 1000:F1} s");

        // the build id of Ms2.Formats is in no key: every file's key ends with the config and has no 12-hex module version id
        string mvid = typeof(CacheStore).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
        foreach (var f in Files())
            if (CacheFile.KeyOf(f)?.Contains(mvid) != false) fails.Add($"{Path.GetFileName(f)}'s key holds the build id or is unreadable");

        var files = Files();
        // each stale file keeps the current key's name (its header holds another key), as a file of another build or data would
        string[] stale = { "former", "form", "data", "torn", "body" };
        for (int i = 0; i < stale.Length; i++)
        {
            var f = files[i * 7 % files.Length];
            var key = CacheFile.KeyOf(f);
            var parts = key.Split('|', 3);
            switch (stale[i])
            {
                case "former": CacheFile.Write(f, $"{parts[0]}|{mvid},{mvid}|{parts[2]}", new byte[] { 1, 2, 3, 4 }); break;
                case "form": CacheFile.Write(f, $"{parts[0]}|{parts[1]}|{parts[2].Replace(",atlas" + ImageCache.Version, ",atlas" + (ImageCache.Version + 1))}", new byte[] { 1, 2, 3, 4 }); break;
                case "data": CacheFile.Write(f, $"{parts[0]}|{parts[1]}|0123456789abcdef,{parts[2]}", new byte[] { 1, 2, 3, 4 }); break;
                case "torn": { var b = File.ReadAllBytes(f); File.WriteAllBytes(f, b[..(b.Length / 2)]); break; }
                default: { var b = File.ReadAllBytes(f); b[^1] ^= 1; File.WriteAllBytes(f, b); break; }
            }
            int built = Setup(config, out _);
            Expect($"stale ({stale[i]})", built, 1, config);
            if (CacheFile.KeyOf(f) != key) fails.Add($"stale ({stale[i]}): the file was not replaced by the current key's");
            Expect($"after stale ({stale[i]})", Setup(config, out _), 0, config);
        }

        // a data swap builds every atlas once and leaves none of the first data
        string other = AtlasCache.ConfigOf("0123456789abcdef0123456789abcdef01234567", "89abcdef0123456789abcdef0123456789abcdef");
        Expect("data swap", Setup(other, out _), atlases, other);
        Expect("after data swap", Setup(other, out _), 0, other);
        Expect("swap back", Setup(config, out _), atlases, config);
        Expect("after swap back", Setup(config, out _), 0, config);
    }

    void Finish()
    {
        CacheStore.CheckBodies = false;
        try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (IOException e) { GD.Print("atlas setup check: the check's cache folder stays: " + e.Message); }
        GD.Print($"atlas setup check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
