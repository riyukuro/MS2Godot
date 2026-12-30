using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui.Launch;

/// <summary>
/// The page that brings the player's own game files onto a phone (<see cref="PhoneFiles"/>): before the first start, and for a server that has
/// files of its own. There is no art of the client yet, so it is made of the engine's controls in the sizes and colours of the phone windows.
/// </summary>
sealed partial class PhoneFilesPage : Control
{
    /// <summary>The width the page is laid out for at the reference height.</summary>
    const int LayoutWidth = 2360;
    const double PollSeconds = 4;

    static readonly Color Ground = PhoneArt.Rgb(0x1a1d22), Title = PhoneArt.Rgb(PhoneKit.Gold), Ink = PhoneArt.Rgb(PhoneKit.OnCell), Quiet = PhoneArt.Rgb(PhoneKit.InField),
        Good = PhoneArt.Rgb(PhoneKit.Good), Bad = PhoneArt.Rgb(PhoneKit.Bad), Yellow = PhoneArt.Rgb(PhoneKit.Yellow);

    readonly PhoneFiles files;
    readonly Font font;
    PhoneMetrics m;
    ScrollContainer scroll;
    ProgressBar bar;
    Label progress, now;
    double sincePoll, sinceTime, clock;
    bool resuming;

    internal PhoneFiles Files => files;
    internal PhoneMetrics Metrics => m;

    /// <summary>The start of a phone without game files; <paramref name="done"/> gets the folder with them.</summary>
    /// <param name="stores">The app's own folders.</param>
    /// <param name="text">The page's texts; null: those of the phone's language, as no table of the client is there yet.</param>
    public PhoneFilesPage(IReadOnlyList<PhoneFiles.Store> stores, bool second, Func<string, string> text, Action<GameFiles> done, Action cancelled = null)
    {
        Name = "PhoneFilesPage";
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        font = LanguagePick.ReadableFont();
        this.cancelled = cancelled;
        string own = Language(OS.GetLocale());
        var words = OwnTexts.Of(own);
        files = new PhoneFiles(stores, second)
        {
            Text = text ?? (key => words != null && words.TryGetValue(key, out var t) && t.Length > 0 ? t : LaunchText.Of(key)),
            Pick = Pick, Open = Open, SameDisk = AndroidFiles.SameDisk,
            Keep = copy => Settings.PhoneCopy = copy?.Text(), Kept = PhoneCopy.Of(Settings.PhoneCopy), Release = Release, Changed = Build, Log = t => GD.Print("game files: " + t),
            InUse = Settings.CommonDataDir,
            Taken = ServerList.Load(ProjectSettings.GlobalizePath("user://" + ServerList.DefaultFileName)).Entries.Select(s => s.Files).Where(f => f != null).ToArray(),
            VoicesHere = () => own == "kr" ? FilePart.KoreanVoices : own == "cn" ? FilePart.ChineseVoices : FilePart.EnglishVoices,
        };
        files.Done = f => { files.Close(); done(f); };
    }

    readonly Action cancelled;

    /// <summary>The string folder of a locale such as "pt_BR", as <see cref="OwnTexts"/> names them.</summary>
    internal static string Language(string locale) => (locale ?? "").Split('_', '-')[0].ToLowerInvariant() switch
    {
        "ko" => "kr", "ja" => "jp", "zh" => "cn", "fr" => "fr", "de" => "de", "pt" => "pt", "es" => "es", _ => "en",
    };

    /// <summary>A test's way to a folder instead of the system's chooser: its path.</summary>
    internal static Func<string> TestPick;

    void Pick()
    {
        if (TestPick != null) { _ = files.Chose(new DiskTree(TestPick())); return; }
        if (!OperatingSystem.IsAndroid()) return;
        AndroidFiles.Pick(address =>
        {
            if (address == null || !IsInstanceValid(this)) return;
            var tree = AndroidFiles.Open(address);
            if (tree == null) files.NotOpened();
            else _ = files.Chose(tree);
        });
    }

    static IFileTree Open(string from) => from.StartsWith("content://", StringComparison.Ordinal) ? OperatingSystem.IsAndroid() ? AndroidFiles.Open(from) : null
        : System.IO.Directory.Exists(from) ? new DiskTree(from) : null;

