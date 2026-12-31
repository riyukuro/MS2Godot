using System.Globalization;
using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The talk beside the field drawn natively beside the movies' (res://tests/field_talk.tscn), in the offline HUD. After "--":
/// <c>--options-file F</c> (needed), <c>--size WxH</c>, <c>--only a,b</c> (parts), <c>--text N</c> (percent), <c>--out DIR</c> for the pictures:
/// the movie's, ours and the difference. With <c>--phone</c> the touch controls are up (<c>--dpi N</c>, <c>--safe l,t,r,b</c>) and the parts are measured where a phone has them:
/// clear of the stick, the buttons and the buffs, large enough for a finger; <c>--left</c>: for the left hand. Quits with 1 on a failure.
/// </summary>
public partial class FieldTalkCheck : Node
{
    public override void _Ready()
    {
        if (FieldTalkDriver.Arg("--options-file") == null)
        {
            GD.Print("field talk: FAIL no --options-file after \"--\": the check would write the shared user option files");
            GetTree().Quit(2);
            return;
        }
        bool phone = OS.GetCmdlineUserArgs().Contains("--phone");
        var size = phone ? new Vector2I(3120, 1440) : new Vector2I(1920, 1080);
        if (FieldTalkDriver.Arg("--size")?.Split('x') is { Length: 2 } wh) size = new Vector2I(wh[0].ToInt(), wh[1].ToInt());
        if (phone)
        {
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", FieldTalkDriver.Arg("--dpi") ?? (size.Length() / 6.7f).ToString(CultureInfo.InvariantCulture));
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_SAFE", FieldTalkDriver.Arg("--safe") ?? "145,0,0,0");
            Settings.TouchMode = TouchOptions.Mode.On;
            Settings.TouchHelpRead = true;
            Settings.TouchLeftHanded = OS.GetCmdlineUserArgs().Contains("--left");
            TouchDisplay.TestDevice = true;
        }
        if (FieldTalkDriver.Arg("--text") is { } text) Settings.TextSize = text.ToInt();
        GetTree().Root.Size = size;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FieldTalkDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class FieldTalkDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly Color Back = new(0.45f, 0.55f, 0.4f);
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    int wait, failures;
    bool started;
    static bool Phone => OS.GetCmdlineUserArgs().Contains("--phone");

    internal static string Arg(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
    static bool Asked(string name) => Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);

    static void Say(string s) => GD.Print("field talk: " + s);
    void Fail(string what) { failures++; Say("FAIL " + what); }
    void Check(bool ok, string what) { if (!ok) Fail(what); }
    object Get(string name) => typeof(HudScene).GetField(name, Private)!.GetValue(hud);
    object Call(object on, string name, params object[] args) => on.GetType().GetMethod(name, Private | BindingFlags.Public)!.Invoke(on, args);

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s)
    {
        await Frames(2);
        for (ulong end = Time.GetTicksMsec() + (ulong)(s * 1000); Time.GetTicksMsec() < end;) await Frames(1);
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 900_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || NpcTalk.Current == null || ++wait < 60) return;
        hud = h;
        started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try
        {
            if (Asked("small")) await Small();
            if (Asked("side")) await Side();
            if (Asked("book")) await Book();
            if (Asked("guide")) await Guides();
            if (Asked("post")) await Post();
            if (Asked("widget")) await Widget();
            if (Asked("badges")) await Badges();
        }
        catch (Exception e) { Fail(e.ToString()); }
        Say($"{(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s))");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    void Mode(bool classic)
    {
        Settings.OriginalInventory = classic;
        Call(hud, "ShowNativeParts");
    }

    // ---- pictures

    readonly List<(Node Node, float Alpha)> hidden = new();
    ColorRect ground;

