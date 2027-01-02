using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/own_window.tscn; args after `--`: --window profiles, news, pins, web or sites, --size WxH, --touch (the phone's size, with --dpi N
/// and --side N), --text N (text size in percent), --interface N (the larger interface in percent), --shot-dir DIR) of the small windows of ours, opened as the options open them.
/// Every state is measured by its drawn pixels (<see cref="PhoneMeasure"/>), and mouse, keys and pad are the engine's own input, of
/// which nothing behind the window may see a press. Quits with 0 when every step holds, else 1.
/// </summary>
public partial class OwnWindowCheck : Node
{
    readonly List<string> fails = new();
    string shotDir;
    int shot, behind;
    Vector2I size;
    OwnWindow open;

    static string Arg(string name, string none) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? none;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("own window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>What the game behind the window would get.</summary>
    public override void _UnhandledInput(InputEvent e) { if (e.IsPressed()) { behind++; GD.Print($"own window: behind it comes {e.AsText()} at {open?.View.GetType().Name} {IsOpen}, step {shot}"); } }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); GD.Print("own window FAIL: " + e); }
        GD.Print(fails.Count == 0 ? "own window OK" : $"own window: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var wh = Arg("--size", "1280x720").Split('x').Select(int.Parse).ToArray();
        size = new Vector2I(wh[0], wh[1]);
        shotDir = Arg("--shot-dir", null);
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        ScreenMode.UseWindowPixels(GetWindow());
        await Frames(5);
        var have = ScreenMode.PixelSize(GetWindow());
        Check((int)have.X == size.X && (int)have.Y == size.Y, $"the window is {have}, not {size}");
        bool touch = OS.GetCmdlineUserArgs().Contains("--touch");
        if (touch)
        {
            string side = Arg("--side", "145");
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", Arg("--dpi", "512"));
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_SAFE", $"{side},0,{side},0");
        }
        Store(touch ? "on" : "off", Arg("--text", "100"));
        UiScale.SetExtraScale(int.Parse(Arg("--interface", "100")));
        Check(PhoneUi.Chosen(GetWindow()) == touch, "the wrong kind of windows is chosen");
        AddChild(new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore, Color = new Color(0.35f, 0.5f, 0.4f), Size = GetViewport().GetVisibleRect().Size });
        switch (Arg("--window", "profiles"))
        {
            case "profiles": await Profiles(); break;
            case "news": await News(); break;
            case "pins": await Pins(); break;
            case "web": await Web(); break;
            case "sites": await Sites(); break;
            case "plain": await Plain(); break;
            default: Check(false, "no such window"); break;
        }
        Check(behind == 0, $"{behind} presses reached what is behind the window");
    }

    /// <summary>What still has the engine's own look, only for its pictures: the quick setup's pages, settings out and in, the note about the
    /// size of the interface.</summary>
    async Task Plain()
    {
        var setup = QuickSetup.Open();
        foreach (string page in new[] { "display", "controls", "text size" })
        {
            await Frames(20);
            (await Picture("setup " + page)).Dispose();
            if (setup.Page < 2) setup.PressNext();
        }
        setup.QueueFree();
        foreach (bool export in new[] { true, false })
        {
            var backup = export ? SettingsBackupDialog.OpenExport() : SettingsBackupDialog.OpenImport();
            await Frames(20);
            (await Picture(export ? "settings out" : "settings in")).Dispose();
            backup.QueueFree();
            await Frames(3);
        }
        Settings.FirstRunUiScaleSuggested = 150;
        var note = FirstRunScaleBanner.Ensure(this);
        await Frames(20);
        Check(note is { Shown: true }, "the note about the size is not there");
        (await Picture("size note")).Dispose();
    }

    /// <summary>The kind of windows and the text size as the player's own settings, so a profile holds them.</summary>
    static void Store(string touchWindows, string textSize)
    {
        var cfg = new ConfigFile();
        cfg.Load(Settings.UserConfig);
        cfg.SetValue("touch", "touch_windows", touchWindows);
        cfg.SetValue("accessibility", "text_size", textSize);
        cfg.Save(Settings.UserConfig);
        Settings.ReloadFromDisk();
    }

    // ---- input and measuring

    async Task Opened(OwnWindow window)
    {
        open = window;
        Check(open != null, "no window opened");
        // the pictures are read beside the frames, which have no limit here
        for (ulong end = Time.GetTicksMsec() + 60_000; !open.Shown && Time.GetTicksMsec() < end;) await Frames(1);
        Check(open.Shown, "the window does not show");
        Check(open.Pictures != null, "the window is drawn without the client's pictures");
        await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
    }

    async Task Click(string part)
    {
        if (open.View.Find(part) is not { } p) { Check(false, "no " + part); return; }
        await ClickPixel(open.PanelBox.Position + new Vector2(p.Box.X + p.Box.W / 2f, p.Box.Y + p.Box.H / 2f));
    }

    Task ClickPixel(Vector2 pixel) => ClickAt(pixel / (float)(ScreenMode.PixelSize(GetWindow()).X / GetViewport().GetVisibleRect().Size.X));

    async Task ClickAt(Vector2 at)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        foreach (bool down in new[] { true, false })
        {
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
        }
        await Frames(2);
    }

    async Task Press(Key key, char letter = '\0')
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = down });
            await Frames(2);
        }
    }

    /// <summary>A window that goes has another name.</summary>
    bool IsOpen => IsInstanceValid(open) && !open.Name.ToString().EndsWith("Old");

    async Task Back()
    {
        GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest);
        await Frames(4);
    }

    async Task Press(JoyButton button)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });
            await Frames(2);
        }
    }

    async Task<Image> Picture(string name)
    {
        // the pointer's light is no part of the measure
        Input.ParseInputEvent(new InputEventMouseMotion { Position = Vector2.One, GlobalPosition = Vector2.One });
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shotDir != null) image.SavePng(Path.Combine(shotDir, $"{++shot:00}-{name}.png"));
        return image;
    }

    async Task Measure(string name)
    {
        using var image = await Picture(name);
        var box = open.PanelBox;
        var corner = (Vector2I)box.Position;
        Check(box.Position == corner, $"{name}: the window stands at {box.Position}, not on whole pixels");
        Check(Math.Abs(2 * box.Position.X + box.Size.X - size.X) <= 1 && Math.Abs(2 * box.Position.Y + box.Size.Y - size.Y) <= 1, $"{name}: {box} is not in the middle of {size}");
        if (corner.X < 0 || corner.Y < 0 || box.End.X > size.X || box.End.Y > size.Y) { Check(false, $"{name}: {box} leaves the screen"); return; }
        var c = PhoneMeasure.Of(open.View, corner, PhoneUi.Chosen(GetWindow()), open.Ink, open.Pictures, image);
        GD.Print($"own window {name}: {box.Size}, {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (string f in c.Faults) Check(false, $"{name}: {f}");
        MeasureLabels(name, image, corner);
        if (!open.View.Field.Empty) MeasureField(name, image, corner);
    }

    /// <summary>The capital a button's label begins with is drawn in the middle of the button: read from the picture, as the font's
    /// own numbers put it too low once.</summary>
    void MeasureLabels(string name, Image image, Vector2I corner)
    {
        foreach (var p in open.View.Parts)
        {
            if (p.Kind != PhoneKind.Button || p.Look is not (PhoneLook.Grey or PhoneLook.Yellow) || p.Texts.Count != 1 || p.Icons.Count > 0 || p.Texts[0].Text[0] is < 'A' or > 'Z') continue;
            var t = p.Texts[0];
            int from = (int)open.Ink.Where(t).Box.Position.X, wide = Math.Max(2, (int)(open.Ink.Cap(t.Size) / 3)), side = p.Box.H / 6, top = int.MaxValue, bottom = -1;
            for (int y = p.Box.Y + side; y < p.Box.Bottom - side; y++)
                for (int x = from; x < from + wide; x++)
                    if (image.GetPixel(corner.X + x, corner.Y + y).Luminance < 0.4f) { top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); }
            if (bottom < 0) { Check(false, $"{name}: the label of {p.Name} is not drawn"); continue; }
            double off = (top + bottom) / 2.0 - p.Box.Y - p.Box.H / 2.0;
            Check(Math.Abs(off) <= 1.01, $"{name}: the label of {p.Name} is drawn {off:+0.0;-0.0} from the middle down");
        }
    }

    /// <summary>The text field's capitals stand in the middle of its frame, as a button's label does.</summary>
    void MeasureField(string name, Image image, Vector2I corner)
    {
        var f = open.View.Field;
        int top = int.MaxValue, bottom = -1, left = int.MaxValue;
        int side = open.View.Kit.M.S(12);
        for (int y = f.Y + side; y < f.Bottom - side; y++)
            for (int x = f.X + side; x < f.Right - side; x++)
                if (image.GetPixel(corner.X + x, corner.Y + y).Luminance > 0.55f) { top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); left = Math.Min(left, x); }
        if (bottom < 0) { Check(false, $"{name}: the field's text is not drawn"); return; }
        double off = (top + bottom) / 2.0 - f.Y - f.H / 2.0;
        // only capitals and figures: P and the figures reach from the line to the capitals' height
        if (open.View.FieldText.All(ch => ch < 'a')) Check(Math.Abs(off) <= 1.01, $"{name}: the field's text is {off:+0.0;-0.0} from the middle down");
        int margin = 2 * open.View.Kit.M.TextMargin;
        Check(left - f.X >= margin - 1 && left - f.X <= margin + 4, $"{name}: the field's text begins {left - f.X} from its edge, not {margin}");
    }

    // ---- the settings profiles

    async Task Profiles()
    {
        var kept = SettingsBackupHost.Profiles;
        foreach (var p in kept.List()) kept.Remove(p.Name);
        int text = Settings.TextSize, limit = Settings.FrameLimit;
        await Opened(SettingsProfilesWindow.Open());
        await Measure("empty");

        // typed with the keys, saved with Enter
        await Click("name");
        Check(open.Field.HasFocus(), "a click on the name does not go into it");
        await Press(Key.A, 'A');
        await Press(Key.B, 'B');
        open.Field.Text = "";
        foreach (char c in "RAID 1") await Press((Key)c, c);
        Check(open.View.FieldText == "RAID 1", $"typed 'RAID 1', the window has '{open.View.FieldText}'");
        await Press(Key.Enter);
        Check(kept.List().Select(p => p.Name).SequenceEqual(new[] { "RAID 1" }), "Enter in the name does not save");
        await Measure("saved");
        await Click("keys");
        Check(((ProfilesView)open.View).Note == ProfilesView.NoKeys, "the keys' box does not say why it is off");

        // what a profile holds comes back
        Settings.FrameLimit = 45;
        await Click("load");
        Check(Settings.FrameLimit == limit, $"the frame limit is {Settings.FrameLimit} after loading, not {limit}");
        Check(!((ProfilesView)open.View).Asking, "a load that changes no display asks");

        for (int i = 2; i <= SettingsProfiles.MaxProfiles; i++) SettingsBackupHost.SaveProfile(i % 3 == 0 ? $"Wide name no. {i:00}" : $"Set {i}", false);
        await Opened(SettingsProfilesWindow.Open());
        await Frames(10);
        Check(GetTree().Root.GetChildren().OfType<OwnWindow>().Count() == 1, "the window opened twice");
        await Measure("full");
        await Click("profile 2");
        await Measure("chosen");
        await Click("remove");
        await Measure("question");
        await Press(Key.Escape);
        Check(kept.List().Count == 8 && open.Shown && !((ProfilesView)open.View).Asking, "Esc is not a no to the question");
        // the phone's back key: one step for each press
        await Click("remove");
        Check(((ProfilesView)open.View).Asking, "no second question");
        await Back();
        Check(IsOpen && kept.List().Count == 8 && !((ProfilesView)open.View).Asking, "the back key is not a no to the question alone");
        await Click("name");
        TouchDisplay.TestKeyboard = 100;
        await Back();
        Check(IsOpen && !open.Field.HasFocus(), "the back key with the keyboard up does not take the keyboard alone");
        TouchDisplay.TestKeyboard = 0;

        // the pad's way: first press shows where it stands
        await Press(JoyButton.DpadDown);
        Check(open.View.Focus?.Name == "profile 0", $"the pad begins at {open.View.Focus?.Name}");
        await Press(JoyButton.DpadRight);
        await Press(JoyButton.DpadDown);
        await Press(JoyButton.A);
        Check(open.View.FieldText == kept.List()[3].Name, $"the pad chose {open.View.FieldText}");
        await Measure("pad");
        await Press(JoyButton.B);
        await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
        Check(!GetTree().Root.GetChildren().OfType<OwnWindow>().Any(), "the pad's cancel does not close the window");
        Check(Settings.TextSize == text, "the text size changed");
    }

    // ---- what is new

    async Task Wheel(MouseButton way)
    {
        var at = GetViewport().GetVisibleRect().Size / 2;
        foreach (bool down in new[] { true, false })
            Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = way, Pressed = down, Factor = 1 });
        await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
        await AtRest();
    }

    /// <summary>A list that still glides has moved on by the time its picture is taken.</summary>
    async Task AtRest() { for (int i = 0; i < 600 && open.View.List.Scroll.Running; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>On a desktop the window is a page to read: its share of the screen and its letters, also after the game's window changed.</summary>
    async Task PageSize()
    {
        var first = size;
        PageFits("as opened");
        size = new Vector2I(first.X * 3 / 4, first.Y * 3 / 4);
        foreach (string when in new[] { "in a smaller window", "in the first size again" })
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
            PageFits(when);
            await Measure("all " + when);
            size = first;
        }
    }

    void PageFits(string when)
    {
        var have = ScreenMode.PixelSize(GetWindow());
        Check(have.X == size.X && have.Y == size.Y, $"{when}: the game's window is {have}, not {size}");
        double wide = open.PanelBox.Size.X / size.X, high = open.PanelBox.Size.Y / size.Y;
        int letters = open.View.List.Parts.First(p => p.Name.StartsWith("note ")).Texts[0].Size;
        GD.Print($"own window {when}: {wide:P0} of the width, {high:P0} of the height, letters of {letters}");
        Check(high is >= 0.7 and <= 0.95 && wide is >= 0.3 and <= 0.95, $"{when}: the window takes {wide:P0} of the width and {high:P0} of the height");
        Check(letters >= Math.Max(14, 16 * Math.Min(size.X / 1920.0, size.Y / 1080.0)), $"{when}: letters of {letters} in {size}");
        if (size == new Vector2I(1920, 1080) && Settings.TextSize == 100 && UiScale.ExtraScalePercent == 100)
            Check(wide is >= 0.45 and <= 0.5 && high <= 0.75, $"{when}: the window takes {wide:P0} of the width and {high:P0} of the height");
    }

    async Task Closed(string by)
    {
        await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
        Check(!GetTree().Root.GetChildren().OfType<OwnWindow>().Any(), by + " does not close the window");
    }

    async Task News()
    {
        // the start after an update: the versions since the last one, once
        Settings.SaveNewsSeen("2026-12-23");
        Check(NewsWindow.OpenAfterUpdate(), "no window after an update");
        await Opened(GetTree().Root.GetChildren().OfType<OwnWindow>().Single());
        Check(open.View.List.Parts.Count(p => p.Name.StartsWith("version ")) == WhatsNew.All.Count(v => v.Id.Length < 10 || string.CompareOrdinal(v.Id, "2026-12-23") > 0), "not the versions since the last start");
        await Measure("after an update");
        await Press(Key.Enter);
        await Closed("Enter");
        Check(Settings.NewsSeen == WhatsNew.Newest, $"seen is {Settings.NewsSeen}");
        Check(!NewsWindow.OpenAfterUpdate(), "the window opens at the second start too");

        // the game goes on to its next state: only the window that opened by itself goes
        Settings.SaveNewsSeen("2026-12-23");
        Check(NewsWindow.OpenAfterUpdate(), "no window after another update");
        await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
        NewsWindow.FlowGoesOn();
        await Closed("the next state");

        // the options' button: all of them
        await Opened(NewsWindow.Open(WhatsNew.All));
        var scroll = open.View.List.Scroll;
        await Measure("all");
        Check(scroll.Max > 0, "the notes do not fill the window: nothing to scroll");
        if (!PhoneUi.Chosen(GetWindow())) await PageSize();
        await Press(Key.Pagedown);
        await AtRest();
        int page = open.View.List.View.H;
        Check(scroll.Offset > page * 0.7 && scroll.Offset < page, $"Page Down moves the notes by {scroll.Offset} of {page}");
        await Press(Key.Pageup);
        await AtRest();
        Check(scroll.Offset == 0, "Page Up does not move the notes back");
        await Wheel(MouseButton.WheelDown);
        Check(scroll.Offset > 0, "the wheel does not move the notes");
        await Measure("wheel");
        await Wheel(MouseButton.WheelUp);
        Check(scroll.Offset == 0, "the wheel does not move the notes back");
        await Press(Key.Down);
        double moved = scroll.Offset;
        Check(moved > 0, "the down key does not move the notes");
        await Press(JoyButton.DpadDown);
        Check(scroll.Offset > moved, "the pad does not move the notes");
        await Click("ok");
        await Closed("OK");

        // the note about a crash comes at the same start: it lies over the news and goes first, then the news take the click
        MessageBoxLayer.Ensure(this);
        await Frames(5);
        CrashReport.Show();
        await Opened(NewsWindow.Open(WhatsNew.All));
        await Picture("behind a message box");
        Check(!MessageBoxQueue.IsIdle && open.Layer < UiCanvasOrder.MessageBox, "the window lies over a message box");
        Check(!OwnWindow.GoBack(GetTree().Root), "the back key goes to the window behind a message box");
        await Press(Key.Escape);
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        Check(MessageBoxQueue.IsIdle && IsOpen, "Escape does not close the message box alone");
        Check(open.Layer > UiCanvasOrder.MessageBox, "the window does not come back to the front");
        await Click("ok");
        await Closed("OK after a message box");

        // the notes follow the language on the screen, also where the kr folder holds English
        Check(NewsWindow.Korean == Ms2.Formats.World.GameStrings.IsKorean(NativeUi.Str("$s_word_confirm")), "the notes are not in the language of the game's texts");

        // both languages, closed by the pad
        foreach (bool korean in new[] { true, false })
        {
            await Opened(OwnWindow.Open(NewsWindow.NodeName, new NewsView(WhatsNew.All, korean)));
            await Measure(korean ? "korean" : "english");
            await Press(JoyButton.A);
            await Closed("the pad's button");
        }
    }

    // ---- the player's own pins

    /// <summary>Pins as the map keeps them, without a map.</summary>
    sealed class PinsHost : IPinsHost, Ms2.Ui.ICharacterFolder
    {
        readonly Dictionary<string, string> files = new();
        public readonly MapPins Pins;
        public PinsHost() => Pins = new MapPins(this);
        public string Read(string file) => files.GetValueOrDefault(file);
        public void Write(string file, string text) => files[file] = text;
        public string Refusal => null;
        public bool HasMouse => !PhoneUi.Chosen(((SceneTree)Engine.GetMainLoop()).Root);
        public IReadOnlyList<MapPin> List() => Pins.Of(1);
        public string AddHere(string name) => Pins.Add(1, name, default);
        public string Rename(MapPin pin, string name) => Pins.Rename(1, pin, name);
        public void Remove(MapPin pin) => Pins.Remove(1, pin);
    }

    async Task Pins()
    {
        // the options' button where there is no minimap says so
        await Opened(MapPinsWindow.Open());
        await Measure("no minimap");
        await Click("add");
        Check(open.View is PinsView { Note: { } said } && said == MapPinsWindow.NoMinimap, "the button does not say why it is off");
        await Press(Key.Escape);
        await Closed("Escape");
        await Opened(MapPinsWindow.Open());
        await Back();
        await Closed("the back key");

        var host = new PinsHost();
        await Opened(OwnWindow.Open(MapPinsWindow.NodeName, new PinsView(host)));
        await Measure("empty");
        await Click("name");
        Check(open.Field.HasFocus(), "a click on the name does not go into it");
        open.Field.Text = "";
        foreach (char c in "BOSS 1") await Press((Key)c, c);
        await Press(Key.Enter);
        Check(host.List().Select(p => p.Name).SequenceEqual(new[] { "BOSS 1" }), "Enter in the name does not set the pin");
        await Measure("set");
        for (int i = 2; i <= MapPins.MaxPerMap; i++) host.AddHere(i % 4 == 0 ? $"Wide name no. {i:00}" : $"Pin {i}");
        await Opened(OwnWindow.Open(MapPinsWindow.NodeName, new PinsView(host, host.List()[4])));
        await Frames(10);
        Check(GetTree().Root.GetChildren().OfType<OwnWindow>().Count() == 1, "the window opened twice");
        Check(open.View.FieldText == "Pin 5", $"the clicked pin's name is not in the field but '{open.View.FieldText}'");
        await Measure("full");
        await Click("add");
        Check(((PinsView)open.View).Note == MapPins.Full, "a full map does not say so");
        await Measure("no more");
        await Click("remove");
        await Measure("question");
        await Click("yes");
        Check(host.List().Count == MapPins.MaxPerMap - 1 && host.List().All(p => p.Name != "Pin 5"), "the pin is not removed");
        await Press(JoyButton.B);
        await Closed("the pad's cancel");
    }

    // ---- the question before a web address

    readonly List<string> went = new();
    long webClock;

    /// <summary>A question is asked and stands on the screen in a message box; with <paramref name="wait"/> its Open takes a press.</summary>
    async Task Asked(string url, WebReason reason = WebReason.Server, bool wait = true)
    {
        webClock += WebQuestions.LongPauseMs;
        WebBrowser.Questions.May(url, reason, went.Add);
        for (ulong end = Time.GetTicksMsec() + 60_000; !Stands && Time.GetTicksMsec() < end;) await Frames(1);
        Check(Stands, "no question stands on the screen");
        Check(Boxes.Controller.DrawnNative, "the question is not drawn by the engine");
        if (wait) await Waited();
    }

    static MessageBoxLayer Boxes => MessageBoxLayer.Instance;
    static MessageBoxWindow Box => MessageBoxLayer.NativeWindow;
    static bool Stands => MessageBoxQueue.Current() is { Guarded: true } && Boxes is { Drawn: true };

    /// <summary>The box counts no more of a long frame than a part, so its own clock is the one to wait for.</summary>
    async Task Waited()
    {
        for (int i = 0; i < 6000 && MessageBoxQueue.Current() is { Waiting: true }; i++) await Frames(1);
        Check(MessageBoxQueue.Current() is { Waiting: false }, "Open never takes a press");
        await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);      // it slides in
    }

    /// <summary>A click of the engine's own on a button of the box.</summary>
    async Task ClickBox(int button)
    {
        if (Boxes.ButtonPoint(button) is not { } at) { Check(false, $"no button {button}"); return; }
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        foreach (bool down in new[] { true, false })
        {
            await Frames(2);
            Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 });
        }
        await Frames(2);
    }

    static GuardFocus? Focus => MessageBoxQueue.Current()?.Focus;

    async Task FocusWaited()
    {
        for (int i = 0; i < 6000 && MessageBoxQueue.Current() is { FocusLeft: > 0 }; i++) await Frames(1);
        Check(MessageBoxQueue.Current() is { FocusLeft: <= 0 }, "the keys never answer");
    }

    /// <summary>A box of the game as it is, answered with Escape.</summary>
    async Task Ordinary(string name, MessageBoxData box)
    {
        MessageBoxLayer.Ensure(GetTree().Root);
        MessageBoxQueue.Show(box);
        for (int i = 0; i < 6000 && !(MessageBoxQueue.Current() == box && Boxes is { Drawn: true }); i++) await Frames(1);
        await Frames(30);
        await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
        await Look(name);
        await Press(Key.Escape);
        for (int i = 0; i < 600 && !MessageBoxQueue.IsIdle; i++) await Frames(1);
        Check(MessageBoxQueue.IsIdle, name + " stays");
    }

    /// <summary>An arrow key that was held down before the box came.</summary>
    async Task Held(Key key)
    {
        GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, Echo = true });
        await Frames(2);
    }

    async Task Answered(string by, bool opens)
    {
        for (int i = 0; i < 600 && MessageBoxQueue.Current() is { Guarded: true }; i++) await Frames(1);
        Check(MessageBoxQueue.Current() is not { Guarded: true }, by + " leaves the box up");
        Check(went.Count == (opens ? 1 : 0), $"{by}: {went.Count} addresses opened");
        Check(WebBrowser.Questions.Open == null, by + " leaves the question open");
        went.Clear();
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
    }

    /// <summary>The box is whole on the screen.</summary>
    async Task Look(string name)
    {
        using var image = await Picture(name);
        var laid = Box.Laid;
        var (x, y) = Box.PlaceOf(Box.Current);
        var seen = GetViewport().GetVisibleRect().Size;
        double right = x + laid.Width * Box.Scale, bottom = y + laid.Height * Box.Scale;
        GD.Print($"own window web {name}: the box stands at {x:0},{y:0} to {right:0},{bottom:0} of {seen}, scrolls {Box.HasScroll}");
        Check(x >= -1 && y >= -1 && right <= seen.X + 2 && bottom <= seen.Y + 2, $"{name}: the box leaves the screen");
        Check(Box.HasScroll || laid.Message.Height >= laid.Message.Content, $"{name}: a part of the text is cut off");
    }

    KeyTable padKeys;
    static bool GamePad(int id) => id is GamePadKeys.North or GamePadKeys.South or GamePadKeys.West or GamePadKeys.East;

    /// <summary>A pad key as the HUD hands it to a box: by the action the game's own pad layout gives it.</summary>
    async Task PadKey(int id, long action = 0)
    {
        if (padKeys == null)
        {
            padKeys = new KeyTable(PackSet.Shared(Settings.DataDir), "en");
            padKeys.LoadDefaultPadKeys(1);
        }
        if (action != 0) id = padKeys.KeysOfAction(action).FirstOrDefault(GamePad);
        Check(Boxes.PadAction(padKeys.GetKeyAction(id)), $"the box does not take the pad key {id:x}");
        await Frames(2);
    }

    async Task Web()
    {
        const string page = "https://guide.example/news?page=2";
        WebBrowser.Questions.Clock = () => webClock;
        WebBrowser.Questions.Sites.Clear();

        // the first box of a start has the longest frames: what it asks is on the screen before it takes an answer
        await Asked(page, wait: false);
        for (int i = 0; i < 6000 && MessageBoxQueue.Current() is { Waiting: true }; i++) await Frames(1);
        await Look("first question as it takes an answer");
        await Press(Key.Escape);
        await Answered("Escape on the first", false);

        // two questions of the game itself, to hold ours against
        await Ordinary("game box", MessageBoxQueue.CreateWithCallback(MessageBoxData.Common(0xa8), 1, static (_, _) => true));
        var ticked = MessageBoxQueue.CreateWithCallback(MessageBoxData.Common(0xa8), WebQuestionBox.BoxType, static (_, _) => true);
        ticked.SetCheckbox0(MessageBoxData.Common(0x29e), false);
        await Ordinary("game box with a check", ticked);

        // the first moment: a click that was meant for the game opens nothing
        await Asked(page, wait: false);
        if (MessageBoxQueue.Current().GuardLeft > 0.3) { await ClickBox(0); Check(went.Count == 0, "a click in the first moment opens the page"); }
        else GD.Print("own window web: the first moment was over before the click");
        await Waited();
        await Look("question");
        await ClickBox(0);
        await Answered("Open", true);

        await Asked(page);
        await Press(Key.Enter);
        await Answered("Enter", false);
        await Asked(page);
        await Press(Key.Escape);
        await Answered("Escape", false);
        await Asked(page);
        await Back();
        await Answered("the back key", false);
        await Asked(page);
        await ClickBox(1);
        await Answered("No", false);

        // the pad: its button for boxes (interact; A jumps) alone is a no, and the way to Open is open
        await Asked(page);
        await PadKey(0, KeyTable.InteractAction);
        await Answered("the pad's button", false);
        await Asked(page);
        await PadKey(0, KeyTable.CancelAction);
        await Answered("the pad's cancel", false);
        await Asked(page);
        await PadKey(PadInput.LeftStickLeft);
        Check(Focus == GuardFocus.Yes, $"the stick stands on {Focus}");
        await Look("pad");
        await ToSignal(GetTree().CreateTimer(WebQuestionBox.WaitSeconds + 0.5), SceneTreeTimer.SignalName.Timeout);
        await PadKey(0, KeyTable.InteractAction);
        await Answered("the pad's button on Open", true);

        // somebody who walks with the arrow keys, and presses Enter for the chat
        await Asked(page, wait: false);
        await Press(Key.Left);
        await Waited();
        for (int i = 0; i < 3; i++) await Held(Key.Left);
        await Press(Key.Enter);
        await Answered("Enter after a held arrow key", false);

        // the keys: on Open they answer after they stood there, on the check as well, and a press before that is none
        foreach (var (key, name) in new[] { (Key.Left, "the left key"), (Key.Tab, "Tab") })
        {
            await Asked(page);
            await Press(key);
            if (key == Key.Tab)
            {
                Check(Focus == GuardFocus.Check, $"Tab stands on {Focus}");
                await Look("keys on the check");
                await Press(Key.Tab);
            }
            Check(Focus == GuardFocus.Yes, $"{name} stands on {Focus}");
            if (MessageBoxQueue.Current() is { FocusLeft: > 0.3 }) { await Press(Key.Enter); Check(Stands && went.Count == 0, $"Enter right after {name} answers"); }
            await FocusWaited();
            await Look("keys on Open");
            await Press(Key.Enter);
            await Answered("Enter on Open by " + name, true);
        }
        await Asked(page);
        await Press(Key.Up);
        await FocusWaited();
        await Press(Key.Enter);
        Check(Stands, "Enter on the check answers");
        await Look("check by the keys");
        await Press(Key.Right);
        await Press(Key.Enter);
        await Answered("Enter on the no", false);
        Check(WebBrowser.Questions.Sites.Count == 0, "a no keeps the site");

        // every note there is, and an address made to look like another
        await Asked("http://www.google.com@xn--pple-43d.example:8080/<b>x</b>", WebReason.ChatLink);
        await Look("notes");
        if (Box.HasScroll)
        {
            Box.Scroll.MoveTo(Box.Scroll.Last);
            await Look("notes end");
        }
        await Press(Key.Escape);
        await Answered("Escape", false);
        await Asked("http://192.168.0.1/admin");
        await Look("own network");
        await Press(Key.Escape);
        await Answered("Escape", false);

        // the longest: the end of the site and the start of the address show, and all of it opens
        string longest = "https://" + string.Concat(Enumerable.Repeat(new string('w', 60) + ".", 4)) + "example/";
        await Asked(longest);
        await Look("long site");
        await Press(Key.Escape);
        await Answered("Escape", false);
        longest += new string('W', WebAddress.MaxLength - longest.Length);
        await Asked(longest);
        Check(!Box.HasScroll, "the longest address scrolls");
        await Look("longest");
        await ClickBox(0);
        for (int i = 0; i < 600 && went.Count == 0; i++) await Frames(1);
        Check(went.Count == 1 && went[0] == longest, "the longest address does not open whole");
        await Answered("Open of the longest", true);

        // another message box takes the place of the question, which then comes back and waits again
        await Asked(page);
        CrashReport.Show();
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        bool over = MessageBoxQueue.Current() is { Guarded: false };
        Check(over || Stands, "neither of the two boxes stands");
        GD.Print("own window web: " + (over ? "the other box stands over the question" : "the question stays"));
        if (over) await Press(Key.Escape);
        for (int i = 0; i < 600 && !Stands; i++) await Frames(1);
        await Waited();
        await ClickBox(0);
        await Answered("Open beside another message box", true);
        if (!MessageBoxQueue.IsIdle) { await Press(Key.Escape); await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout); }
        Check(MessageBoxQueue.IsIdle, "a message box stays");

        // over a window of ours: the keys are the question's, and the window stays
        await Opened(OwnWindow.Open(NewsWindow.NodeName, new NewsView(WhatsNew.All, false)));
        await Asked(page);
        await Look("over a window");
        await Press(Key.Escape);
        await Answered("Escape over a window", false);
        Check(GetTree().Root.GetNodeOrNull<OwnWindow>(NewsWindow.NodeName) != null, "the question's Escape closes the window under it");
        await Press(Key.Escape);
        await Closed("Escape");

        // always, and then unasked
        await Asked(page);
        Boxes.Tick(0);
        await Look("always");
        await ClickBox(0);
        await Answered("Open with always", true);
        Check(Settings.WebSites.Length == 1, "the site is not in the settings");
        webClock += WebQuestions.LongPauseMs;
        WebBrowser.Questions.May(page, WebReason.Server, went.Add);
        await Answered("a remembered site", true);
        WebBrowser.Questions.Sites.Clear();
    }

    async Task<WebSitesWindow> List(string name)
    {
        var w = WebSitesWindow.Open();
        Check(w != null && WebSitesWindow.Open() == w, $"{name}: not one window");
        if (w == null) return null;
        for (ulong end = Time.GetTicksMsec() + 60_000; !w.IsViewShown && Time.GetTicksMsec() < end;) await Frames(1);
        await LookAtList(name);
        return w;
    }

    async Task LookAtList(string name)
    {
        await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
        var w = WebSitesWindow.Current;
        Check(w is { IsViewShown: true }, $"{name}: the window does not show");
        if (w == null) return;
        bool phone = PhoneUi.Chosen(GetWindow());
        Check((w.Phone != null) == phone && (w.Desktop != null) != phone, $"{name}: the wrong kind of window");
        using var image = await Picture(name);
        var rows = w.Controller.Native.Rows;
        GD.Print($"own window sites {name}: {rows.Count} lines, {w.Controller.Ticked.Count} ticked");
        if (w.Movie.View.Native is not PhonePageCanvas canvas) return;
        foreach (string f in PhoneMeasure.Of(canvas.Page, canvas.Set.Ink, canvas.Set.Art, image).Faults) Check(false, $"{name}: {f}");
    }

    /// <summary>A press on a part of the list: <paramref name="name"/> on a phone, <paramref name="place"/> on a desktop.</summary>
    async Task ClickList(string name, ChatRect place)
    {
        if (WebSitesWindow.Current is not { IsViewShown: true } w) { Check(false, $"no window for a press on {name}"); return; }
        if (w.Phone is { } page)
        {
            var area = page.Areas.FirstOrDefault(a => a.Find(name) != null);
            if (area == null) { Check(false, "no " + name); return; }
            var p = area.Find(name);
            var box = area.Parts.Contains(p) ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
            await ClickPixel(new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f));
        }
        else await ClickAt(((Node2D)w.Movie.View.Native).GetGlobalTransformWithCanvas() * new Vector2((float)(place.X + place.W / 2), (float)(place.Y + place.H / 2)));
    }

    Task ClickSite(int row) =>
        ClickList("room " + row, new(RoomPickWindow.Rows.X, RoomPickWindow.Rows.Y + row * RoomPickWindow.RowHeight, RoomPickWindow.Rows.W, RoomPickWindow.RowHeight));

    async Task ListGone(string by)
    {
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        Check(WebSitesWindow.Current == null && GetTree().Root.GetNodeOrNull(WebSitesWindow.NodeName) == null, by + " does not close the list");
    }

    async Task Sites()
    {
        var sites = WebBrowser.Questions.Sites;
        sites.Clear();
        await List("empty");
        await Press(Key.Escape);
        await ListGone("Escape");
        for (int i = 0; i < 12; i++) sites.Add("home.example:6000", i == 1 ? string.Concat(Enumerable.Repeat(new string('w', 60) + ".", 4)) + "example:443" : $"site{i}.example:443");
        await List("full");
        await ClickSite(0);
        await LookAtList("one without its tick");
        await ClickList("cancel", RoomPickWindow.CancelButton);
        await ListGone("Cancel");
        Check(sites.Count == 12, "Cancel takes a site off the list");
        await List("again");
        await ClickSite(0);
        await ClickList("ok", RoomPickWindow.OkButton);
        await ListGone("OK");
        Check(sites.Count == 11 && Settings.WebSites.Length == 11, $"{sites.Count} sites after one was taken off");
        await List("before the back key");
        await ClickList("recommended", RoomPickWindow.AllWideBox);
        await LookAtList("every address asks");
        await Back();
        await ListGone("the back key");
        Check(sites.Count == 11, "the back key takes the sites off");
        await List("before all");
        await ClickList("recommended", RoomPickWindow.AllWideBox);
        await ClickList("ok", RoomPickWindow.OkButton);
        await ListGone("OK with no tick");
        Check(sites.Count == 0 && Settings.WebSites.Length == 0, "the sites are not forgotten");
        await List("before the pad");
        // as the lobby and the HUD hand it on: to the window, else as Escape
        var pad = new PadFocus();
        IPadWindow taken = WebSitesWindow.Current.Movie.PadWindow;
        Check(PhoneUi.Chosen(GetWindow()) || taken is { TakesPad: true }, "the list has no places for the pad");
        pad.Enter(taken, shown: true);
        if (!pad.Act(PadAct.Cancel)) await Press(Key.Escape);
        await ListGone("the pad's cancel");
    }
}
