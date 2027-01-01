using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The damage numbers and words drawn by the engine beside the movie's (<see cref="DamageText"/>): every look on several frames of
/// its ani, every damage font, the number formats, the gains, the colour vision palettes, numbers over one another, and numbers that
/// are on while the way of drawing changes.
/// Arguments: --out &lt;dir&gt; saves movie, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 300); --pages=kinds,fonts,forms,colours,heap,turn;
/// --as-played: with the colour matrix, the light and the moving coins, which the movies' way lacks (the pictures differ there).
/// --hdr: under the linear 2D of an HDR display. --scale 200: with that interface size, in percent.
/// </summary>
public sealed partial class DamageLookCheck : Node
{
    const string Crit = DamageTextNames.Critical, Normal = DamageTextNames.Normal, Recover = DamageTextNames.Recover;
    readonly List<string> fails = new();
    PackSet packs;
    UiAssets assets;
    Ms2.Formats.World.ClientConstants constants;

    static string Arg(string name)
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
            if (args[i] == name && i + 1 < args.Length) return args[i + 1];
            else if (args[i].StartsWith(name + "=")) return args[i][(name.Length + 1)..];
        return null;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) fails.Add("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
        foreach (var f in fails) GD.Print("damage look: FAIL " + f);
        GD.Print($"damage look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        packs = PackSet.Shared(Settings.DataDir);
        assets = FieldContents.Ui(packs);
        constants = Ms2.Ui.FeatureElements.Constants(packs);
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = new Vector2(8000, 5000) });
        AddChild(back);
        // the movies' way leaves out the colour matrix of the critical numbers and the light in the colours for the colour
        // blind (a black bar behind a miss), and holds the coins still: the engine's does all that
        // here to be compared; --as-played shows what a player sees
        Ui.DamageSigns.Plain = !OS.GetCmdlineUserArgs().Contains("--as-played");
        var pages = (Arg("--pages") ?? "kinds,fonts,forms,colours,heap,turn").Split(',');
        var fonts = packs.List("Resource/Gfx").Select(static n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant())
            .Where(static k => k.StartsWith("uidamagefont_") && int.TryParse(k["uidamagefont_".Length..], out _))
            .Select(static k => int.Parse(k["uidamagefont_".Length..])).Distinct().Order().ToArray();
        foreach (string s in (Arg("--sizes") ?? "1280x720,1920x1080").Split(','))
        {
            var n = s.Split('x').Select(int.Parse).ToArray();
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // the window's own pixels, as in the game
            if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--hdr") >= 0) SeenPicture.Linear(this);
            GetWindow().Size = new Vector2I(n[0], n[1]);
            UiScale.SetExtraScale(int.TryParse(Arg("--scale"), out int percent) ? percent : 100);
            await Frames(3);
            var window = GetViewport().GetVisibleRect().Size;
            if (window != new Vector2(n[0], n[1])) fails.Add($"the window is {window}, not {s}");
            if (pages.Contains("kinds"))
                foreach (int frame in new[] { 0, 3, 9, 20, 28 }) await Both($"{s}-kinds-{frame}", window, d => Put(d, window, Kinds(), 6, frame));
            if (pages.Contains("fonts"))
                foreach (string kind in new[] { Normal, Crit, DamageTextNames.Miss, DamageTextNames.Block })
                    await Both($"{s}-fonts-{kind.ToLowerInvariant()}", window, d => Put(d, window, Fonts(fonts, kind), 6, 8), fonts);
            if (pages.Contains("forms")) await Both(s + "-forms", window, d => Put(d, window, Forms(), 4, 8));
            if (pages.Contains("colours"))
                foreach (var mode in Enum.GetValues<ReadabilityOptions.ColourBlindMode>())
                    await Both($"{s}-colours-{mode.ToString().ToLowerInvariant()}", window, d => { d.ColourBlindForCheck(mode); Put(d, window, Colours(), 3, 8); });
            if (pages.Contains("heap")) await Both(s + "-heap", window, d => Heap(d, window));
            if (pages.Contains("turn")) await Both(s + "-turn", window, d => Put(d, window, Kinds(), 6, 12), null, true);
        }
    }

    sealed record Case(DamageLook Look, string Value, string Grade = "", string Icon = null, float Scale = 1, float Alpha = -1,
        ReadabilityOptions.DamageGradeBucket Bucket = ReadabilityOptions.DamageGradeBucket.None);

    static IEnumerable<Case> Kinds()
    {
        foreach (string target in new[] { DamageTextNames.User, DamageTextNames.Monster })
        {
            foreach (bool mine in new[] { true, false })
            {
                float alpha = mine ? -1 : 0.6f, scale = mine ? 1 : 0.8f;
                yield return new(DamageLook.For("", target, Normal, "", "", mine), mine ? "12345" : "67890", Scale: scale, Alpha: alpha);
                yield return new(DamageLook.For("", target, Crit, "", "", mine), mine ? "12345" : "67890", Scale: scale, Alpha: alpha);
                yield return new(DamageLook.For("", target, Recover, "", "", mine), mine ? "+12345" : "+67890", Scale: scale, Alpha: alpha);
                foreach (string word in new[] { DamageTextNames.Miss, DamageTextNames.Block })
                    yield return new(DamageLook.For(word, target, Normal, "", "", mine), word, Scale: scale, Alpha: alpha);
            }
            yield return new(DamageLook.For("", target, DamageTextNames.Exp), "+5280", DamageTextNames.Exp);
            yield return new(DamageLook.For("", target, DamageTextNames.Meso), "+750", DamageTextNames.Meso);
        }
        yield return new(DamageLook.For("", DamageTextNames.User, "RecoverCritical", "", "", true), "+2468");
    }

    static IEnumerable<Case> Fonts(int[] fonts, string kind)
    {
        bool word = kind is DamageTextNames.Miss or DamageTextNames.Block;
        for (int i = 0; i < fonts.Length; i++)
            yield return new(DamageLook.For(word ? kind : "", DamageTextNames.Monster, word ? Normal : kind, "", fonts[i].ToString(), true, true),
                word ? kind : i % 2 == 0 ? "12345" : "67890");
    }

    IEnumerable<Case> Forms()
    {
        var text = new char[64];
        foreach (var format in Enum.GetValues<DamageNumberFormat>())
            foreach (long value in new[] { 7, 1234, 98765, 1234567, 2345678901, 3456789012345 })
                foreach (int grade in new[] { 0, 1 })
                    yield return new(DamageLook.For("", grade == 0 && value < 9999 ? DamageTextNames.User : DamageTextNames.Monster, grade == 0 ? Normal : Crit, "", "", true),
                        new string(text, 0, DamageTextNames.ValueChars(value, grade, text, format)));
        yield return new(DamageLook.For("", DamageTextNames.User, Normal, "", "", true), "-1234");
        var kinds = new Ms2Godot.Net.ItemKinds(packs);
        int icons = 0;
        for (int id = 30000001; id < 30000400 && icons < 3; id++)
            if (kinds.IconPath(id) is { Length: > 0 } icon && DamageText.IconTexture(assets, icon) != null)
            {
                yield return new(DamageLook.ForItem("", DamageTextNames.User, DamageTextNames.Item), new string(text, 0, DamageTextNames.GainValueChars(3 + 40 * icons, 2, text)),
                    DamageTextNames.Item, icon);
                icons++;
            }
        if (icons == 0) fails.Add("no item with an icon was found");
    }

    static IEnumerable<Case> Colours()
    {
        foreach (int grade in new[] { 0, 1, 2, 3, 5 })
            foreach (bool pc in new[] { false, true })
            {
                string kind = DamageTextNames.ValueKind(grade);
                yield return new(DamageLook.For(kind, DamageTextNames.TargetKindName(DamageTextNames.TargetKind(pc), true), DamageTextNames.GradeName(grade), "", "", true),
                    kind.Length > 0 ? kind : (grade == 5 ? "+" : "") + "12345", Bucket: ReadabilityOptions.ClassifyDamageGrade(0, grade, pc), Scale: 1.35f);
            }
    }

    // the cases in rows over the window, all on one frame of their anis
    void Put(DamageText d, Vector2 window, IEnumerable<Case> cases, int columns, int frame)
    {
        var all = cases.Where(static c => c.Look.Glyphs != null).ToArray();
        int rows = (all.Length + columns - 1) / columns, at = 0;
        for (int i = 0; i < all.Length; i++)
        {
            var c = all[i];
            if (!d.FloatForCheck(c.Look, c.Value, c.Grade, c.Icon, c.Scale, c.Alpha, c.Bucket)) { fails.Add($"{c.Value} {c.Grade} {c.Look.Glyphs} {c.Look.Font}: not built"); continue; }
            // between the pixels, as numbers over heads are
            d.PoseForCheck(at++, frame, new Vector2(window.X * (i % columns + 0.4f) / columns, window.Y * (i / columns + 0.7f) / rows) + new Vector2(0.37f, 0.61f) * (i % 3));
        }
    }

    // numbers of all kinds over one another, older ones under newer ones of the same container
    void Heap(DamageText d, Vector2 window)
    {
        var all = Kinds().Where(static c => c.Look.Glyphs != null).ToArray();
        var random = new Random(7);
        float u = UiScale.For(window);
        for (int i = 0; i < 90; i++)
        {
            var c = all[random.Next(all.Length)];
            if (!d.FloatForCheck(c.Look, c.Value, c.Grade, null, c.Scale, c.Alpha)) { fails.Add("heap: not built"); return; }
            d.PoseForCheck(i, 2 + random.Next(20), new Vector2(200 + random.Next(700), 160 + random.Next(420)) * u);
        }
    }

    // one page drawn both ways and compared; turned: each is made in the other way first and drawn after the switch
    async Task Both(string name, Vector2 window, Action<DamageText> page, int[] fonts = null, bool turned = false)
    {
        var pictures = new Image[2];
        for (int form = 0; form < 2; form++)
        {
            Settings.OriginalInventory = turned ? form == 1 : form == 0;
            var d = new DamageText(assets, constants, window);
            AddChild(d);
            d.SetProcess(false);
            foreach (int font in fonts ?? [])
            {
                d.LoadDamageFont(font);
                for (int i = 0; i < 600 && !d.FontLoaded(font); i++) await Frames(1);
                if (!d.FontLoaded(font)) fails.Add($"{name}: font {font} is not read");
                for (int i = 0; i < 600 && !d.FontWordsRead(font); i++) await Frames(1);
                if (!d.FontWordsRead(font)) fails.Add($"{name}: the words of font {font} are not read");
            }
            page(d);
            if (turned)
            {
                await Frames(2);
                Settings.OriginalInventory = form == 0;
                HeadSigns.ShowAsChosen();
            }
            pictures[form] = await Drawn();
            if (form == 1 && d.GapForCheck is { } gap) fails.Add($"{name}: {gap}");
            RemoveChild(d);
            d.QueueFree();
            await Frames(2);
        }
        var (apart, lines, picture) = TargetBarLookDriver.Compare(pictures[0], pictures[1], true);
        int moved = Beyond(pictures[0], pictures[1]);
        GD.Print($"damage look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide; {moved} by more than a pixel's shift");
        if (moved > (int.TryParse(Arg("--allow"), out int allow) ? allow : 300)) fails.Add($"{name}: {moved} pixels differ");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(Directory.CreateDirectory(dir).FullName, name + ".png"));
        picture.Dispose();
        foreach (var p in pictures) p.Dispose();
    }

    /// <summary>The pixels of either picture outside the range the other one has within a pixel of the place: what a shift by less than
    /// a pixel does not explain.</summary>
    static int Beyond(Image one, Image two)
    {
        int w = one.GetWidth(), h = one.GetHeight(), count = 0;
        byte[] a = one.GetData(), b = two.GetData();
        bool Outside(byte[] p, byte[] q, int x, int y)
        {
            for (int c = 0; c < 3; c++)
            {
                int low = 255, high = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int v = q[((y + dy) * w + x + dx) * 3 + c];
                        (low, high) = (Math.Min(low, v), Math.Max(high, v));
                    }
                int at = p[(y * w + x) * 3 + c];
                if (at < low - 40 || at > high + 40) return true;
            }
            return false;
        }
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = (y * w + x) * 3;
                if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 40 && (Outside(a, b, x, y) || Outside(b, a, x, y))) count++;
            }
        return count;
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
