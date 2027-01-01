using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The chat balloons and the profile pictures drawn by the engine beside their movies (<see cref="PopupSigns"/>): every skin with short and
/// long texts, with and without a picture, then balloons that came, stand and go, one frame after the other. Both forms are worked by the
/// same controllers with the same calls. The movie leaves the playing parts of a skin at their first frame, so the engine's stand there too.
/// Arguments: --out &lt;dir&gt; saves movie, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 60).
/// --hdr: under the linear 2D of an HDR display. --scale 200: with that interface size, in percent.
/// </summary>
public sealed partial class BalloonLookCheck : Node
{
    static readonly string[] Texts =
    {
        "Hi", "I sell potions, elixirs and old maps. Have a look around before you leave for the mountains.", "",
        "One\nTwo\nThree\nFour\nFive\nSix\nSeven", "a<b> &amp; \"c\" <font color='#ff0000'>red</font>",
        "\uc548\ub155\ud558\uc138\uc694 \ubaa8\ud5d8\uac00\ub2d8, \uc624\ub298\uc740 \ub0a0\uc528\uac00 \ucc38 \uc88b\ub124\uc694.",
        "\u5192\u9669\u5c9b\u73a9\u5bb6\u4f60\u597d\uff0c\u4eca\u5929\u5929\u6c14\u771f\u4e0d\u9519\u3002\u6211\u4eec\u53bb\u7ad9\u53f0\u5427\u3002", "\u0e2a\u0e27\u0e31\u0e2a\u0e14\u0e35 J\u00f6rg \u00c9lan\u00e7on",
    };
    string[] skins, images, icons;
    string standard;
    readonly List<string> fails = new();
    PackSet packs;
    UiAssets assets;
    GameTables tables;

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
        if (Ms2Godot.Ui.Native.HeadSignArt.TakenUnread is { Count: > 0 } unread) fails.Add("a frame took pictures that were not read yet: " + string.Join(", ", unread));
        foreach (var f in fails) GD.Print("balloon look: FAIL " + f);
        GD.Print($"balloon look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
        packs = PackSet.Shared(Settings.DataDir);
        assets = FieldContents.Ui(packs);
        tables = GameTables.Shared(packs, GameOptions.StringLanguage);
        NameSignArt.Still = 0;
        Ui.Native.LetterLine.AsTheMovies = true;
        var entry = packs.List("Resource/Gfx").First(e => Path.GetFileNameWithoutExtension(e).Equals("uipopupimageballoon", StringComparison.OrdinalIgnoreCase));
        var lib = Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", entry));
        const string plain = "imageballoon_balloon_";
        skins = lib.Exports.Values.Concat(lib.SymbolClasses.Values).Where(c => c.StartsWith(plain)).Select(c => c[plain.Length..])
            .Distinct().OrderBy(c => c).Prepend("").Append("missing").ToArray();
        images = packs.List("Resource/Image").Where(e => e.Contains("portrait", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e).Take(12).Select(e => "./Data/Resource/Image/" + e).ToArray();
        icons = packs.List("Resource/Image").Where(e => e.StartsWith("skill/icon/", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e).Take(20).Select(e => "./Data/Resource/Image/" + e).ToArray();
        standard = tables.CommonResource("DEFAULT_PROFILE_IMAGE_PATH");
        GD.Print($"balloon look: {icons.Length} icons, the standard picture {standard}");
        GD.Print($"balloon look: {skins.Length} skins, {images.Length} pictures, the first {images.FirstOrDefault()}");
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = new Vector2(8000, 5000) });
        AddChild(back);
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
            int each = Columns(window) * Rows(window);
            for (int from = 0; from < skins.Length; from += each)
            {
                int first = from;
                await Both($"{s}-skins{from}", window, (l, w, e) => Balloons(l, w, e, i => first + i < skins.Length
                    ? (skins[first + i], Texts[(first + i) % Texts.Length], (first + i) % 3 == 2 ? "" : images[i % images.Length], 40, 0) : null));
            }
            // the ages of the balloons in their coming (1..15) and their going (16..27); a text that grows or shrinks stands on other parts of a
            // pixel in the two forms, which is allowed for on this page and the next
            await Both(s + "-ages", window, (l, w, e) => Balloons(l, w, e, i => ("", "Age", images[0], i < 15 ? i + 1 : 60, i < 15 ? 0 : i - 14)), 300);
            await Both(s + "-crowd", window, (l, w, e) => Balloons(l, w, e, i => (skins[i % skins.Length], Texts[i % Texts.Length], images[i % images.Length], 60 - i, 0), true), 2600);
            // emoticons said in the chat, alone and after words; the movie puts the picture on another part of a pixel, which shows most at the small size
            var said = tables.ChatEmoticonData.Emoticons.OrderBy(e => e.Id).Take(12).Select((e, i) =>
                $"{(i % 3 == 1 ? "Look " : "")}<img src='img://emoticon:{e.Id}' vspace='{e.VSpace}' {(e.Width != 0 || e.Height != 0 ? $"width='{e.Width}' height='{e.Height}'" : "")} />").ToArray();
            if (said.Length == 0) fails.Add("no emoticons");
            else await Both(s + "-emoticons", window, (l, w, e) => Balloons(l, w, e, i => i < said.Length ? ("", said[i], images[i % images.Length], 40, 0) : null), 1900);
            await Both(s + "-profiles", window, Profiles);
            await Both(s + "-effects", window, Effects);
            await Held();
        }
        await Again();
    }

    const float Wide = 250, High = 230;
    static int Columns(Vector2 window) => Math.Max(1, (int)(window.X / UiScale.For(window) / Wide));
    static int Rows(Vector2 window) => Math.Max(1, (int)(window.Y / UiScale.For(window) / High));

    // each page: puts the gauges on the layer in one of the two forms and brings them to the frame that is compared
    async Task Both(string name, Vector2 window, Func<CanvasLayer, Vector2, bool, IEnumerable<int>> page, int moving = 0)
    {
        var pictures = new Image[2];
        for (int form = 0; form < 2; form++)
        {
            var layer = new CanvasLayer { Offset = UiScale.MovieOrigin };
            AddChild(layer);
            foreach (int frames in page(layer, window, form == 1)) await Frames(frames);
            pictures[form] = await Drawn();
            RemoveChild(layer);
            layer.QueueFree();
            await Frames(2);
        }
        var (apart, lines, picture) = TargetBarLookDriver.Compare(pictures[0], pictures[1], true);
        GD.Print($"balloon look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (apart > (int.TryParse(Arg("--allow"), out int allow) ? allow : (60 + moving * window.X * window.Y / (1280 * 720)) * UiScale.ExtraScalePercent / 100)) fails.Add($"{name}: {apart} pixels differ");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
        picture.Dispose();
        foreach (var p in pictures) p.Dispose();
    }

    // balloons that opened "age" frames before the picture and were closed "closed" frames before it (0: never)
    IEnumerable<int> Balloons(CanvasLayer layer, Vector2 window, bool engine, Func<int, (string Skin, string Text, string Image, int Age, int Closed)?> of, bool crowd = false)
    {
        float u = UiScale.For(window);
        var c = new ChatBalloonController { ProgressiveLoading = false, Duration = 600_000, IsUpperTarget = id => crowd && id % 7 == 3 };
        MovieDialog movie = null;
        BalloonSigns signs = null;
        if (engine)
        {
            signs = new BalloonSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(crowd ? u : u * 0.7f);     // the crowd's are of every age: their clips could not be painted again at one frame
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
            // the players who wear the gems came before they said anything
            else foreach (string skin in skins.Where(k => k.Length > 0 && signs.Art.Named(k)))
            {
                signs.Worn(skin);
                int wait = 600;
                while (signs.Art.MadeOf(skin) == null && --wait > 0) yield return 1;
                if (wait > 0) continue;
                fails.Add($"skin {skin} is not made ahead");
                break;
            }
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
            // the client knows the size of an img:// picture when the text is set (TextField::ProcessImageTags); our runtime takes it for 0
            var exported = movie.Player.ExportedImageSize;
            movie.Player.ExportedImageSize = (of, name) => assets.ProtocolImage(name) is { } picture ? (picture.GetWidth(), picture.GetHeight()) : exported?.Invoke(of, name);
        }
        int columns = Columns(window), count = columns * Rows(window) * (crowd ? 3 : 1);
        (float, float)? At(ChatBalloonController.Actor a)
        {
            int i = a.ObjectId - 1;
            return crowd ? (150 + i * 97 % (int)(window.X / u - 300) + 0.35f, 190 + i * 61 % (int)(window.Y / u - 220) + 0.15f)
                : (Wide / 2 + i % columns * Wide + 0.35f, High - 15 + i / columns * High + 0.15f);
        }
        var balloons = new ChatBalloonController.Entity[count];
        for (int tick = 60; tick > 0; tick--)
        {
            // the interface gets its size while they stand
            if (tick == 8)
            {
                if (engine) NameSignArt.Still = 40;     // the skins are painted again: at the frame they opened with
                signs?.Rescale(u);
            }
            for (int i = 0; i < count; i++)
            {
                if (of(i) is not { } b) continue;
                if (tick == b.Age)
                {
                    var e = balloons[i] = c.NpcBalloon(new ChatBalloonController.Actor { ObjectId = i + 1, IsNpc = true, ActorAdded = true, Portrait = b.Image });
                    ChatBalloonController.SetText(e, b.Text);
                    ChatBalloonController.SetSkin(e, b.Skin);
                    c.Start(e);
                }
                if (tick == b.Closed) c.Stop(balloons[i]);
            }
            if (engine) NameSignArt.Still = tick;       // the clips inside a skin stand where the movie has brought them by the end
            c.Process(At);
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        NameSignArt.Still = -1;
        if (signs?.Gap is { } gap) fails.Add("balloons: " + gap);
        yield return 45;    // the pictures are read by the worker
    }

    // profile pictures of every age; some are closed before they open, twice, or opened again while they go
    IEnumerable<int> Profiles(CanvasLayer layer, Vector2 window, bool engine)
    {
        const int count = 60;
        float u = UiScale.For(window);
        var c = new PopupProfileImageController { LifeTime = 600_000, IsUpperTarget = id => id == 9 };
        MovieDialog movie = null;
        ProfileSigns signs = null;
        if (engine)
        {
            signs = new ProfileSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        int columns = (int)(window.X / u / 100);
        (float, float, float)? At(PopupProfileImageController.Actor a) => (55 + a.ObjectId % columns * 100.35f, 100 + a.ObjectId / columns * 105.15f, 0);
        var all = new PopupProfileImageController.Entity[count];
        for (int tick = 60; tick > 0; tick--)
        {
            // the interface gets its size while they stand
            if (tick == 8) signs?.Rescale(u);
            for (int i = 0; i < count; i++)
            {
                int age = i < 14 ? i + 1 : 40, closed = i is >= 14 and < 28 ? i - 13 : 0;
                if (tick == age)
                {
                    all[i] = c.ProfileOf(new PopupProfileImageController.Actor
                    {
                        ObjectId = i, CharacterId = i + 1, Dead = i % 4 == 3, ImagePath = i % 5 == 4 ? standard : images[i % images.Length],
                    });
                    if (i >= 50) CloseIt(all[i]);
                }
                bool again = i is >= 28 and < 40;
                if (tick == closed || again && (tick is 20 or 14)) CloseIt(all[i]);
                if (again && i % 2 == 0 && tick == 10 - (i - 28) / 2)
                {
                    all[i].Actor.ImagePath = i % 4 == 0 ? images[(i + 5) % images.Length] : i % 6 == 0 ? standard : all[i].Actor.ImagePath;
                    c.Start(all[i]);
                }
            }
            c.Process(At);
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("profiles: " + gap);
        yield return 45;

        void CloseIt(PopupProfileImageController.Entity e)
        {
            if (e.Sign != null) e.Sign.Close();
            else c.Host.Invoke(e.Clip, "close");
        }
    }

    // the icons of effects: some are given another icon, are out of sight for a while or stay hidden
    IEnumerable<int> Effects(CanvasLayer layer, Vector2 window, bool engine)
    {
        const int count = 40;
        float u = UiScale.For(window);
        long now = 0;
        var c = new BuffBalloonController { TickMs = () => now };
        MovieDialog movie = null;
        EffectBalloonSigns signs = null;
        if (engine)
        {
            signs = new EffectBalloonSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        int columns = (int)(window.X / u / 125), tick = 40;
        (float, float, float)? At(BuffBalloonController.Actor a) =>
            a.ObjectId % 8 == 5 && tick is > 5 and < 20 || a.ObjectId % 8 == 6 && tick < 9 ? null : (65 + a.ObjectId % columns * 125.35f, 130 + a.ObjectId / columns * 115.15f, 0);
        var all = new BuffBalloonController.Entity[count];
        if (engine) NameSignArt.Still = 40;
        for (; tick > 0; tick--)
        {
            if (tick == 8) signs?.Rescale(u);
            for (int i = 0; i < count; i++)
            {
                if (tick == 40) (all[i] = c.BalloonOf(new BuffBalloonController.Actor { ObjectId = i })).Show(i, icons[i % icons.Length], 600_000);
                if (tick == 12 && i % 8 == 3) all[i].Show(i, icons[(i + 5) % icons.Length], 600_000);
                if (tick == 7 && i % 8 == 4) all[i].Hide(i);
            }
            // the clips of the ones that come back held their frame for the 14 steps they were away
            if (engine && tick == 5) NameSignArt.Still = 40 - 14;
            c.Process(At);
            if (engine) NameSignArt.Still = 40;
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
            now += 16;
        }
        if (signs?.Gap is { } gap) fails.Add("effects: " + gap);
        yield return 45;
        NameSignArt.Still = -1;
    }

    // the playing clips of an icon wait while it is out of sight
    async Task Held()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        EffectBalloonSign sign = null;
        var signs = new EffectBalloonSigns(layer, assets, _ => { });
        signs.Start();
        while (signs.Unread) await Frames(1);
        sign = signs.New();
        ((Ms2.Ui.Hud.IEffectBalloonSign)sign).Open(icons[0]);
        sign.SetVisible(true);
        double began = sign.Began;
        sign.SetVisible(false);
        ulong from = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - from < 250) await Frames(1);
        sign.SetVisible(true);
        double later = sign.Began - began, away = (Time.GetTicksMsec() - from) / 1000.0;
        if (Math.Abs(later - away) > 0.05) fails.Add($"an icon away for {away:0.00} s goes on as if it were {later:0.00} s");
        layer.QueueFree();
        await Frames(2);
    }

    // the balloons after a skin's first one: its pictures are there, so a balloon makes its own nodes and text and nothing else
    async Task Again()
    {
        const int Said = 50;
        var layer = new CanvasLayer();
        AddChild(layer);
        var signs = new BalloonSigns(layer, assets, _ => { });
        signs.Start();
        while (signs.Unread) await Frames(1);
        foreach (string skin in new[] { "", skins.First(k => k.Length > 0 && signs.Art.Named(k)) })
        {
            if (skin.Length > 0) signs.Worn(skin);
            for (int i = 0; i < 600 && skin.Length > 0 && signs.Art.MadeOf(skin) == null; i++) await Frames(1);
            void Say()
            {
                var sign = signs.New();
                ((Ms2.Ui.Hud.IBalloonSign)sign).Open(Texts[1], "", skin);
                sign.SetVisible(true);
            }
            for (int i = 0; i < 3; i++) Say();
            await Frames(30);
            int flattened = signs.Art.Flattened;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Said; i++) Say();
            long each = (GC.GetAllocatedBytesForCurrentThread() - before) / Said;
            int made = signs.Art.Flattened - flattened;
            GD.Print($"balloon look: skin \"{skin}\": a balloon after the first allocates {each} B, {made} pictures made for {Said}");
            if (made > 0) fails.Add($"skin \"{skin}\": {made} pictures made again for balloons after the first");
            if (each > MostEach) fails.Add($"skin \"{skin}\": a balloon after the first allocates {each} B");
        }
        layer.QueueFree();
        await Frames(2);
    }

    // measured: 3.9 KB with Korean text, 1.8 KB with English
    const long MostEach = 6 << 10;

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
