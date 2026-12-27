using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/note_window.tscn; args after `--`: --size WxH, --text PERCENT, --phone, --shot-dir DIR): the note of a mail
/// from the game, that of a running event, and the picture beside the list of servers, each drawn by its movie and by the engine over the
/// same ground: the same picture on a PC, inside the screen on a phone, and nothing runs or is allocated at rest. Quits with 0 when all of it holds.
/// </summary>
public partial class NoteWindowCheck : Node
{
    readonly List<string> fails = new();
    static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();
    static bool Phone => OS.GetCmdlineUserArgs().Contains("--phone");
    UiAssets assets;
    UiModel model;
    Vector2 size;
    string shots;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("note window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); GD.Print("note window FAIL: " + e); }
        GD.Print(fails.Count == 0 ? "note window: ok" : $"note window: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var wanted = Phone ? new Vector2I(3120, 1440) : new Vector2I(1280, 720);
        if (Arg("--size")?.Split('x') is [var w, var h]) wanted = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TextSize = int.Parse(Arg("--text") ?? "100");
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, wanted.X, wanted.Y));
        LobbyLayout.UseWindowPixels(this);
        await Seconds(1);
        size = GetViewport().GetVisibleRect().Size;
        shots = Arg("--shot-dir");
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        UiCode.Load(Settings.DataDir);
        var tables = GameTables.Shared(assets.Packs, assets.Language);
        model = new UiModel(tables);
        AddChild(new ColorRect { Color = new Color(0.32f, 0.42f, 0.36f), Size = size });

