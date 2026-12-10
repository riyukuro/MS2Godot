using Ms2.Formats.Pack;
using Ms2.Swf;
using NUnit.Framework;

namespace Ms2.Swf.Tests;

/// <summary>
/// SwfMovie.ParseLight over every movie of the player's Gfx.m2d: a light movie (the shared UI movie cache) keeps all an open
/// reads from it (code, imports, exports, symbol classes, images, font names and metrics, header) as the full parse reads
/// them, and holds none of what only a layout build reads. Skipped when MS2_DATA is not set.
/// </summary>
[DataFixture]
public class LightParseTests
{
    static PackSet Packs() => new(DataSets.Dir());

    static readonly CharKind[] LayoutKinds = { CharKind.Shape, CharKind.Sprite, CharKind.EditText, CharKind.Button, CharKind.StaticText, CharKind.MorphShape };

    static string Img(Character c) => $"{c.Id} {c.Kind} {c.TagCode} {c.ImageFile} {c.ImageWidth}x{c.ImageHeight} {c.AtlasImageId} {c.AtlasRect} {c.ExportName} {c.ClassName}";

    // the local part of UiAssets.ExportedImage: the first export or symbol class of that name, read as an image or nothing
    static string ExportedImage(SwfMovie m, string name)
    {
        foreach (var (id, n) in m.Exports.Concat(m.SymbolClasses))
        {
            if (!string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!m.Characters.TryGetValue(id, out var c)) return "none";
            if (c.Kind == CharKind.SubImage && m.Characters.TryGetValue(c.AtlasImageId ?? -1, out var atlas)) return $"{atlas.ImageFile} {c.AtlasRect}";
            if (c.Kind == CharKind.Image && c.ImageFile != null) return $"{c.ImageFile} {c.ImageWidth}x{c.ImageHeight}";
            return "none";
        }
        return "not found";
    }

    static string Metrics(FontData f) => $"{f.Name} {f.Bold} {f.Italic} {f.HasLayout} {f.EmSquare} {f.Ascent} {f.Descent} {f.Leading}";

