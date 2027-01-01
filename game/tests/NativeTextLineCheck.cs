using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// One line of text as the native windows write it (<see cref="TextPainter"/>) beside the same line in a movie's text field
/// (<see cref="FieldText"/>), res://tests/native_text_line.tscn: Latin, Korean, Thai, Japanese, Chinese and mixed lines in the
/// interface's fonts, plain, with a drop shadow and with an outline, at a window's size of 100, 150 and 200 percent, at the larger
/// text size and shrunk again to a narrow field. Every pair stands at the same part of a pixel, so the two have to be the same
/// picture. <c>-- --out DIR</c> gets a picture per page. Quits with 1 when a line stands on another height, more than a pixel aside, or
/// when more than a twentieth of its box differs clearly. A line with letters the font lacks has to be as wide and as high only: a movie's
/// stands lower. <c>--part letters</c>: only the letters another font gives (<see cref="Letters"/>); <c>--part wrapped</c>: only
/// the centred and right-aligned texts of several lines (<see cref="Wrapped"/>); <c>--texts N</c>: these with N of the game's own
/// texts too, in the client's language. These are counted, not failed: a text that ends just at the field's edge breaks at another word in
/// a movie, which wraps with the engine's own widths.
/// </summary>
public partial class NativeTextLineCheck : Node2D
{
    static readonly Color Back = new(0.2f, 0.3f, 0.25f);
    const float W = 300, H = 30;

    static readonly (string Name, string Text)[] Lines =
    {
        ("latin", "Quick gyp 0123, jumps! (AV)"),
        ("korean", "\uac00\ub098\ub2e4 \uba54\uc774\ud50c \uc2dc\uc804 \uc911"),
        ("thai", "\u0e01\u0e33\u0e25\u0e31\u0e07\u0e23\u0e48\u0e32\u0e22 \u0e17\u0e35\u0e48\u0e19\u0e35\u0e48"),
        ("japanese", "\u30b9\u30ad\u30eb\u3092\u4f7f\u7528\u4e2d"),
        ("chinese", "\u6b63\u5728\u65bd\u653e\u6280\u80fd"),
        ("latin and korean", "Lv. 50 \uba54\uc774\ud50c (x3)"),
        ("latin and thai", "Lv. 50 \u0e17\u0e35\u0e48 (x3)"),
        ("korean and thai", "\uac00\ub098 \u0e17\u0e35\u0e48\u0e19\u0e35\u0e48"),
        ("digits", "1,234,567"),
        ("a sign no game font has", "\u2605 Star \u2192 2"),
    };

    static readonly (string Name, JsonArray Filters)[] Ways =
    {
        ("plain", null),
        ("shadow", new JsonArray(new JsonObject { ["type"] = "dropShadow", ["color"] = "#000000ff", ["blurX"] = 0.0, ["blurY"] = 0.0, ["angle"] = 0.785, ["distance"] = 1.0, ["strength"] = 1.0 })),
        ("outline", new JsonArray(new JsonObject { ["type"] = "glow", ["color"] = "#201008ff", ["blurX"] = 3.0, ["blurY"] = 3.0, ["strength"] = 10.0 })),
    };

    sealed partial class Painted : Node2D
    {
        public TextPainter Painter;
        public PaintStyle Style;
        public string Text;
        public Rect2 Field;
        DrawLayer layer;
        // as a window does it: into an item of its own, outside of the engine's drawing
        public override void _Ready()
        {
            layer = new DrawLayer(GetCanvasItem(), 0);
            Painter.Follow(this);
            var on = Painter.Fits(Style, Text, Field, Vector2.One) ? layer.Id : layer.Cut(TextPainter.TextRect(Field, Vector2.One));
            Painter.Draw(on, Style, Text, Field, Vector2.Zero, Vector2.One, Style.Color, layer.Pages);
            TextPainter.End();
        }
        public override void _ExitTree() => layer.Free();
    }

    readonly List<string> fails = new();
    int worst, pairs, off;