        await Both("mail", own => Mail(false, own));
        await Both("mail going", own => Mail(false, own), d => ((SystemMailNotifyDialogController)d.Host.Controller).CloseClick());
        await Both("event", own => Mail(true, own));
        MakePicture();
        await Both("banner", Banner);
    }

    /// <summary>The window by its movie and by the engine, pictures of both, and what it costs at rest.</summary>
    async Task Both(string name, Func<bool, MovieDialog> open, Action<MovieDialog> then = null)
    {
        Image movie = null;
        Rect2I cut = default;
        if (!Phone)
        {
            var m = open(false);
            movie = await Shown(m, name + " movie", then);
            cut = CutText(m);
            Shut(m);
        }
        var own = open(true);
        Check(own.View.Native != null, name + ": the movie opens, not the own window");
        var picture = await Shown(own, name, then);
        // the movie cuts larger letters off at the note's edge, the engine makes them as large as there is room; so with a language
        // whose text is too wide as it is, of which only the text is left out
        if (movie != null && (Settings.TextSize == 100 || name != "event")) Compare(name, movie, picture, cut);
        var canvas = own.View.Native as Node;
        Check(canvas?.IsProcessing() == false, name + ": it still runs at rest");
        var e = (AsDisplayObject)own.Host.Entity;
        // the window counts in its stage's units, the picture in the screen's
        var onScreen = GetViewport().GetFinalTransform() * own.View.GetGlobalTransformWithCanvas();
        var window = ((PlacedCanvas)own.View.Native).Drawn;
        for (int i = 0; i < window.Places.Count; i++)
        {
            var p = window.Places[i];
            var r = onScreen * new Rect2((float)(e.x + p.X * e.scaleX), (float)(e.y + p.Y * e.scaleY), (float)(p.Width * e.scaleX), (float)(p.Height * e.scaleY));
            Check(new Rect2(Vector2.Zero, picture.GetSize()).Encloses(r), $"{name}: place {p.Part} at {r} is outside the screen {picture.GetSize()}");
            GD.Print(FormattableString.Invariant($"   {name}: place {p.Part} at {r.Position.X:0.0},{r.Position.Y:0.0} {r.Size.X:0.0}x{r.Size.Y:0.0}"));
        }
        Shut(own);
    }

    async Task<Image> Shown(MovieDialog m, string name, Action<MovieDialog> then)
    {
        AddChild(m);
        await Seconds(1);
        // its countdown is written every half a second
        if (name.StartsWith("event", StringComparison.Ordinal) && m.Host.Controller is SystemMailNotifyDialogController c) { c.Update(); await Seconds(0.6); c.Update(); }
        then?.Invoke(m);
        // the engine's note stands on whole units, the movie's between two, where every line is soft
        if (m.View.Native == null && !name.StartsWith("banner", StringComparison.Ordinal) && m.Host.Entity is AsDisplayObject e) (e.x, e.y) = (Math.Floor((double)e.x + 0.5), Math.Floor((double)e.y + 0.5));
        if (m.Host.Entity is AsDisplayObject at) GD.Print(FormattableString.Invariant($"   {name}: {(m.View.Native == null ? "movie" : "own")} at {at.x},{at.y} times {at.scaleY}"));
        await Seconds(1);
        var picture = GetViewport().GetTexture().GetImage();
        if (shots != null) picture.SavePng($"{shots}/{name.Replace(' ', '-')}-{size.X}x{size.Y}-{Settings.TextSize}.png");
        return picture;
    }

    /// <summary>Where on the screen the movie's text is wider than its field; nowhere when all of it fits.</summary>
    Rect2I CutText(MovieDialog m)
    {
        var at = GetViewport().GetFinalTransform() * m.View.GetGlobalTransformWithCanvas();
        return m.Host.Entity is AsDisplayObject e ? In(e) : default;

        Rect2I In(AsDisplayObject o)
        {
            if (!o.visible) return default;
            if (o is AsTextField t)
            {
                if (t.textWidth <= t.width / t.scaleX) return default;
                var (from, to) = (t.LocalToGlobal(0, 0), t.LocalToGlobal(t.width / t.scaleX, t.height / t.scaleY));
                var r = at * new Rect2((float)from.Item1, (float)from.Item2, (float)(to.Item1 - from.Item1), (float)(to.Item2 - from.Item2));
                GD.Print($"   cut off by the movie: '{t.Text}' at {r}");
                return new Rect2I((Vector2I)r.Position.Floor(), (Vector2I)r.Size.Ceil() + Vector2I.One);
            }
            Rect2I all = default;
            if (o is AsContainer c)
                for (int i = 0; i < c.numChildren; i++)
                    if (In(c.getChildAt(i)) is { Area: > 0 } one) all = all.Area == 0 ? one : all.Merge(one);
            return all;
        }
    }

    void Shut(MovieDialog m) { m.Host.Unload(); m.Free(); }

    /// <summary>The light round the button turns, so its square is left out.</summary>
    void Compare(string name, Image a, Image b, Rect2I cut)
    {
        double sum = 0;
        int most = 0, over = 0, count = 0;
        double by = Math.Min(a.GetWidth() / 1920.0, a.GetHeight() / 1080.0);
        Rect2I Low(int wide, int high, double under) => new(a.GetWidth() - (int)(wide * by), (int)(a.GetHeight() - (high + under) * by), (int)(wide * by), (int)(high * by));
        var box = name == "banner" ? Low(520, 260, 0) : Low(450, 260, 280);
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        for (int y = box.Position.Y; y < box.End.Y; y++)
            for (int x = box.Position.X; x < box.End.X; x++)
            {
                if (cut.HasPoint(new Vector2I(x, y))) continue;
                var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y));
                int d = Math.Max(Math.Abs(p.R8 - q.R8), Math.Max(Math.Abs(p.G8 - q.G8), Math.Abs(p.B8 - q.B8)));
                sum += d; count++;
                most = Math.Max(most, d);
                if (d > 24) over++;
            }
        GD.Print(FormattableString.Invariant($"   {name}: {sum / count:0.00} of 255 apart, {most} at most, {over} of {count} pixels by more than 24"));
        Check(sum / count < 1.5 && over < count / 100, name + ": it looks other than the movie");
    }

    MovieDialog Mail(bool onTime, bool own)
    {
        int item = new[] { 20300327, 11400001, 15000001 }.First(id => model.Tables.Items.Get(id) != null);
        var c = new SystemMailNotifyDialogController
        {
            Table = UserConditionEventTable.Read(XDocument.Parse($"<ms2><event id=\"1\" gameEventID=\"900\"><notify preview=\"1\" descKey=\"s_systemmail_notify_onTime_Desc\" descArg=\"attachment\"><attachment itemID=\"{item}\" /></notify></event></ms2>")),
            JobGroup = static () => 0, NowMs = static () => Time.GetTicksMsec(),
        };
        if (onTime) { c.SetOnTime(true); c.SetHideTimer(3_600_400); }
        c.OnPacket(new UserConditionEventPacket(0, 1));
        if (!own) return new MovieDialog(assets, c, model, size);
        MailNoteRoom? room = null;
        if (Phone)
        {
            var screen = PhoneUi.ScreenOf(GetWindow());
            room = HudScene.MailRoomIn(screen, screen.Left, screen.Width - screen.Right, 0);
        }
        var host = new MailNoteHost(c, room);
        var m = new MovieDialog(assets, c, model, size, native: host);
        m.View.ShowNative(new MailNoteCanvas(host, assets, NativeWindowArt.Finish(null, assets, MailNoteCanvas.Movie, MailNoteCanvas.Ask), m.View.ResolveImage, what => Check(false, "the packs lack " + what)));
        return m;
    }

    const string Url = "https://example.invalid/note-check.png";

    MovieDialog Banner(bool own)
    {
        var c = new BannerAdvertisingDialogController { Images = BannerImageService.Images };
        MovieDialog m;
        if (own) m = MessageBoxLayer.NewBanner(c, new DrawnArt(BannerCanvas.Movie, BannerCanvas.Ask), assets, model, GetWindow(), () => Check(false, "the banner's own window was refused"));
        else m = new MovieDialog(assets, c, model, size);
        c.SetBanner(Url, "");
        Check(c.ImagePath.Length > 0, "the banner has no picture");
        return m;
    }

    /// <summary>A picture of the size the frame has room for, where the downloads lie.</summary>
    static void MakePicture()
    {
        var picture = Image.CreateEmpty((int)BannerWindow.PictureWide, 152, false, Image.Format.Rgba8);
        for (int y = 0; y < picture.GetHeight(); y++) for (int x = 0; x < picture.GetWidth(); x++)
            picture.SetPixel(x, y, new Color(x / 384f, y / 152f, (x / 16 + y / 16) % 2 == 0 ? 0.8f : 0.3f));
        DirAccess.MakeDirRecursiveAbsolute(BannerImageService.Dir);
        picture.SavePng(BannerImageService.Dir + BannerImages.FileName(Url));
    }
}