    /// <summary>Only the dialog is seen, on a plain ground.</summary>
    void Alone(MovieDialog dialog)
    {
        for (Node own = dialog.View; own.GetParent() is { } parent; own = parent)
            foreach (var n in parent.GetChildren())
            {
                if (n == own || n == this) continue;
                if (n is CanvasLayer { Visible: true } layer) { hidden.Add((n, 1)); layer.Visible = false; }
                else if (n is CanvasItem item && item.Modulate.A > 0) { hidden.Add((n, item.Modulate.A)); item.Modulate = item.Modulate with { A = 0 }; }
            }
        // in the display's own canvas, under all of it
        Node canvas = dialog;
        while (canvas is not (CanvasLayer or Viewport)) canvas = canvas.GetParent();
        canvas.AddChild(ground = new ColorRect { Color = Back, Size = new Vector2(8000, 5000), MouseFilter = Control.MouseFilterEnum.Ignore });
        canvas.MoveChild(ground, 0);
    }

    void Together()
    {
        foreach (var (n, alpha) in hidden)
        {
            if (!IsInstanceValid(n)) continue;
            if (n is CanvasLayer layer) layer.Visible = true;
            else if (n is CanvasItem item) item.Modulate = item.Modulate with { A = alpha };
        }
        hidden.Clear();
        ground?.Free();
        ground = null;
    }

    async Task<Image> Shot()
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    async Task<Image> Drawn(MovieDialog dialog)
    {
        Alone(dialog);
        try { return await Shot(); }
        finally { Together(); }
    }

    static void Save(Image picture, string name) { if (Arg("--out") is { } dir) picture.SavePng($"{dir}/{name}.png"); }

    /// <summary>The box of what is drawn over the plain ground.</summary>
    static Rect2I Ink(Image a)
    {
        byte[] p = a.GetData();
        int w = a.GetWidth(), h = a.GetHeight(), l = w, t = h, r = -1, b = -1;
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++, i += 3)
            {
                if (Math.Abs(p[i] - Back.R8) + Math.Abs(p[i + 1] - Back.G8) + Math.Abs(p[i + 2] - Back.B8) < 48) continue;
                (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
            }
        return r < 0 ? default : new Rect2I(l, t, r - l + 1, b - t + 1);
    }

    /// <summary>The movie's picture and ours: the same edges, and hardly a pixel that differs clearly. Letters are drawn by another painter:
    /// where one differs only at its edges it does not count (<paramref name="allow"/>: the share of the drawn box in thousandths).</summary>
    void Judge(string name, Image movie, Image ours, int allow = 6)
    {
        var (a, b) = (Ink(movie), Ink(ours));
        if (a.Size.X == 0 || b.Size.X == 0) { Fail($"{name}: nothing is drawn ({a}, {b})"); return; }
        var box = a.Merge(b).Grow(4).Intersection(new Rect2I(Vector2I.Zero, movie.GetSize()));
        using var x = movie.GetRegion(box);
        using var y = ours.GetRegion(box);
        byte[] p = x.GetData(), q = y.GetData(), d = new byte[p.Length];
        int apart = 0, wide = box.Size.X;
        bool Far(int i) => i >= 0 && i < p.Length && Math.Max(Math.Abs(p[i] - q[i]), Math.Max(Math.Abs(p[i + 1] - q[i + 1]), Math.Abs(p[i + 2] - q[i + 2]))) > 32;
        for (int i = 0; i < p.Length; i += 3)
        {
            for (int k = 0; k < 3; k++) d[i + k] = (byte)Math.Min(255, Math.Abs(p[i + k] - q[i + k]) * 4);
            if (Far(i) && Far(i + 3) && Far(i + wide * 3) && Far(i + wide * 3 + 3)) apart++;
        }
        double share = 1000.0 * apart / (box.Size.X * box.Size.Y);
        var off = new[] { b.Position.X - a.Position.X, b.Position.Y - a.Position.Y, b.End.X - a.End.X, b.End.Y - a.End.Y };
        Say($"{name}: movie {a}, ours {b}, edges off by {string.Join(" ", off)}, {apart} pixels differ clearly ({share:0.0} of 1000)");
        if (off.Any(o => Math.Abs(o) > 1)) Fail($"{name}: an edge stands off");
        // at a larger text size ours stays inside its room where the movie's words run into its buttons: only the frame is compared
        if (share > allow && Settings.TextSize == 100) Fail($"{name}: {share:0.0} of 1000 pixels differ");
        using var diff = Image.CreateFromData(box.Size.X, box.Size.Y, false, Image.Format.Rgb8, d);
        using var sheet = Image.CreateEmpty(box.Size.X, box.Size.Y * 3 + 8, false, Image.Format.Rgb8);
        sheet.Fill(Colors.Magenta);
        var whole = new Rect2I(Vector2I.Zero, box.Size);
        sheet.BlitRect(x, whole, Vector2I.Zero);
        sheet.BlitRect(y, whole, new Vector2I(0, box.Size.Y + 4));
        sheet.BlitRect(diff, whole, new Vector2I(0, box.Size.Y * 2 + 8));
        Save(sheet, name);
    }