    static void Release(string from) { if (OperatingSystem.IsAndroid() && from.StartsWith("content://", StringComparison.Ordinal)) AndroidFiles.Forget(from); }

    public override void _Ready()
    {
        DisplayServer.ScreenSetKeepOn(true);
        GetViewport().SizeChanged += Again;
        Build();
        Start();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Again;
        files.Close();
    }

    void Again() => CallDeferred(nameof(Build));

    async void Start()
    {
        var kept = files.Kept?.Second == files.Second ? files.Kept : null;
        await files.Look(go: kept == null && !files.Second);
        if (kept == null || !IsInstanceValid(this) || !IsInsideTree()) return;
        if (files.Second) { files.Offer(kept); return; }
        resuming = true;
        await files.Resume(kept);
        resuming = false;
    }

    public override void _Process(double delta)
    {
        clock += delta;
        if (files.Step == PhoneStep.Copying)
        {
            sinceTime += delta;
            if (bar == null || sinceTime < 0.5) return;
            sinceTime = 0;
            bar.Value = files.Share;
            string left = files.Left(Time.GetTicksMsec() / 1000.0);
            progress.Text = files.Progress + (left == "" ? "" : "   \u00b7   " + left);
            now.Text = files.FileNow;
        }
        // the PC may be copying right now
        else if (files.Step == PhoneStep.Guide && !resuming && (sincePoll += delta) >= PollSeconds) { sincePoll = 0; _ = files.Look(); }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationResumed && files?.Step == PhoneStep.Guide && IsInsideTree()) sincePoll = PollSeconds;
        // beside the server list the list's own back key comes here
        if (what == NotificationWMGoBackRequest && IsInsideTree() && !files.Second) GoBack();
    }

    internal void GoBack()
    {
        switch (files.Step)
        {
            case PhoneStep.Choice or PhoneStep.Halted or PhoneStep.Checking: files.Back(); break;
            case PhoneStep.Copying: files.Stop(); break;
            default: if (cancelled != null) { files.Close(); cancelled(); } else GetTree().Quit(0); break;
        }
    }

    // ---- the parts

    string T(string key) => files.Text(key);

    PhoneMetrics Sizes()
    {
        var (size, dpi, insets) = TouchDisplay.Read(GetViewport());
        double density = Math.Max(dpi, Math.Min(size.X, size.Y) * 25.4 / TouchLayout.ShortSideMm);
        return new PhoneMetrics(new PhoneScreen((int)size.X, (int)size.Y, density, (int)MathF.Ceiling(insets.X), (int)MathF.Ceiling(insets.Y), (int)MathF.Ceiling(insets.Z), (int)MathF.Ceiling(insets.W)),
            LayoutWidth, TextScale);
    }

    /// <summary>The phone's own text size, twice the usual at most: the game's is not chosen yet at a first start.</summary>
    static double TextScale => TestTextScale > 0 ? TestTextScale : Math.Max(Settings.TextSize / 100.0, OperatingSystem.IsAndroid() ? AndroidFiles.TextScale : 1);
    internal static double TestTextScale;

    static StyleBoxFlat Flat(Color ground, Color line, int width, int side, int top)
    {
        var s = new StyleBoxFlat { BgColor = ground, BorderColor = line };
        s.SetBorderWidthAll(width);
        (s.ContentMarginLeft, s.ContentMarginRight, s.ContentMarginTop, s.ContentMarginBottom) = (side, side, top, top);
        return s;
    }

    Label Words(string text, Color color, double size = 40)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeFontSizeOverride("font_size", m.Text(size));
        return l;
    }

    T Box<T>(Node parent, int gap) where T : BoxContainer, new()
    {
        var b = new T { MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b.AddThemeConstantOverride("separation", gap);
        parent.AddChild(b);
        return b;
    }

    /// <summary>A button as the phone windows have them: the main one yellow, no lower than a finger needs.</summary>
    Button Press(Node parent, string text, Action act, bool main = false)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(m.S(420), m.Button), MouseFilter = MouseFilterEnum.Pass }.ClicksOnTap();
        b.AddThemeFontSizeOverride("font_size", m.Text(44));
        var ink = PhoneArt.Rgb(PhoneKit.Ink);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) b.AddThemeColorOverride(c, ink);
        b.AddThemeColorOverride("font_disabled_color", PhoneArt.Rgb(PhoneKit.OffInk));
        uint ground = main ? PhoneKit.Yellow : 0xc9ced6u;
        foreach (var (state, color) in new[] { ("normal", ground), ("hover", ground), ("pressed", main ? 0xd9a800u : 0x9aa1abu), ("hover_pressed", main ? 0xd9a800u : 0x9aa1abu), ("disabled", 0x3a3f47u) })
        {
            var s = Flat(PhoneArt.Rgb(color), PhoneArt.Rgb(0x08090b), m.S(3), m.S(44), m.S(12));
            s.SetCornerRadiusAll(m.S(10));
            b.AddThemeStyleboxOverride(state, s);
        }
        var ring = Flat(Colors.Transparent, Ink, m.S(5), 0, 0);
        ring.SetCornerRadiusAll(m.S(10));
        b.AddThemeStyleboxOverride("focus", ring);
        b.Pressed += act;
        parent.AddChild(b);
        return b;
    }

    VBoxContainer Card(Node parent, string head)
    {
        var frame = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.Fill, MouseFilter = MouseFilterEnum.Pass };
        frame.AddThemeStyleboxOverride("panel", Flat(PhoneArt.Rgb(0x23272d), PhoneArt.Rgb(0x3c434d), m.S(3), m.S(32), m.S(28)));
        parent.AddChild(frame);
        var box = Box<VBoxContainer>(frame, m.S(20));
        if (head != null) box.AddChild(Words(head, Title, 46));
        return box;
    }

    /// <summary>A mark, and a line of text beside it: what is here, or what can be turned on and off with a tap on the whole row.</summary>
    sealed partial class Row : PanelContainer
    {
        public Mark Sign;
        public Action Tapped;
        public float Swipe;
        Vector2? from;

        public override void _GuiInput(InputEvent e)
        {
            if (Tapped == null) return;
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
            {
                if (b.Pressed) from = b.GlobalPosition;
                else if (from is { } at && at.DistanceTo(b.GlobalPosition) <= Swipe) { from = null; Tap(); }
                else from = null;
            }
            else if (e.IsActionPressed("ui_accept")) { AcceptEvent(); Tap(); }
        }

        void Tap() { ButtonClicks.Click(); Tapped(); }
    }

    sealed partial class Mark(bool on, bool box, Color color) : Control
    {
        public override void _Draw()
        {
            float s = Math.Min(Size.X, Size.Y), line = Math.Max(2, s / 14);
            var at = new Vector2((Size.X - s) / 2, (Size.Y - s) / 2);
            if (box) DrawRect(new Rect2(at + Vector2.One * line / 2, Vector2.One * (s - line)), color, false, line);
            if (on) DrawPolyline(new[] { at + new Vector2(s * 0.22f, s * 0.52f), at + new Vector2(s * 0.43f, s * 0.73f), at + new Vector2(s * 0.80f, s * 0.28f) }, color, line * 1.7f, true);
            else if (!box) DrawLine(at + new Vector2(s * 0.3f, s * 0.5f), at + new Vector2(s * 0.7f, s * 0.5f), color, line * 1.3f, true);
        }
    }

    void Line(Node parent, string text, bool on, Action tap = null, string name = null)
    {
        var row = new Row { Tapped = tap, Swipe = (float)m.Swipe, MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (name != null) row.Name = name;
        row.AddThemeStyleboxOverride("panel", tap == null ? new StyleBoxEmpty()
            : Flat(PhoneArt.Rgb(on ? 0x4a3d12u : 0x2c2f34u), PhoneArt.Rgb(on ? PhoneKit.Gold : 0x08090b), m.S(3), m.S(28), m.S(14)));
        if (tap != null) (row.CustomMinimumSize, row.FocusMode) = (new Vector2(0, m.Button), FocusModeEnum.All);
        parent.AddChild(row);
        var inside = Box<HBoxContainer>(row, m.S(24));
        // beside plain text it stands in the middle of the first line
        var side = tap == null ? new Vector2(m.Text(40), font.GetHeight(m.Text(38))) : Vector2.One * m.S(64);
        inside.AddChild(new Mark(on, tap != null, tap != null ? on ? Title : Quiet : on ? Good : Quiet)
            { CustomMinimumSize = side, SizeFlagsVertical = tap == null ? SizeFlags.ShrinkBegin : SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
        var words = Words(text, tap == null && !on ? Quiet : Ink, 38);
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        inside.AddChild(words);
    }

    // ---- the page

    PhoneStep shown = PhoneStep.Looking;

    /// <summary>Made anew at each change: there are few, and none while a copy runs.</summary>
    void Build()
    {
        if (!IsInsideTree()) return;
        int at = scroll != null && shown == files.Step ? scroll.ScrollVertical : 0;
        shown = files.Step;
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
        (bar, progress, now) = (null, null, null);
        m = Sizes();
        Theme = new Theme { DefaultFont = font, DefaultFontSize = m.Text(40) };
        var ground = new ColorRect { Color = Ground, MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(ground);
        var edge = new MarginContainer { MouseFilter = MouseFilterEnum.Pass };
        edge.SetAnchorsPreset(LayoutPreset.FullRect);
        int rim = m.S(32);
        foreach (var (side, by) in new[] { ("left", m.SafeLeft + rim), ("right", m.Screen.Width - m.SafeRight + rim), ("top", m.SafeTop + rim), ("bottom", m.Screen.Height - m.SafeBottom + rim) })
            edge.AddThemeConstantOverride("margin_" + side, by);
        AddChild(edge);
        var page = Box<VBoxContainer>(edge, m.S(24));
        page.AddChild(Words(files.Title, Title, 60));
        scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, ScrollDeadzone = (int)m.Swipe, FollowFocus = true, MouseFilter = MouseFilterEnum.Pass };
        page.AddChild(scroll);
        var body = Box<VBoxContainer>(scroll, m.S(24));
        if (files.Note != "") body.AddChild(Words(files.Note, files.Wrong ? Bad : Ink, 42));
        var foot = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Pass };
        foot.AddThemeConstantOverride("h_separation", m.S(24));
        foot.AddThemeConstantOverride("v_separation", m.S(16));
        var told = Box<VBoxContainer>(page, m.S(12));
        page.AddChild(foot);
        switch (files.Step)
        {
            case PhoneStep.Guide: Guide(body, foot); break;
            case PhoneStep.Choice: Choice(body, told, foot); break;
            case PhoneStep.Copying: Copying(body, foot); break;
            case PhoneStep.Halted:
                if (files.Progress != "") { body.AddChild(Words(files.Progress, Ink, 52)); Bar(body, files.Share); }
                Press(foot, T(LaunchText.PhoneBack), files.Back).Name = "Back";
                Press(foot, T(LaunchText.PhoneGoOn), () => _ = files.Copy(), true).Name = "GoOn";
                break;
            default: body.AddChild(Words(T(LaunchText.PhoneChecking), Ink, 44)); break;
        }
        told.Visible = told.GetChildCount() > 0;
        if (foot.GetChildren().OfType<Button>().LastOrDefault() is { Disabled: false } last) last.GrabFocus();
        if (at > 0) scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, at);
    }

    /// <summary>The app's name in the phone's folders: the one it is installed under.</summary>
    static string AppName
    {
        get
        {
            var parts = (AndroidPath ?? "").Split('/');
            int data = Array.LastIndexOf(parts, "files");
            return data > 0 ? parts[data - 1] : "org.ms2godot.client";
        }
    }
    static string AndroidPath => OperatingSystem.IsAndroid() ? OS.GetSystemDir(OS.SystemDir.Documents, false) : null;

    void Guide(VBoxContainer body, Container foot)
    {
        bool begun = files.Here != null;
        void State()
        {
            if (!begun) return;
            var card = Card(body, null);
            card.AddChild(Words(files.State, files.CanGo ? Good : files.Here.Closed ? Bad : Ink));
            if (!files.CanGo && !files.Here.Closed)
            {
                var (have, of) = files.Got;
                Bar(card, have / (double)of);
            }
        }
        if (files.Second)
            foreach (var set in files.Sets)
            {
                var it = set;
                Press(body, string.Format(T(LaunchText.PhoneUse), GameFolder.End(it.Folder)), () => files.Take(it));
            }
        State();
        if (!files.CanGo)
        {
            if (!begun && !files.Second) body.AddChild(Words(files.Intro, Ink));
            BoxContainer ways = m.TextScale > 1.35 ? Box<VBoxContainer>(body, m.S(24)) : Box<HBoxContainer>(body, m.S(24));
            var cable = Card(ways, T(LaunchText.PhoneCable));
            cable.AddChild(Words(string.Format(T(files.Second ? LaunchText.PhoneCableStepsSecond : LaunchText.PhoneCableSteps), AppName), Ink, 38));
            cable.AddChild(Words(T(LaunchText.PhoneCableOther), Quiet, 34));
            var folder = Card(ways, T(LaunchText.PhoneFolder));
            folder.AddChild(Words(T(LaunchText.PhoneFolderText), Ink, 38));
            folder.AddChild(Words(T(LaunchText.PhoneFolderNote), Quiet, 34));
            Press(folder, T(LaunchText.PhoneChoose), files.Choose, true).Name = "Choose";
        }
        var may = Card(body, T(LaunchText.PhoneCanLeave));
        foreach (var (text, here) in files.Optional) Line(may, text, here);
        body.AddChild(Words(T(LaunchText.PhoneUninstall), Yellow, 38));
        if (cancelled != null) Press(foot, T(LaunchText.Cancel), GoBack).Name = "Cancel";
        if (files.CanGo && !files.Second) Press(foot, T(LaunchText.PhoneChoose), files.Choose).Name = "Choose";
        if (files.CanGoWithout) Press(foot, T(LaunchText.PhoneStartWithout), files.Go).Name = "Without";
        if (files.CanGo) Press(foot, T(LaunchText.PhoneStart), files.Go, true).Name = "Start";
    }

    ProgressBar Bar(Node parent, double share)
    {
        var b = new ProgressBar { MaxValue = 1, Step = 0, Value = share, ShowPercentage = false, CustomMinimumSize = new Vector2(0, m.S(48)), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b.AddThemeStyleboxOverride("background", Flat(PhoneArt.Rgb(0x0f1115), PhoneArt.Rgb(0x3c434d), m.S(3), 0, 0));
        b.AddThemeStyleboxOverride("fill", Flat(PhoneArt.Rgb(PhoneKit.Yellow), PhoneArt.Rgb(0x3c434d), m.S(3), 0, 0));
        parent.AddChild(b);
        return b;
    }

    static readonly FilePart[] Parts = { FilePart.Films, FilePart.EnglishVoices, FilePart.KoreanVoices, FilePart.ChineseVoices };

    /// <summary>What a press on Copy needs and overwrites is <paramref name="told"/> under the list: it is read without scrolling.</summary>
    void Choice(VBoxContainer body, VBoxContainer told, Container foot)
    {
        Line(body, files.NeededLabel, true);
        foreach (var part in Parts)
            if (files.CanCopy(part)) { var p = part; Line(body, files.Label(p), files.Wants(p), () => files.Want(p, !files.Wants(p)), p.ToString()); }
        if (files.CanMove) Line(body, files.MoveLabel, files.Move, () => files.SetMove(!files.Move), "Move");
        if (files.HasCard) Line(body, files.CardLabel, files.Card, () => files.SetCard(!files.Card), "Card");
        told.AddChild(Words(files.Room, files.Short > 0 ? Bad : Ink, 42));
        if (files.Replaces) told.AddChild(Words(T(LaunchText.PhoneReplaces), Yellow, 38));
        body.AddChild(Words(T(LaunchText.PhoneUninstall), Yellow, 38));
        Press(foot, T(LaunchText.PhoneBack), files.Back).Name = "Back";
        var copy = Press(foot, T(LaunchText.PhoneCopy), () => _ = files.Copy(), true);
        (copy.Name, copy.Disabled) = ("Copy", files.Short > 0);
    }

    void Copying(VBoxContainer body, Container foot)
    {
        body.AddChild(new Control { CustomMinimumSize = new Vector2(0, m.S(60)), MouseFilter = MouseFilterEnum.Ignore });
        body.AddChild(progress = Words(files.Progress, Ink, 52));
        bar = Bar(body, files.Share);
        body.AddChild(now = Words(files.FileNow, Quiet));
        body.AddChild(Words(T(LaunchText.PhoneAwake), Ink));
        Press(foot, T(LaunchText.PhoneStop), files.Stop).Name = "Stop";
    }
}
