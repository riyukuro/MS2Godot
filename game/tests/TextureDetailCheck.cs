using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/texture_detail.tscn) of the texture detail option on the game's own files
/// (<see cref="TextureDetail"/>):
/// <list type="bullet">
/// <item>at Reduced, a model picture that can lose its largest level loads at half its width and height, with the level
/// count one less; faces, effects and small pictures load as at Full;</item>
/// <item>the lobby has the full pictures at either setting, and Full after Reduced gives the full ones again;</item>
/// <item>a map's builder keeps its detail over a map change;</item>
/// <item>a picture a player made (the look of a shirt or a sign) stays full at Reduced.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class TextureDetailCheck : Node
{
    readonly List<string> fails = new();
    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override async void _Ready()
    {
        string set = System.Environment.GetEnvironmentVariable("MS2_TEXTURE_DETAIL");
        try { Pictures(); AcrossAMapChange(); await PlayerPicture(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        finally { Choose(set); }
        GD.Print($"texture detail: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static void Choose(string value)
    {
        System.Environment.SetEnvironmentVariable("MS2_TEXTURE_DETAIL", value);
        Settings.ReloadFromDisk();
    }

    /// <summary>A field starts with this setting: a new builder, as each field has.</summary>
    static ModelBuilder Begin(PackSet packs, string value, bool lobby = false)
    {
        Choose(value);
        TextureDetail.FieldBegins(lobby);
        return new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
    }

    void Pictures()
    {
        const string effects = "Resource/Model/Effect";
        var packs = PackSet.Shared(Settings.DataDir);
        var all = packs.List(ModelBuilder.TextureArchive).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)).ToList();
        // a spread over the whole archive, and every face kind the data has
        var picked = all.Where((_, i) => i % Math.Max(1, all.Count / 300) == 0)
            .Concat(all.Where(n => n.Contains("face", StringComparison.OrdinalIgnoreCase)).Where((_, i) => i % 40 == 0))
            .Distinct().Select(n => (Archive: ModelBuilder.TextureArchive, Entry: n))
            .Concat(packs.List(effects).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)).Where((_, i) => i % 100 == 0).Select(n => (Archive: effects, Entry: n)))
            .ToList();
        int halved = 0, faces = 0, fx = 0, small = 0;
        var full = Begin(packs, "full");
        var sizes = picked.Select(p => Size(full.TextureEntry(p.Archive, p.Entry))).ToList();
        var lobby = Begin(packs, "reduced", lobby: true);
        for (int i = 0; i < picked.Count; i += 10)
            Expect(Size(lobby.TextureEntry(picked[i].Archive, picked[i].Entry)) == sizes[i], $"{picked[i].Entry}: not full in the lobby");
        var reduced = Begin(packs, "reduced");
        Expect(TextureDetail.Reduced, "Reduced is not in force");
        for (int i = 0; i < picked.Count; i++)
        {
            var (archive, entry) = picked[i];
            bool can = DdsTopLevel.TopBytes(packs.Read(archive, entry)) > 0;
            bool half = can && TextureDetailOptions.Halves(archive, entry);
            if (half) halved++; else if (can && archive == effects) fx++; else if (can) faces++; else small++;
            var got = Size(reduced.TextureEntry(archive, entry));
            Expect(got == (half ? (sizes[i].W / 2, sizes[i].H / 2, sizes[i].Levels - 1) : sizes[i]), $"{archive}/{entry}: {got} at Reduced, {sizes[i]} at Full, {(half ? "should be halved" : "should stay")}");
        }
        Expect(halved > 0 && faces > 0 && fx > 0 && small > 0, "a kind of picture is missing from the sample");
        var back = Begin(packs, "full");
        for (int i = 0; i < picked.Count; i += 10)
            Expect(Size(back.TextureEntry(picked[i].Archive, picked[i].Entry)) == sizes[i], $"{picked[i].Entry}: not full after going back");
        GD.Print($"texture detail check: {picked.Count} pictures: {halved} halved; kept full: {faces} faces, {fx} effects, {small} small ones or ones without levels");
    }

    /// <summary>A map's builder goes on with its own detail when the next map has the other one: a worker of the old map that
    /// ends late has a key and pixels that fit each other, and the new map's picture is its own.</summary>
    void AcrossAMapChange()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        string entry = packs.List(ModelBuilder.TextureArchive).First(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)
            && TextureDetailOptions.Halves(ModelBuilder.TextureArchive, n) && DdsTopLevel.TopBytes(packs.Read(ModelBuilder.TextureArchive, n)) > 0);
        int Width(ModelBuilder b) { using var img = b.DecodeOffThread(ModelBuilder.TextureArchive, entry); return img?.GetWidth() ?? 0; }
        foreach (var (first, next) in new[] { ("reduced", "full"), ("full", "reduced") })
        {
            var old = Begin(packs, first);
            string key = old.TextureKey(ModelBuilder.TextureArchive, entry);
            int width = Width(old);
            var now = Begin(packs, next);
            Expect(old.TextureKey(ModelBuilder.TextureArchive, entry) == key && Width(old) == width, $"{entry}: the {first} map's builder changed with the {next} map");
            Expect(now.TextureKey(ModelBuilder.TextureArchive, entry) != key && Width(now) == (first == "full" ? width / 2 : width * 2), $"{entry}: the {next} map took the {first} map's picture");
        }
    }

    static (int W, int H, int Levels) Size(Texture2D t)
    {
        if (t == null) return default;
        using var img = t.GetImage();
        return (t.GetWidth(), t.GetHeight(), img == null ? -1 : img.GetMipmapCount());
    }

    async Task PlayerPicture()
    {
        const int side = 512;
        Begin(PackSet.Shared(Settings.DataDir), "reduced");
        Expect(TextureDetail.Reduced, "Reduced is not in force for the player's picture");
        // a look of 512 x 512 with four levels, as the design upload writes one: large enough to be halved, were it a model picture
        int bytes = 0;
        for (int l = 0; l < 4; l++) bytes += (side >> l) * (side >> l);
        byte[] dds = UgcUploadFormat.BuildDds(side, side, 4, dxt5: true, new byte[bytes]);
        Expect(DdsTopLevel.TopBytes(dds) > 0, "the made look could not be halved, so it shows nothing");
        string key = $"item/ms2/01/1/{System.Environment.ProcessId}9001.m2u";
        string name = CubeLooks.FileName(key), file = ProjectSettings.GlobalizePath(ProfileImageService.ItemDir + name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, UgcUploadFormat.CompressZlib(dds));
        try
        {
            ProfileImageService.Attach(this);
            ProfileImageService.ReleaseLooks();
            ProfileImageService.Looks.Host = "";
            ProfileImageService.Looks.Download(key, 0);
            Texture2D look = null;
            for (int i = 0; i < 240 && look == null; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                look = ProfileImageService.LookTexture(name);
            }
            Expect(look != null && look.GetWidth() == side && look.GetHeight() == side, $"a player's picture is {look?.GetWidth()} x {look?.GetHeight()} at Reduced, not {side}");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
}