    // ---- the phone

    static readonly TouchHudPart[] Kept = [TouchHudPart.QuestStrip, TouchHudPart.Party, TouchHudPart.Quests, TouchHudPart.ChatLine, TouchHudPart.Minimap, TouchHudPart.Buffs,
        TouchHudPart.Debuffs, TouchHudPart.StatBar, TouchHudPart.BossBar];

    Rect2 Place(TouchHudPart part) => (Rect2)typeof(HudScene).GetMethod("TouchPlaceBox", Private)!.Invoke(hud, [part]);
    TouchLayout Layout => (TouchLayout)Get("touchLayout");

    /// <summary>What a part may not lie on: the stick, each button, the buffs and the bars.</summary>
    void Clear(string name, Rect2 box, params TouchHudPart[] may)
    {
        var screen = GetViewport().GetVisibleRect();
        Check(screen.Encloses(box), $"{name}: {box} leaves the screen");
        foreach (var part in Kept)
            if (!may.Contains(part) && Place(part) is { Size.X: > 0 } at && at.Intersects(box)) Fail($"{name}: {box} lies on {part} at {at}");
        var l = Layout;
        float r = l.StickRadius;
        if (new Rect2(l.StickX - r, l.StickY - r, 2 * r, 2 * r).Intersects(box)) Fail($"{name}: it lies on the stick");
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (l.Radius(b) is > 0f and var at && new Rect2(l.X(b) - at, l.Y(b) - at, 2 * at, 2 * at).Intersects(box)) Fail($"{name}: it lies on the button {b}");
    }

    static T CanvasOf<T>(Node n) where T : Node => n as T ?? n?.GetChildren(true).Select(CanvasOf<T>).FirstOrDefault(c => c != null);
    static float TextGrown => Math.Min(Settings.TextSize, TextSizePolicy.MaxPercent) / 100f;

    static Rect2 OnScreen(MovieDialog m, double x, double y, double w, double h) => m.View.GetGlobalTransformWithCanvas() * new Rect2((float)x, (float)y, (float)w, (float)h);