    [Test]
    [GameData]
    public void EveryLightMovieKeepsWhatAnOpenReads()
    {
        var p = Packs();
        int n = 0, fonts = 0, images = 0, abc = 0, overlaps = 0;
        var bad = new List<string>();
        foreach (var e in p.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)))
        {
            byte[] b;
            SwfMovie full;
            try { b = p.Read("Resource/Gfx", e); full = SwfMovie.Parse(b); }
            catch (FormatException) { continue; }   // a pack-reader limitation (fonts_kr.gfx), as EveryMovieInGfxPackParses
            var light = SwfMovie.ParseLight(b);
            void Same<T>(string what, T a, T l) { if (!EqualityComparer<T>.Default.Equals(a, l)) bad.Add($"{e}: {what} {a} / {l}"); }
            Same("problems", 0, light.Problems.Count);
            Same("header", $"{full.Signature} {full.Version} {full.Stage} {full.FrameRate} {full.FrameCount} {full.Background?.Hex} {full.ActionScript3} {full.ExporterName} {full.ExporterVersion}",
                $"{light.Signature} {light.Version} {light.Stage} {light.FrameRate} {light.FrameCount} {light.Background?.Hex} {light.ActionScript3} {light.ExporterName} {light.ExporterVersion}");
            Same("root class", full.RootClass, light.RootClass);
            Same("imports", string.Join(";", full.Imports.Select(g => g.Url + ":" + string.Join(",", g.Assets))), string.Join(";", light.Imports.Select(g => g.Url + ":" + string.Join(",", g.Assets))));
            Same("exports", string.Join(",", full.Exports), string.Join(",", light.Exports));
            Same("symbol classes", string.Join(",", full.SymbolClasses), string.Join(",", light.SymbolClasses));
            Same("font names", string.Join(",", full.FontNames), string.Join(",", light.FontNames));
            Same("scenes", string.Join(",", full.Scenes), string.Join(",", light.Scenes));
            Same("abc", string.Join(",", full.AbcBlocks.Select(a => a.Name + ":" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(a.Data)))),
                string.Join(",", light.AbcBlocks.Select(a => a.Name + ":" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(a.Data)))));
            abc += full.AbcBlocks.Count;
            foreach (var c in full.Characters.Values)
            {
                light.Characters.TryGetValue(c.Id, out var lc);
                if (LayoutKinds.Contains(c.Kind))
                {
                    // an external image (1009) may share the id of a shape or sprite: the full parse puts its file on that
                    // character and keeps its kind; the light one keeps the same, without the definition
                    if (lc == null) { if (c.ImageFile != null) bad.Add($"{e}: {c.Kind} {c.Id} with image {c.ImageFile} missing"); continue; }
                    overlaps++;
                    Same("overlap " + c.Id, Img(c), Img(lc));
                    if (lc.Timeline != null || lc.Paths != null || lc.BitmapFills != null || lc.Text != null || lc.Button != null)
                        bad.Add($"{e}: {c.Kind} {c.Id} kept its definition");
                    continue;
                }
                if (lc == null) { bad.Add($"{e}: {c.Kind} {c.Id} missing"); continue; }
                if (c.Kind is CharKind.Image or CharKind.SubImage) { images++; Same("image", Img(c), Img(lc)); }
                if (c.Font != null)
                {
                    fonts++;
                    if (lc.Font == null) { bad.Add($"{e}: font {c.Id} missing"); continue; }
                    Same("font " + c.Id, Metrics(c.Font), Metrics(lc.Font));
                    Same("font glyphs " + c.Id, 0, lc.Font.Glyphs.Count);
                }
            }
            // the export lookup (UiAssets.ExportedImage reads the light movie): every exported name resolves to what the full
            // movie gives
            foreach (var (_, name) in full.Exports.Concat(full.SymbolClasses))
                Same("exported " + name, ExportedImage(full, name), ExportedImage(light, name));
            n++;
        }
        TestContext.WriteLine($"{n} movies, {abc} ABC blocks, {images} images, {fonts} fonts, {overlaps} image ids on a shape or sprite; {bad.Count} differences");
        Assert.That(n, Is.GreaterThan(400));
        Assert.That(fonts, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
    }

    // UiAssets.FontBytes: a font's TTF is built from a light parse with that font's glyphs only; it must be the TTF the full
    // parse gives, for every font of the library
    [Test]
    [GameData]
    public void EveryLibraryFontBuildsTheSameTtfFromALightParse()
    {
        var p = Packs();
        var b = p.Read("Resource/Gfx", p.FindByFileName("Resource/Gfx", "gfxfontlib.gfx"));
        var full = SwfMovie.Parse(b);
        var fonts = full.Characters.Values.Where(c => c.Font != null).ToList();
        Assert.That(fonts, Is.Not.Empty);
        foreach (var c in fonts)
        {
            var one = SwfMovie.ParseLight(b, c.Id);
            Assert.That(one.Characters[c.Id].Font.Glyphs, Has.Count.EqualTo(c.Font.Glyphs.Count), c.ClassName);
            Assert.That(TtfWriter.Build(one.Characters[c.Id].Font), Is.EqualTo(TtfWriter.Build(c.Font)), c.ClassName);
            // the other fonts of that parse stay without glyphs
            Assert.That(one.Characters.Values.Where(o => o.Font != null && o.Id != c.Id).All(o => o.Font.Glyphs.Count == 0), c.ClassName);
            TestContext.WriteLine($"{c.Id} {c.ClassName} {c.Font.Name}: {c.Font.Glyphs.Count} glyphs");
        }
    }

    // UiAssets.BuildFontBytes: TtfWriter.BuildClass picks the class's font from the library's light parse (no glyphs) and
    // builds the TTF the full parse gives; a class the library lacks gives null and leaves the library's file unread
    [Test]
    [GameData]
    public void EveryLibraryFontClassBuildsItsTtfFromTheLibrary()
    {
        var p = Packs();
        var b = p.Read("Resource/Gfx", p.FindByFileName("Resource/Gfx", "gfxfontlib.gfx"));
        var full = SwfMovie.Parse(b);
        var lib = SwfMovie.ParseLight(b);
        var classes = lib.Characters.Values.Where(c => c.Font != null && c.ClassName != null).Select(c => c.ClassName).Distinct().ToList();
        Assert.That(classes, Is.Not.Empty);
        foreach (var cls in classes)
        {
            var first = full.Characters.Values.First(c => c.Font != null && c.ClassName == cls);
            Assert.That(TtfWriter.BuildClass(lib, () => b, cls), Is.EqualTo(TtfWriter.Build(first.Font)), cls);
        }
        int reads = 0;
        Assert.That(TtfWriter.BuildClass(lib, () => { reads++; return b; }, "$NoSuchFontClass"), Is.Null);
        Assert.That(reads, Is.Zero);
    }

    [Test]
    [GameData]
    public void LightMovieReleasesItsRawAbcOnceParsed()
    {
        var p = Packs();
        var b = p.Read("Resource/Gfx", p.FindByFileName("Resource/Gfx", "uilogindialog.gfx"));
        var full = SwfMovie.Parse(b);
        var light = SwfMovie.ParseLight(b);
        Assert.That(light.AbcBlocks, Is.Not.Empty);
        var parsed = light.ParsedAbc();
        Assert.That(light.AbcBlocks, Is.Empty);
        Assert.That(light.ParsedAbc(), Is.SameAs(parsed));
        var names = full.ParsedAbc().SelectMany(a => Enumerable.Range(0, a.Abc.Instances.Length).Select(i => a.Name + ":" + a.Abc.ClassName(i))).ToList();
        Assert.That(parsed.SelectMany(a => Enumerable.Range(0, a.Abc.Instances.Length).Select(i => a.Name + ":" + a.Abc.ClassName(i))), Is.EqualTo(names));
        Assert.That(names, Is.Not.Empty);
        // a full movie keeps its raw blocks (a layout build reads them)
        Assert.That(full.AbcBlocks, Is.Not.Empty);
    }

    // a light movie handed to a layout build, as the root or as an import, fails loudly instead of building an empty window
    [Test]
    [GameData]
    public void LayoutBuildRefusesALightMovie()
    {
        var p = Packs();
        SwfMovie Read(string k, bool light) { var b = p.Read("Resource/Gfx", p.FindByFileName("Resource/Gfx", k + ".gfx")); return light ? SwfMovie.ParseLight(b) : SwfMovie.Parse(b); }
        Assert.That(SwfMovie.ParseLight(p.Read("Resource/Gfx", p.FindByFileName("Resource/Gfx", "uiinventorydialog.gfx"))).IsLight);
        Assert.Throws<ArgumentException>(() => LayoutJson.Build(Read("uiinventorydialog", true), "uiinventorydialog"));
        Assert.Throws<ArgumentException>(() => LayoutJson.Build(Read("uiinventorydialog", false), "uiinventorydialog", k => Read(k, true)));
        Assert.That(LayoutJson.Build(Read("uiinventorydialog", false), "uiinventorydialog", k => Read(k, false))["library"], Is.Not.Null);
    }
}