    static string Arg(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.Take(40)) GD.Print($"native text line: FAIL {f}");
        GD.Print($"native text line: {(fails.Count == 0 ? "PASS" : "FAIL")}, {pairs} lines, {off} stand off, at most {worst} pixels differ clearly, {fails.Count} failure(s)");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        GetTree().Root.Size = new Vector2I(1920, 1080);
        GetTree().Root.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;     // a unit is a pixel here
        RenderingServer.SetDefaultClearColor(Back);
        var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var scope = new UiScope(layout, assets);
        new Ms2.Avm2.Flash.Player(rt, layout).Start();
        if (Arg("--part") is null or "letters") await Letters(assets);
        if (Arg("--part") == "letters") return;
        foreach (float zoom in new[] { 1f, 1.5f, 2f })
            foreach (string font in new[] { "$Font_SD_Neo_1", "$Font_SD_Neo_3" })
                await Wrapped(rt, scope, assets, zoom, font);
        if (int.TryParse(Arg("--texts"), out int own))
        {
            var texts = GameTexts(assets, own);
            GD.Print($"native text line: {texts.Length} of the game's texts, {texts.Count(t => t.Contains('<'))} with tags");
            foreach (float zoom in new[] { 1f, 1.5f })
                foreach (string font in new[] { "$Font_SD_Neo_1", "$Font_SD_Neo_3" })
                    foreach (var page in texts.Chunk((int)(1080 / (130 * zoom)) * (int)(1920 / ((W + 10) * 2 * zoom)) / 6 * 6))
                        await Wrapped(rt, scope, assets, zoom, font, page);
        }
        if (Arg("--part") == "wrapped") return;
        foreach (int text in new[] { 100, 150 })
            foreach (float zoom in new[] { 1f, 1.5f, 2f })
                foreach (string font in new[] { "$Font_SD_Neo_1", "$Font_SD_Neo_3" })
                    foreach (var way in Ways)
                    {
                        // a narrow field shows what a larger text does that no longer fits: it is drawn smaller again
                        await Page(rt, scope, assets, text, zoom, font, way.Name, way.Filters, W);
                        // the interface drawn at the pixels of a larger screen: the engine rasters the glyphs larger
                        if (text == 100)
                        {
                            GetViewport().OversamplingOverride = 1.5f;
                            await Page(rt, scope, assets, text, zoom, font, way.Name, way.Filters, W);
                            GetViewport().OversamplingOverride = 0;
                        }
                        if (text > 100 && zoom != 1.5f) await Page(rt, scope, assets, text, zoom, font, way.Name, way.Filters, 110);
                    }
    }

    sealed partial class Block : Node2D
    {
        public TextPainter Painter;
        public PaintStyle Style;
        public string Text;
        public PhoneInk Phone;
        DrawLayer layer;
        public override void _Ready()
        {
            layer = new DrawLayer(GetCanvasItem(), 0);
            Painter.Follow(this);
            if (Phone != null)
            {
                // a phone's texts are never scaled: a larger one has a larger size
                float zoom = GetParent<Node2D>().Scale.X;
                Scale = Vector2.One / zoom;
                Phone.Draw(layer.Id, new Ms2.Ui.Phone.PhoneText(Text, (int)MathF.Round(Style.Size * zoom), 0xffe0a0, (int)(2 * zoom), (int)(15 * zoom)), Vector2.Zero, 1);
                return;
            }
            var block = Painter.Rich(Style, Text, W, null);
            Painter.Draw(layer.Id, Style, block, new Rect2(0, 0, W, H), Vector2.Zero, Style.Color, layer.Pages);
            TextPainter.End();
        }
        public override void _ExitTree() => layer.Free();
    }

    /// <summary>
    /// The letters of each language that the interface's fonts lack come from the system's font. A line with one of them stands where the
    /// same line without it stands, and an accented letter stands on the line of its plain one: every such Latin letter and up to eight
    /// others of each language, as a line, as a block and as a phone's text, at 100, 150 and 200 percent.
    /// </summary>
    async Task Letters(UiAssets assets)
    {
        var ts = TextServerManager.GetPrimaryInterface();
        var seen = new SortedSet<int>();
        var fonts = new[] { "$Font_SD_Neo_1", "$Font_SD_Neo_3" };
        var packs = assets.Packs;
        var xml = packs.List("Xml").ToArray();
        for (int lang = 0; lang < 8; lang++)
        {
            string dir = Ms2.Formats.Options.GameOptionLocale.StringDirectory(lang);
            var used = new Dictionary<int, int>();
            foreach (var e in xml.Where(e => e.StartsWith($"string/{dir}/", StringComparison.OrdinalIgnoreCase))) Count(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", e)));
            string own = "../translations/" + dir switch { "jp" => "ja", "cn" => "zh_Hans", "kr" => "ko", "pt" => "pt_BR", _ => dir } + ".resx";
            if (System.IO.File.Exists(own)) Count(System.IO.File.ReadAllText(own));
            foreach (string f in fonts)
            {
                var main = assets.FontFor(f).GetRids()[0];
                var none = used.Where(u => u.Key > 32 && !ts.FontHasChar(main, u.Key)).OrderByDescending(u => u.Value).Select(u => u.Key).ToArray();
                GD.Print($"native text line: {dir} {f}: {used.Count} signs, {none.Length} not in the font: {string.Join(" ", none.Take(40).Select(n => "U+" + n.ToString("X4")))}");
                int other = 0;
                foreach (int n in none) if (Plain(n) != 0 || other++ < 8) seen.Add(n);
            }

            void Count(string text) { foreach (var r in text.EnumerateRunes()) used[r.Value] = used.GetValueOrDefault(r.Value) + 1; }
        }
        foreach (string f in fonts)
            foreach (var rid in assets.FontFor(f).GetRids().Take(2))
                GD.Print($"native text line: {f}: {ts.FontGetName(rid)} letters end at " + string.Join(" ", "HxuEz".Select(c => $"{c} {Foot(ts, rid, c):0.0000}")));
        int most = 0, lines = 0;
        foreach (float zoom in new[] { 1f, 1.5f, 2f })
            foreach (string f in fonts)
                foreach (string kind in new[] { "line", "block", "phone", "field" })
                {
                    if (kind is "phone" or "field" && f != fonts[0]) continue;     // the phone's texts and the fields have one font
                    var hold = new Node2D { Scale = kind == "field" ? Vector2.One : new Vector2(zoom, zoom) };
                    AddChild(hold);
                    var (painter, ink) = (new TextPainter(assets), new PhoneInk(assets, _ => 1));
                    var cells = new List<(int Letter, int Size, Vector2I At, int First, int Second)>();
                    var cell = new Vector2I((int)(130 * zoom), (int)((H + 10) * zoom));        // an accent can stand over its field
                    int columns = 1920 / cell.X, i = 0;
                    foreach (int size in new[] { 12, 14, 18 })
                        foreach (int n in seen.Prepend('n'))
                        {
                            if ((i / columns + 1) * cell.Y > 1080) await Judge();
                            var at = new Vector2I(i % columns * cell.X, i / columns * cell.Y);
                            i++;
                            var style = new PaintStyle(new JsonObject { ["fontClass"] = f, ["size"] = (double)size, ["color"] = "#ffe0a0ff" }, null);
                            // a flat letter tells where the line is; the accented letter is held against its plain one
                            string plain = $"H   {(Plain(n) is not 0 and var p ? (char)p : 'n')}   ", text = plain + char.ConvertFromUtf32(n);
                            painter.Follow(hold);
                            if (kind == "field") hold.AddChild(TextField(text, (int)MathF.Round(size * zoom), at));
                            else hold.AddChild(kind == "line" ? new Painted { Painter = painter, Style = style, Text = text, Field = new Rect2(0, 0, W, H), Position = (Vector2)at / zoom + new Vector2(0, 10) }
                                : new Block { Painter = painter, Style = style, Text = text, Phone = kind == "phone" ? ink : null, Position = (Vector2)at / zoom + new Vector2(0, 10) });
                            cells.Add((n, size, at, (int)(painter.Width(style, "H ") * zoom) + (int)(2 * zoom), (int)(painter.Width(style, plain[..^1]) * zoom) + (int)(2 * zoom)));
                        }
                    await Judge();
                    RemoveChild(hold);
                    hold.QueueFree();

                    // a text field of the engine in a box of the same height, placed as our own windows place theirs
                    LineEdit TextField(string text, int px, Vector2I at)
                    {
                        var (font, none) = (assets.FontFor(f, false, 0, UiAssets.HalfSubpixel(px)), new StyleBoxEmpty());
                        var e = new LineEdit { Flat = true, Text = text };
                        foreach (string s in new[] { "normal", "focus", "read_only" }) e.AddThemeStyleboxOverride(s, none);
                        e.AddThemeFontOverride("font", font);
                        e.AddThemeFontSizeOverride("font_size", px);
                        e.AddThemeColorOverride("font_color", new Color("#ffe0a0"));
                        e.Size = new Vector2(W, H) * zoom;
                        e.Position = at + new Vector2(2 * zoom, 10 * zoom + MathF.Round(ink.FieldTop(e, font, px, H * zoom)));
                        return e;
                    }

                    async Task Judge()
                    {
                        await Frames(3);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var all = GetViewport().GetTexture().GetImage();
                        all.Convert(Image.Format.Rgb8);
                        if (Arg("--out") is { } dir) all.SavePng($"{dir}/letters-{kind}-{zoom * 100:0}-{f[^1]}.png");
                        var feet = new Dictionary<int, int>();
                        foreach (var (n, size, at, first, second) in cells)
                        {
                            lines++;
                            string name = $"U+{n:X4} as a {kind}, {f} {size}, window {zoom * 100:0} %";
                            Rect2I flat = InkOf(0, first), before = InkOf(first, second), after = InkOf(second, cell.X);
                            if (flat.Size.X == 0 || before.Size.X == 0) { fails.Add($"{name}: nothing is written"); continue; }
                            if (n == 'n') feet[size] = flat.End.Y;
                            else if (feet.TryGetValue(size, out int foot) && flat.End.Y != foot) fails.Add($"{name}: the line stands {flat.End.Y - foot} pixels lower than one without the letter");
                            if (kind == "field") continue;      // the engine draws a field's letters itself: only the place of its line is ours
                            if (Plain(n) == 0 || after.Size.X == 0) continue;
                            most = Math.Max(most, Math.Abs(after.End.Y - before.End.Y));
                            if (Math.Abs(after.End.Y - before.End.Y) > 1) fails.Add($"{name}: the letter ends {after.End.Y - before.End.Y} pixels under its plain one");

                            Rect2I InkOf(int from, int to)
                            {
                                using var part = all.GetRegion(new Rect2I(at + new Vector2I(from, 0), new Vector2I(to - from, cell.Y)));
                                return Ink(part.GetData(), part.GetSize());
                            }
                        }
                        cells.Clear();
                        i = 0;
                        foreach (var c in hold.GetChildren()) { hold.RemoveChild(c); c.QueueFree(); }
                    }
                }
        // what a text costs the first time it is shaped (it is kept after that), without and with letters of another font
        foreach (string words in new[] { "Handel und Gruesse", "H\u00e4ndel und Gr\u00fc\u00dfe" })
        {
            var painter = new TextPainter(assets);
            var style = new PaintStyle(new JsonObject { ["fontClass"] = fonts[0], ["size"] = 14.0, ["color"] = "#ffe0a0ff" }, null);
            for (int n = 0; n < 200; n++) painter.Width(style, words + " " + n);
            var (from, bytes) = (System.Diagnostics.Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
            for (int n = 1000; n < 3000; n++) painter.Width(style, words + " " + n);
            double us = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMicroseconds / 2000;
            GD.Print($"native text line: \"{words} 1000\" is shaped in {us:0.0} us, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 2000} bytes");
        }
        GD.Print($"native text line: {seen.Count} letters of another font in {lines} lines, a letter ends at most {most} pixels from its plain one");
    }

    /// <summary>The plain Latin letter of an accented one that has nothing under the line; 0 for any other sign.</summary>
    static int Plain(int n)
    {
        string d = char.ConvertFromUtf32(n).Normalize(System.Text.NormalizationForm.FormD);
        return d.Length == 2 && char.IsAsciiLetter(d[0]) && d[0] is not ('g' or 'j' or 'p' or 'q' or 'y' or 'Q') && d[1] is >= '\u0300' and <= '\u030C' ? d[0] : 0;
    }

    static float Foot(TextServer ts, Rid font, char c)
    {
        using var d = ts.FontGetGlyphContours(font, 1000, ts.FontGetGlyphIndex(font, 1000, c, 0));
        return d.TryGetValue("points", out var p) && p.AsVector3Array() is { Length: > 0 } pts ? pts.Max(v => v.Y) / 1000 : float.NaN;
    }

    async Task Page(Runtime rt, UiScope scope, UiAssets assets, int text, float zoom, string font, string way, JsonArray filters, float width)
    {
        Settings.TextSize = text;
        var hold = new Node2D { Scale = new Vector2(zoom, zoom) };
        AddChild(hold);
        var painter = new TextPainter(assets);
        var rows = new List<(string Name, bool Mixed, Rect2I Movie, Rect2I Ours)>();
        var main = assets.FontFor(font).GetRids()[0];
        int col = 0, row = 0, page = 0;
        var rooms = new List<Node>();
        foreach (float size in new[] { 11f, 12f, 14f, 18f })
            foreach (var (name, line) in Lines)
            {
                var def = new JsonObject { ["fontClass"] = font, ["size"] = (double)size, ["color"] = "#ffe0a0ff", ["align"] = row % 3 == 0 ? "left" : row % 3 == 1 ? "center" : "right",
                    ["initial"] = "", ["multiline"] = false, ["wordWrap"] = false, ["html"] = false, ["readOnly"] = true };
                var cell = new Vector2I((int)((W + 10) * 2 * zoom), (int)((H + 14) * zoom));
                if ((row + 1) * cell.Y > 1080) { row = 0; col++; }
                if ((col + 1) * cell.X > 1920) { await Judge(); col = row = 0; }
                var at = new Vector2I(col * cell.X, row * cell.Y + (int)(8 * zoom));
                var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
                var symbol = new JsonObject { ["bounds"] = new JsonObject { ["x"] = 0.0, ["y"] = 0.0, ["w"] = (double)width, ["h"] = (double)H }, ["text"] = def };
                tf.Symbol = symbol;
                tf.FromSymbol(symbol);
                tf.PlaceFilters = filters;
                tf.width = width;
                tf.height = H;
                tf.text = line;
                var movie = new FieldText(tf, scope) { Position = (Vector2)at / zoom };
                hold.AddChild(movie);
                float grown = text == 100 ? 1 : Ms2.Ui.Accessibility.TextSizePolicy.ComputeScale(text, size, width, H, assets.LineRatios(font).Height, false, false, false, false, "", "t", 1);
                var style = new PaintStyle(def, filters);
                var ours = new Painted { Painter = painter, Style = grown > 1.001f ? style.Sized(grown) : style, Text = line, Field = new Rect2(0, 0, width, H),
                    Position = (Vector2)at / zoom + new Vector2((W + 10), 0) };
                hold.AddChild(ours);
                rooms.Add(movie); rooms.Add(ours);
                Vector2I up = new(0, (int)(8 * zoom)), room = new((int)((width + 6) * zoom), cell.Y);
                rows.Add(($"{name}, {font} {size}, {way}, window {zoom * 100:0} %, raster {GetViewport().GetOversampling()}, text {text} %, field {width:0}",
                    line.EnumerateRunes().Any(r => r.Value > 32 && !TextServerManager.GetPrimaryInterface().FontHasChar(main, r.Value)), new Rect2I(at - up, room),
                    new Rect2I(at - up + new Vector2I((int)((W + 10) * zoom), 0), room)));
                row++;
            }
        await Judge();
        RemoveChild(hold);
        hold.QueueFree();

        async Task Judge()
        {
            await Frames(4);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var all = GetViewport().GetTexture().GetImage();
            all.Convert(Image.Format.Rgb8);
            if (Arg("--out") is { } dir) all.SavePng($"{dir}/{text}-{zoom * 100:0}-{GetViewport().GetOversampling() * 100:0}-{font[^1]}-{way}-{width:0}-{page++}.png");
            foreach (var (name, mixed, a, b) in rows)
            {
                using var p = all.GetRegion(a);
                using var q = all.GetRegion(b);
                pairs++;
                byte[] u = p.GetData(), v = q.GetData();
                int apart = 0;
                for (int i = 0; i + 2 < u.Length; i += 3)
                    if (Math.Max(Math.Abs(u[i] - v[i]), Math.Max(Math.Abs(u[i + 1] - v[i + 1]), Math.Abs(u[i + 2] - v[i + 2]))) > 24) apart++;
                Rect2I m = Ink(u, a.Size), n = Ink(v, b.Size);
                if (m.Size.X == 0 || n.Size.X == 0) { fails.Add($"{name}: nothing is written, {m} and {n}"); continue; }
                if (mixed)
                {
                    // the engine puts a movie's line with a letter of another font lower, a window's stays on its line (Letters): as wide, as high (not
                    // where the top of the field cuts both), never lower
                    if (Math.Abs(m.Position.X - n.Position.X) > 1 || Math.Abs(m.End.X - n.End.X) > 1 || Math.Abs(m.Size.Y - n.Size.Y) > 2 * zoom && m.Position.Y != n.Position.Y || n.End.Y > m.End.Y + 1)
                        fails.Add($"{name}: the movie's text covers {m}, ours {n}");
                    continue;
                }
                worst = Math.Max(worst, apart);
                bool same = m.Position.Y == n.Position.Y && m.End.Y == n.End.Y && Math.Abs(m.Position.X - n.Position.X) <= 1 && Math.Abs(m.End.X - n.End.X) <= 1;
                if (!same) off++;
                // a centred line of a larger window may stand half a pixel aside, which changes the edges of its letters only
                if (!same || apart > Math.Max(12, m.Area / 20)) fails.Add($"{name}: {apart} pixels differ, the movie's text covers {m}, ours {n}");
            }
            rows.Clear();
            foreach (var r in rooms) { hold.RemoveChild(r); r.QueueFree(); }
            rooms.Clear();
        }
    }

    /// <summary>
    /// Texts that break into several lines, centred and to the right: each line has to stand where the movie's field has it.
    /// The engine rounds the advances along a whole paragraph, so a later line is not as wide in it as by itself, which is how the
    /// field measures it.
    /// </summary>
    async Task Wrapped(Runtime rt, UiScope scope, UiAssets assets, float zoom, string font, string[] texts = null)
    {
        float High = texts == null ? 62 : 122, Row = High + 8;
        var hold = new Node2D { Scale = new Vector2(zoom, zoom) };
        AddChild(hold);
        var painter = new TextPainter(assets);
        var cells = new List<(string Name, Rect2I Movie, Rect2I Ours)>();
        var words = "The dragons came back when the dark did, and the soul of the maple world was their only hope of a long and quiet sleep".Split(' ');
        int rows = (int)(1080 / (Row * zoom)), columns = (int)(1920 / ((W + 10) * 2 * zoom)), n = 0;
        foreach (float size in new[] { 12f, 14f, 15f })
            foreach (string align in new[] { "center", "right" })
                for (int from = 0; from < (texts == null ? 4 : rows * columns / 6) && n < rows * columns; from++, n++)
                {
                    string line = texts != null ? texts[n % texts.Length] : string.Join(' ', words.Skip(from * 3).Take(13));
                    var def = new JsonObject { ["fontClass"] = font, ["size"] = (double)size, ["color"] = "#ffe0a0ff", ["align"] = align,
                        ["initial"] = "", ["multiline"] = true, ["wordWrap"] = true, ["html"] = true, ["readOnly"] = true };
                    var at = new Vector2(n / rows * (W + 10) * 2, n % rows * Row + 2);
                    var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
                    var symbol = new JsonObject { ["bounds"] = new JsonObject { ["x"] = 0.0, ["y"] = 0.0, ["w"] = (double)W, ["h"] = (double)High }, ["text"] = def };
                    tf.Symbol = symbol;
                    tf.FromSymbol(symbol);
                    tf.width = W;
                    tf.height = High;
                    tf.htmlText = line;
                    hold.AddChild(new FieldText(tf, scope) { Position = at });
                    hold.AddChild(new Block { Painter = painter, Style = new PaintStyle(def, null), Text = line, Position = at + new Vector2(W + 10, 0) });
                    Vector2I corner = (Vector2I)(at * zoom), room = (Vector2I)(new Vector2(W + 4, High) * zoom);
                    cells.Add(($"{align} {font} {size}, window {zoom * 100:0} %, \"{line}\"", new Rect2I(corner, room), new Rect2I(corner + new Vector2I((int)((W + 10) * zoom), 0), room)));
                }
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        if (Arg("--out") is { } dir) all.SavePng($"{dir}/wrapped-{zoom * 100:0}-{font[^1]}.png");
        int most = 0, aside = 0;
        foreach (var (name, a, b) in cells)
        {
            using var p = all.GetRegion(a);
            using var q = all.GetRegion(b);
            pairs++;
            byte[] u = p.GetData(), v = q.GetData();
            int apart = 0;
            for (int i = 0; i + 2 < u.Length; i += 3)
                if (Math.Max(Math.Abs(u[i] - v[i]), Math.Max(Math.Abs(u[i + 1] - v[i + 1]), Math.Abs(u[i + 2] - v[i + 2]))) > 24) apart++;
            most = Math.Max(most, apart);
            // a letter or two on the border between two parts of a pixel may take the other one; a line that is aside differs by hundreds
            if (apart <= 40 && Ink(v, b.Size).Size.X > 0) continue;
            aside++;
            string differs = $"{name}: {apart} pixels differ, the movie's text covers {Ink(u, a.Size)}, ours {Ink(v, b.Size)}";
            if (texts == null) fails.Add(differs);
            else GD.Print($"native text line: {differs}");
        }
        GD.Print($"native text line: {cells.Count} texts of several lines, {font}, window {zoom * 100:0} %: {aside} differ, at most {most} pixels");
        RemoveChild(hold);
        hold.QueueFree();
    }

    /// <summary>Texts of the game that need more than one line of the field, taken evenly from all of them.</summary>
    static string[] GameTexts(UiAssets assets, int count)
    {
        var all = new Ms2.Formats.World.GameStrings(assets.Packs, assets.Language).CommonTables().Common.OrderBy(r => r.Key, StringComparer.Ordinal)
            .Select(r => r.Value).Where(t => t is { Length: > 40 and < 160 } && t.Count(c => c == '\n') < 3 && !t.Contains("<img", StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();
        return all.Length <= count ? all : Enumerable.Range(0, count).Select(i => all[(long)i * all.Length / count]).ToArray();
    }

    static Rect2I Ink(byte[] p, Vector2I size)
    {
        int l = size.X, t = size.Y, r = -1, b = -1;
        for (int y = 0, i = 0; y < size.Y; y++)
            for (int x = 0; x < size.X; x++, i += 3)
            {
                if (Math.Abs(p[i] - Back.R8) + Math.Abs(p[i + 1] - Back.G8) + Math.Abs(p[i + 2] - Back.B8) < 60) continue;
                (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
            }
        return r < 0 ? default : new Rect2I(l, t, r - l + 1, b - t + 1);
    }
}