    void Finger(Vector2 at, bool down)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down });
    }

    async Task Tap(Vector2 at)
    {
        Finger(at, true);
        await Frames(2);
        Finger(at, false);
        await Frames(3);
    }

    // ---- the small npc talk

    const int Wildflower = 92000010;
    static readonly FieldInfo PopupMovie = typeof(NpcTalk).GetField("popupMovie", Private);
    static MovieDialog SmallDialog => (MovieDialog)PopupMovie.GetValue(NpcTalk.Current);

    async Task<PopupNpcTalkController> OpenSmall()
    {
        var c = (PopupNpcTalkController)Call(NpcTalk.Current, "PopupDialog");
        // a speaker with a name on every other line: without one the words have its room
        c.NpcName = _ => c.LineIndex % 2 == 1 ? "Npc Name" : "";
        c.StartQuestTalk(Wildflower);
        await Seconds(1.2);
        return c;
    }

    async Task Small()
    {
        if (Phone) { await SmallPhone(); return; }
        var seen = new List<(string Name, Image Picture)>();
        foreach (bool classic in new[] { true, false })
        {
            Mode(classic);
            var c = await OpenSmall();
            Check(c.Native == null == classic, $"small: the form is not the chosen one (original {classic})");
            int line = 0;
            do
            {
                seen.Add(($"small-{line + 1}", await Drawn(SmallDialog)));
                if (line == 0)
                {
                    var at = SmallAt(PopupTalkSpot.Next);
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                    await Seconds(.5);
                    seen.Add(("small-over", await Drawn(SmallDialog)));
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = Vector2.Zero, GlobalPosition = Vector2.Zero });
                }
                c.OnCallback("onClickNext", []);
                await Seconds(.3);
            } while (++line < 9 && !c.IsClosed && !c.CloseRuns);
            await Seconds(.5);
            Check(c.IsClosed, "small: it does not close after its last line");
        }
        for (int i = 0; i < seen.Count / 2; i++) Judge(seen[i].Name, seen[i].Picture, seen[i + seen.Count / 2].Picture);
        foreach (var (_, p) in seen) p.Dispose();

        // the option changed while it is open
        Mode(false);
        var talk = await OpenSmall();
        talk.OnCallback("onClickNext", []);
        await Seconds(.3);
        Mode(true);
        await Seconds(1);
        Check(talk.Native == null && !talk.IsClosed && talk.LineIndex == 1, $"small: the movie does not go on at the second line (native {talk.Native != null}, closed {talk.IsClosed}, line {talk.LineIndex})");
        Mode(false);
        await Seconds(1);
        Check(talk.Native != null && !talk.IsClosed && talk.LineIndex == 1, "small: our window does not go on at the second line");
        talk.OnCallback("onClickEnd", []);
        await Seconds(.6);
        Check(talk.IsClosed, "small: it does not close");

        // a talk that starts while the last one leaves
        talk = await OpenSmall();
        talk.OnCallback("onClickEnd", []);
        await Frames(1);
        Check(talk.CloseRuns, "small: it has no closing motion");
        talk.StartQuestTalk(Wildflower);
        await Seconds(1);
        Check(SmallDialog?.SmallTalk != null && !talk.IsClosed && !talk.CloseRuns, "small: a talk started while the last one leaves is lost");
        talk.OnCallback("onClickEnd", []);
        await Seconds(.6);
    }

    static Vector2 SmallAt(PopupTalkSpot button)
    {
        var e = (AsDisplayObject)SmallDialog.Host.Entity;
        var b = SmallDialog.SmallTalk?.Window.Box(button) ?? new RectD(button == PopupTalkSpot.End ? PopupTalkWindow.EndX : PopupTalkWindow.NextX, PopupTalkWindow.ButtonY, PopupTalkWindow.ButtonWidth, PopupTalkWindow.ButtonHeight);
        return OnScreen(SmallDialog, e.x + b.X, e.y + b.Y, b.W, b.H).GetCenter();
    }

    async Task SmallPhone()
    {
        Mode(false);
        await Seconds(1.5);
        var c = await OpenSmall();
        var host = SmallDialog.SmallTalk;
        if (host == null) { Fail("small: the original window opened"); return; }
        Check(host.Window.Fingers, "small: it has not the form for fingers");
        var (x, y, w, h) = host.RestBox;
        var box = OnScreen(SmallDialog, x, y, w, h);
        float mm = Layout.PxPerMm;
        var button = host.Window.Box(PopupTalkSpot.Next);
        var next = OnScreen(SmallDialog, x + button.X, y + button.Y, button.W, button.H);
        Say($"small on a phone: {box}, a button {next.Size / mm} mm, its letters {16 * box.Size.X / w / mm:0.0} mm");
        // with the largest words on a small phone nothing is free beside the quest strip
        Clear("small", box, Settings.TextSize >= 150 && Layout.Height < 800 ? [TouchHudPart.QuestStrip] : []);
        Check(next.Size.Y >= 6.9f * mm, $"small: the buttons are only {next.Size.Y / mm:0.0} mm high");
        using (var all = await Shot()) Save(all, "small-phone");
        using (var alone = await Drawn(SmallDialog)) Save(alone.GetRegion(Ink(alone)), "small-phone-alone");
        await HelpBeside("small", box);
        await Tap(SmallAt(PopupTalkSpot.Next));
        Check(c.LineIndex == 1, $"small: a tap on Next leaves it at line {c.LineIndex}");
        await Tap(SmallAt(PopupTalkSpot.End));
        await Seconds(.6);
        Check(c.IsClosed, "small: a tap on Close does not close it");
    }
}
