using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The small windows the top strip of the HUD opens (res://tests/small_hud_windows.tscn). On a PC each stands beside the movie's, picture
/// against picture, at rest and with the mouse on its parts; then with larger letters and a larger interface, with the option changed
/// while it is open, and opened again in the frame it closed. <c>-- --form phone --size WxH</c>: the form for fingers, measured
/// (<see cref="PhoneMeasure"/>). <c>--shot-dir D --only name --language XX --text N</c>. Quits with 1 when a step does not hold.
/// </summary>
public partial class SmallHudWindowCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1280, 720);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        bool phone = MailWindowCheck.Arg("--form") == "phone";
        Settings.TouchMode = phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
        TouchDisplay.TestDevice = phone;
        Settings.TextSize = int.Parse(MailWindowCheck.Arg("--text") ?? "100");
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SmallHudWindowDriver { Name = "SmallHudWindowDriver", Wanted = size, Phone = phone });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class SmallHudWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    /// <summary>How many pixels of a window may differ clearly from the movie's: the edges of letters, a part of a pixel beside its.</summary>
    const double Loose = 0.006;
    /// <summary>On a stage drawn smaller a window begins between two pixels, and its signs are rounded to a pixel of the window, not of the screen.</summary>
    const double LooseScaled = 0.012;
    public Vector2I Wanted;
    public bool Phone;
    readonly List<string> fails = new();
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    string shotDir;
    int shot;

    /// <summary>A window: the HUD's fields and method for it, and the places the mouse goes to (with "held" the button is held there; without a name it only passes: the
    /// movie leaves a column lit when the mouse jumps from its button right out of it); no taps: it is on a
    /// computer only.</summary>
    sealed record Kind(string Name, string Movie, string Dialog, string Toggle, Func<(double W, double H)> Size, (string Name, double X, double Y)[] Over, string[] Taps)
    {
        /// <summary>What is set before it opens.</summary>
        public Action<UiModel> Before;
        /// <summary>The movie cannot show this, so the two pictures are not held against each other.</summary>
        public bool OursAlone;
    }

    static Kind Guide(string name, string sheet, int pad, bool mouse) =>
        new("guide-" + name, "keyboardGuideMovie", "keyboardGuide", "ToggleKeyboardGuide", () => (KeySheet.Width, KeySheet.HeightOf(sheet)), [("close", 1186, 21)], null)
        {
            Before = model =>
            {
                (GameOptionHost.ShotPadKind, GameOptions.MouseControl.Value) = (pad, mouse);
                model.Keys.LoadDefaultKeys(mouse ? KeyTable.DefaultMouseControlKeyPath : KeyTable.DefaultKeyPath);
            },
        };
    static readonly Kind KeyboardGuide = Guide("keyboard", KeySheet.Keyboard, PadKinds.None, false);

    /// <summary>Keys as a player may have them: a skill slot and an action change places, a key without a use gets one, one loses its.</summary>
    static void OwnKeys(UiModel model)
    {
        const int Q = 16, G = 34, I = 23, F1 = 59, Z = 44;
        KeyboardGuide.Before(model);
        model.Keys.TryGetBinding(Q, out var q);
        model.Keys.TryGetBinding(I, out var bag);
        model.Keys.SetKeyBindingAndSync(Q, bag.Type, bag.Code, bag.Slot, bag.Priority);
        model.Keys.SetKeyBindingAndSync(I, q.Type, q.Code, q.Slot, q.Priority);
        model.Keys.SetKeyBindingAndSync(F1, bag.Type, bag.Code, bag.Slot, 1);
        model.Keys.SetKeyBindingAndSync(G, 0, 0, 0, 0);
        model.Keys.SetKeyBindingAndSync(Z, bag.Type, bag.Code, bag.Slot, 1);
    }

    static readonly Kind[] Kinds =
    [
        new("pocket", "tokenPocketMovie", "tokenPocket", "ToggleTokenPocket", static () => (TokenPocketWindow.Width, 270),
            [("row", 60, 60), ("last", 60, 200), ("close", 161, 24)], ["token 6", "token 16"]),
        new("presets", "keySettingSelectMovie", "keySettingSelect", "ToggleKeySettingSelect", static () => (KeySettingSelectWindow.Width, KeySettingSelectWindow.Height),
            [("column", 60, 200), ("button", 220, 465), ("", 60, 200), ("mouse-column", 700, 300), ("mouse-button", 660, 465), ("", 700, 300), ("held", 220, 465)], null),
        KeyboardGuide,
        Guide("mouse", KeySheet.Mouse, PadKinds.None, true),
        Guide("xbox", KeySheet.Xbox, PadKinds.XInput, false),
        Guide("dualshock", KeySheet.DualShock, PadKinds.Dual, false),
        KeyboardGuide with { Name = "guide-own", Before = OwnKeys, OursAlone = true },
    ];

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print("small window FAIL: " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    object Call(string name) => typeof(HudScene).GetMethod(name, Private, Type.EmptyTypes)!.Invoke(hud, null);
    MovieDialog Movie(Kind k) => Field<MovieDialog>(k.Movie) is { } m && IsInstanceValid(m) ? m : null;
    UiController Dialog(Kind k) => Field<UiController>(k.Dialog);
    Node2D Canvas(Kind k) => Movie(k)?.View?.Native as Node2D;
    PhoneWindow Front(Kind k) => Canvas(k)?.GetType().GetProperty("Window")?.GetValue(Canvas(k)) as PhoneWindow;

    public override void _Ready() { shotDir = MailWindowCheck.Arg("--shot-dir"); if (shotDir != null) Directory.CreateDirectory(shotDir); _ = Guarded(); }
    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs < 600_000) return;
        GD.Print("small window FAIL: timed out");
        SetProcess(false);
        GetTree().Quit(1);
    }

    async Task Guarded()
    {
        try
        {
            for (int i = 0; i < 1800 && (hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
            await Seconds(3);
            var tokens = Field<UiModel>("hudModel").Player.Tokens;
            for (int c = 4; c <= 0x10; c++) tokens[c] = c * 1234;
            foreach (var k in Kinds)
            {
                if (MailWindowCheck.Arg("--only") is { } only && only != k.Name) continue;
                if (!Phone) await Desktop(k); else if (k.Taps != null) await Fingers(k);
            }
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("small window: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    // ---- the hand

    Vector2 Unit(Vector2 pixel) => GetWindow().GetFinalTransform().AffineInverse() * pixel;
    async Task Move(Vector2 at)
    {
        GetViewport().WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = Vector2.One });
        await Frames(3);
    }
    async Task Click(Vector2 at)
    {
        await Move(at);
        await Button(at, true);
        await Button(at, false);
    }
    async Task Button(Vector2 at, bool down)
    {
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
        await Frames(3);
    }

    /// <summary>A place of the window on the screen.</summary>
    Vector2 At(Kind k, double x, double y)
    {
        var m = Movie(k);
        var e = (AsDisplayObject)m.Host.Entity;
        return m.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x), (float)(e.y + y));
    }

    void Choose(bool original)
    {
        Settings.OriginalInventory = original;
        Call("ShowNativeParts");
    }

    async Task<Image> Drawn(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        if (shotDir != null) all.SavePng(Path.Combine(shotDir, $"{++shot:00}-{name}.png"));
        return all;
    }

    // ---- the desktop's

    async Task Desktop(Kind k)
    {
        var seen = new Dictionary<string, Image>();
        var seenAt = new Dictionary<string, Vector2>();
        int asked = Settings.TextSize;
        k.Before?.Invoke(Field<UiModel>("hudModel"));
        float unscaled = 0, scaleNow = 0;
        foreach (var (text, ui, original) in new[] { (asked, 100, true), (asked, 100, false), (150, 100, true), (150, 100, false), (100, 150, false), (100, 200, false) })
        {
            (Settings.TextSize, Settings.UiScale, Settings.OriginalInventory) = (text, ui, original);
            UiScale.SetExtraScale(ui);
            Call("ShowNativeParts");
            await Move(new Vector2(3, 3));
            Call(k.Toggle);
            await Seconds(1);
            Check(Canvas(k) != null != original, $"{k.Name} {text} {ui}: the window that was asked for");
            float wide = At(k, k.Size().W, 0).X - At(k, 0, 0).X, scale = UiScale.For(GetWindow().Size);
            if (ui == 100) unscaled = wide / scale;
            else Check(scale > scaleNow * 1.2f && Math.Abs(wide / scale - unscaled) < .5f, $"{k.Name} {ui}: {wide:0} pixels wide at the scale {scale:0.00}, without it {unscaled * scaleNow:0}");
            if (ui == 100) scaleNow = scale;
            foreach (var (part, x, y) in new[] { ("rest", -1.0, -1.0) }.Concat(ui == 100 ? k.Over : []))
            {
                if (part.Length == 0) { await Move(At(k, x, y)); await Seconds(.2); continue; }
                string name = $"{k.Name}-{text}-{ui}-{part}";
                await Move(part == "rest" ? new Vector2(3, 3) : At(k, x, y));
                if (part == "held") await Button(At(k, x, y), true);
                await Seconds(part == "rest" ? .2 : part == "held" ? 1.2 : .6);
                var all = await Drawn(name + (original ? "-movie" : ""));
                // let go beside it, so that nothing is chosen
                if (part == "held") { await Move(new Vector2(3, 3)); await Button(new Vector2(3, 3), false); }
                if (!original) foreach (string cut in CutTexts.Of(Canvas(k))) Check(false, $"{name}: a text of {cut} is cut");
                if (original) { seen[name] = all; seenAt[name] = At(k, 0, 0); continue; }
                // the movie's texts keep their size where they have no room; ours grow, so larger text is only looked at
                // each stands where its own place puts it (ours in the middle of what shows, the movie's counting the bar); the place itself is the window tests'
                if (seen.Remove(name, out var theirs) && text == 100 && !k.OursAlone) Compare(k, name, theirs, all, At(k, 0, 0) - seenAt[name]);
                theirs?.Dispose();
                all.Dispose();
            }
            Dialog(k).Close();
            await Seconds(.4);
            Check(Movie(k) == null, $"{k.Name}: closed it has gone");
        }
        (Settings.TextSize, Settings.UiScale) = (asked, 100);
        UiScale.SetExtraScale(100);
        await Frames(3);
        Call(k.Toggle);
        await Seconds(.6);
        await Changes(k);
    }

    /// <summary>The picture with every pixel the mean of the 5 x 5 round it, so that a window that stands half a pixel beside the other one can be compared.</summary>
    static byte[] Soften(Image img)
    {
        byte[] d = img.GetData();
        int w = img.GetWidth(), h = img.GetHeight();
        var across = new int[d.Length];
        for (int y = 0; y < h; y++)
            for (int c = 0; c < 3; c++)
            {
                int sum = 0, n = 0;
                for (int x = 0; x < Math.Min(w, 2); x++) { sum += d[(y * w + x) * 3 + c]; n++; }
                for (int x = 0; x < w; x++)
                {
                    if (x + 2 < w) { sum += d[(y * w + x + 2) * 3 + c]; n++; }
                    if (x - 3 >= 0) { sum -= d[(y * w + x - 3) * 3 + c]; n--; }
                    across[(y * w + x) * 3 + c] = sum / n;
                }
            }
        var soft = new byte[d.Length];
        for (int x = 0; x < w; x++)
            for (int c = 0; c < 3; c++)
            {
                int sum = 0, n = 0;
                for (int y = 0; y < Math.Min(h, 2); y++) { sum += across[(y * w + x) * 3 + c]; n++; }
                for (int y = 0; y < h; y++)
                {
                    if (y + 2 < h) { sum += across[((y + 2) * w + x) * 3 + c]; n++; }
                    if (y - 3 >= 0) { sum -= across[((y - 3) * w + x) * 3 + c]; n--; }
                    soft[(y * w + x) * 3 + c] = (byte)(sum / n);
                }
            }
        return soft;
    }

    void Compare(Kind k, string name, Image movie, Image ours, Vector2 place)
    {
        // the wallet ends under its last currency, and the two versions have not the same number of them; what walks behind it is no part of it
        double w = k.Size().W, h = (Canvas(k) as TokenPocketCanvas)?.Window.Height ?? k.Size().H;
        var from = (Vector2I)At(k, 2, 2).Round();
        var end = (Vector2I)At(k, w - 4, h - 4).Round();
        int wide = movie.GetWidth();
        byte[] p = movie.GetData(), q = ours.GetData();
        double Differ(byte[] a, byte[] b, Vector2I shift, int right)
        {
            int other = 0;
            for (int y = from.Y; y < end.Y; y++)
                for (int x = from.X; x < end.X; x++)
                {
                    int i = ((y - shift.Y) * wide + x - shift.X) * 3, j = (y * wide + x + right) * 3;
                    if (Math.Abs(a[i] - b[j]) > 40 || Math.Abs(a[i + 1] - b[j + 1]) > 40 || Math.Abs(a[i + 2] - b[j + 2]) > 40) other++;
                }
            return other / (double)((end.X - from.X) * (end.Y - from.Y));
        }
        // the movie's place has half a pixel where its outer size is odd, ours a whole one: both are looked at through a blur, at both whole places beside the exact one
        bool half = Math.Abs(place.X - Math.Round(place.X)) > .25 || Math.Abs(place.Y - Math.Round(place.Y)) > .25;
        double far, moved;
        Vector2I at = (Vector2I)place.Round();
        if (!half) { far = Differ(p, q, at, 0); moved = Differ(p, q, at, 1); }
        else
        {
            p = Soften(movie);
            q = Soften(ours);
            far = double.MaxValue;
            foreach (int dx in new[] { (int)Math.Floor(place.X), (int)Math.Ceiling(place.X) })
                foreach (int dy in new[] { (int)Math.Floor(place.Y), (int)Math.Ceiling(place.Y) })
                    if (Differ(p, q, new Vector2I(dx, dy), 0) is var d && d < far) (far, at) = (d, new Vector2I(dx, dy));
            moved = Math.Min(Differ(p, q, at, 2), Differ(p, q, at, -2));
        }
        var shift = at;
        GD.Print($"small window {name}: {far * 100:0.00} % of the pixels differ, {moved * 100:0.00} % when it stands {(half ? "two pixels" : "a pixel")} beside (places {place.X},{place.Y} apart)");
        double loose = movie.GetHeight() < 1080 ? LooseScaled : Loose;
        Check(far < loose && moved > 2 * loose, $"{name}: the window looks as the movie's");
        if (shotDir == null) return;
        var room = new Rect2I(from, end - from).Grow(12).Intersection(new Rect2I(Vector2I.Zero, movie.GetSize()));
        using var sheet = Image.CreateEmpty(room.Size.X * 2 + 6, room.Size.Y, false, Image.Format.Rgb8);
        sheet.BlitRect(movie, new Rect2I(room.Position - shift, room.Size).Intersection(new Rect2I(Vector2I.Zero, movie.GetSize())), Vector2I.Zero);
        sheet.BlitRect(ours, room, new Vector2I(room.Size.X + 6, 0));
        sheet.SavePng(Path.Combine(shotDir, $"both-{name}.png"));
    }

    /// <summary>The option with the window open, a close and an open in one frame, and nothing drawn at rest.</summary>
    async Task Changes(Kind k)
    {
        var was = Dialog(k);
        Choose(true);
        await Seconds(.6);
        Check(Canvas(k) == null && Movie(k) != null && Dialog(k) == was && !was.IsClosed, $"{k.Name}: the option shows the movie at once");
        Choose(false);
        await Seconds(.6);
        Check(Canvas(k) != null && Dialog(k) == was && !was.IsClosed, $"{k.Name}: and the own window again");
        // the client's dialog counts as open until its closing motion has ended; then the key opens it again in that frame
        Dialog(k).Close();
        for (int i = 0; i < 120 && !Dialog(k).IsClosed; i++) await Frames(1);
        Call(k.Toggle);
        await Seconds(.6);
        if (Canvas(k) == null || Dialog(k).IsClosed) { Check(false, $"{k.Name}: opened in the frame it closed it does not stand"); return; }
        await Move(new Vector2(3, 3));
        await Seconds(1);
        int ran = 0;
        for (int i = 0; i < 60; i++) { await Frames(1); if (Canvas(k).IsProcessing()) ran++; }
        Check(ran == 0, $"{k.Name}: {ran} of 60 frames ran though nothing changes");
        Dialog(k).Close();
        await Seconds(.4);
    }

    // ---- the phone's

    async Task Fingers(Kind k)
    {
        Call(k.Toggle);
        await Seconds(1);
        if (Front(k) is null) { Check(false, $"{k.Name}: the window for fingers does not open"); return; }
        await Look(k, "open");
        foreach (string name in k.Taps)
        {
            if (Front(k) is not { } f) break;
            if (f.Popup.Find(name) is not { } p) { GD.Print($"small window: {name} is not on this data"); continue; }
            var area = f.Popup;
            if (!area.Parts.Contains(p)) { area.List.Show(p); await Frames(2); }
            var b = area.Parts.Contains(p) ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
            await Click(Unit(new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f)));
            await Seconds(.5);
            if (Front(k) != null) await Look(k, name.Replace(' ', '-'));
        }
        if (Dialog(k).IsClosed) { Call(k.Toggle); await Seconds(.6); }
        await Changes(k);
        Call(k.Toggle);
        await Seconds(.6);
        GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest);
        await Seconds(.5);
        Check(Movie(k) == null, $"{k.Name}: Back closes it");
    }

    async Task Look(Kind k, string name)
    {
        await Move(Unit(new Vector2(Wanted.X / 2f, Wanted.Y - 1)));
        await Seconds(.2);
        using var image = await Drawn($"{k.Name}-{name}");
        var f = Front(k);
        var set = (PhoneSet)Canvas(k).GetType().GetProperty("Set")!.GetValue(Canvas(k));
        var c = PhoneMeasure.Of(f, set.Ink, set.Art, image);
        GD.Print($"small window {k.Name} {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (string fault in c.Faults) Check(false, $"{k.Name} {name}: {fault}");
        double mm = f.M.Screen.Dpi / 25.4;
        foreach (var p in f.Popup.Parts.Concat(f.Popup.List?.Parts ?? []))
        {
            foreach (var t in p.Texts) if (t.Text.Contains('\u2026')) Check(false, $"{k.Name} {name}: \"{t.Text}\" is cut");
            if (p.Tap != null) Check(Math.Min(p.Box.W, p.Box.H) / mm >= 6.98, $"{k.Name} {name}: {p.Name} is {Math.Min(p.Box.W, p.Box.H) / mm:0.00} mm");
        }
        Check(new PhoneRect(0, 0, Wanted.X, Wanted.Y).Has(f.Popup.Box), $"{k.Name} {name}: it leaves the screen {f.Popup.Box}");
    }
}
