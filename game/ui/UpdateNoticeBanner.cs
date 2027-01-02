using System;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Formats.Update;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// Small non-blocking update notice shown on the Launcher and Login screens when <see cref="UpdateCheckHost"/>
/// detects a newer GitHub release. Its buttons: Update (<see cref="GameUpdate"/>; only where this build can do that), the notes of the new
/// version in the window that shows this one's, the release's page in the system browser (<see cref="WebBrowser.OpenExternal"/>, which respects
/// MS2_SHELL_OPEN_LOG in tests), and Later. Nothing is fetched before Update is pressed; then the banner tells how far it is.
/// On a phone it has the sizes of the windows for fingers (<see cref="Ms2.Ui.Phone.PhoneMetrics"/>), as <see cref="FirstRunScaleBanner"/>.
/// </summary>
public sealed partial class UpdateNoticeBanner : CanvasLayer
{
    PanelContainer panel;
    Label textLabel;
    Button updateButton, newsButton, openButton, dismissButton;
    Button[] Buttons => [updateButton, newsButton, openButton, dismissButton];
    CenterContainer center;
    StyleBoxFlat style;
    BoxContainer row;
    HBoxContainer buttons;
    UpdateNotice? shown;
    System.Collections.Generic.IReadOnlyList<Ms2.Ui.Launch.WhatsNew.Version> news = [];
    UpdatePhase told;
    long toldMb = -1;
    bool wentBack;

    static UpdateNoticeBanner instance;

    /// <summary>Where the banner ends below the window's top; 0 while it is not up.</summary>
    public static float Bottom => instance?.panel is { Visible: true } p ? p.GetGlobalRect().End.Y : 0;

    /// <summary>The boxes of the banner, its text and the buttons that show, and their text sizes (for checks).</summary>
    public (Rect2 Box, int Size)[] Parts => [(panel.GetGlobalRect(), 0), .. Array.ConvertAll<Control, (Rect2, int)>([textLabel, .. Array.FindAll(Buttons, b => b.Visible)], c => (c.GetGlobalRect(), c.GetThemeFontSize("font_size")))];

    /// <summary>Exposes the current shown notice for automated checks.</summary>
    public UpdateNotice? ShownNotice => panel is { Visible: true } ? shown : null;

    /// <summary>Triggers the Open release button click handler (for tests).</summary>
    public void ClickOpenRelease() => OnOpenPressed();

    public override void _Ready()
    {
        instance = this;
        Layer = 110;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };

        center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        center.AddChild(panel);
        root.AddChild(center);

        style = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.14f, 0.20f, 0.92f),
            BorderColor = new Color(0.38f, 0.68f, 0.96f, 0.90f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
        };
        panel.AddThemeStyleboxOverride("panel", style);

        row = new BoxContainer();
        panel.AddChild(row);

        textLabel = new Label();
        textLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        row.AddChild(textLabel);

        buttons = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        row.AddChild(buttons);
        Button Add(Action pressed)
        {
            var b = new Button().Clicks();
            b.Pressed += pressed;
            buttons.AddChild(b);
            return b;
        }
        updateButton = Add(OnUpdatePressed);
        newsButton = Add(OnNewsPressed);
        openButton = Add(OnOpenPressed);
        dismissButton = Add(OnDismissPressed);

        AddChild(root);
        SetProcess(false);
        Fit();
        GetTree().Root.SizeChanged += Fit;
        UiScale.Changed += Fit;

#if MS2_TESTHOOKS
        if (TestHooks.Env(Hook.UPDATE_RUN) is { Length: > 0 } run) AddChild(new Ms2Godot.Tests.UpdateRun(this, run));
#endif
        UpdateCheckHost.CheckCompleted += OnCheckCompleted;
        MessageBoxQueue.ShownChanged += Cover;
        Cover();
        wentBack = GameUpdate.TakeWentBack();
        if (wentBack) Tell();
        if (UpdateCheckHost.Available is { } existing)
            ShowNotice(existing);
        else if (!UpdateCheckHost.Completed && Settings.UpdateCheck)
            UpdateCheckHost.StartOnce();
    }

    public override void _ExitTree()
    {
        UpdateCheckHost.CheckCompleted -= OnCheckCompleted;
        MessageBoxQueue.ShownChanged -= Cover;
        GetTree().Root.SizeChanged -= Fit;
        UiScale.Changed -= Fit;
        if (instance == this) instance = null;
    }

    /// <summary>The sizes of a PC's window, or a phone's. The corners of the window under it stay free there: its cross is in one of them.</summary>
    void Fit()
    {
        // letters and room as in our windows, which grow with the screen (DesktopSize)
        bool phone = PhoneUi.Chosen(GetWindow());
        var pixels = ScreenMode.PixelSize(GetWindow());
        double k = phone ? 1 : new Ms2.Ui.Phone.DesktopSize(0.345, 0.29).On(pixels.X, pixels.Y, UiScale.For(pixels), UiScale.ExtraScalePercent / 100.0);
        int S(double reference) => (int)Math.Round(reference * k);
        double letters = Settings.TextSize / 100.0;
        int text = S(50 * letters), label = S(47 * letters), left = S(48), right = S(34), high = S(20), between = S(34), corner = S(20), wide = 0, tall = 0, top = S(48);
        float around = 0f;
        if (phone)
        {
            var m = PhoneUi.MetricsFor(GetWindow(), PhonePartySearchWindow.LayoutWidth);
            (text, label, left, right, high, between, corner) = (m.Text(40), m.Text(42), 2 * m.Gap, m.Gap, m.Gap, m.Gap, m.S(12));
            (wide, tall, top) = (m.Button * 3 / 2, m.Button, m.SafeTop + m.Gap);
            around = left + right + 2 * between + 2 * (m.SafeLeft + m.Button + 2 * m.Gap);
        }
        textLabel.AddThemeFontSizeOverride("font_size", text);
        foreach (var b in Buttons)
        {
            b.AddThemeFontSizeOverride("font_size", label);
            float words = !phone ? 0f : b.GetThemeFont("font").GetStringSize(b.Text, HorizontalAlignment.Left, -1, label).X + 4 * between;
            b.CustomMinimumSize = new Vector2(Mathf.Max(wide, Mathf.Ceil(words)), tall);
            b.SizeFlagsVertical = phone ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.Fill;
        }
        style.SetCornerRadiusAll(corner);
        (style.ContentMarginLeft, style.ContentMarginRight, style.ContentMarginTop, style.ContentMarginBottom) = (left, right, high, high);
        row.AddThemeConstantOverride("separation", between);
        buttons.AddThemeConstantOverride("separation", between);
        center.OffsetTop = top;
        // a text wider than the window leaves it takes more lines, over the buttons where they leave it no room beside them
        float width = Mathf.Ceil(textLabel.GetThemeFont("font").GetStringSize(textLabel.Text, HorizontalAlignment.Left, -1, text).X);
        float screen = GetTree().Root.GetVisibleRect().Size.X - (phone ? around : left + right + 4 * between), side = buttons.GetCombinedMinimumSize().X;
        row.Vertical = width + between + side > screen;
        float most = Mathf.Max(1f, row.Vertical ? screen : screen - side);
        textLabel.AutowrapMode = width > most ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        textLabel.CustomMinimumSize = new Vector2(Mathf.Min(width, most), 0f);
        textLabel.VerticalAlignment = VerticalAlignment.Center;
        center.QueueSort();
    }

    void OnCheckCompleted()
    {
        if (shown != null || !Settings.UpdateCheck) return;
        if (UpdateCheckHost.Available is { } notice)
            ShowNotice(notice);
    }

    void ShowNotice(UpdateNotice notice)
    {
        if (!IsInstanceValid(panel) || !IsInstanceValid(textLabel)) return;
        shown = notice;
        news = Ms2.Ui.Launch.WhatsNew.Ahead(notice.Notes, Ms2.Ui.Launch.WhatsNew.All);
        openButton.TooltipText = notice.Url;
        Tell();
    }

    /// <summary>The words and buttons for how far it is.</summary>
    void Tell()
    {
        told = GameUpdate.Phase;
        long mb = toldMb = GameUpdate.Done >> 20, all = GameUpdate.All >> 20;
        string problem = GameUpdate.Problem, problemWith = GameUpdate.ProblemWith;
        bool waits = told == UpdatePhase.Ready || shown is { } n && GameUpdate.Waiting == n.Tag, can = shown is { Signed: true } s && GameUpdate.CanUpdate(s.Tag), notOurs = GameUpdate.NotOurs;
#if MS2_TESTHOOKS
        if (test != null)
        {
            (told, mb, all, problem) = (test switch { "loading" => UpdatePhase.Loading, "unpacking" => UpdatePhase.Unpacking, "ready" => UpdatePhase.Ready, "failed" or "file" or "unsigned" => UpdatePhase.Failed, _ => UpdatePhase.None },
                98, 141, "This version did not start on this PC. Get it from the release page.");
            if (test == "file") (problem, problemWith) = ("Your {0} has the name of a file of the new version. Move it to another folder, then press Update again.", "data_MS2Godot_windows_x86_64/System.Linq.dll");
            if (test == "unsigned") problem = "The new version could not be confirmed as ours. Nothing was downloaded.";
            (waits, can, wentBack, notOurs) = (test == "ready", true, test == "back", test == "unsigned");
        }
#endif
        bool busy = told is UpdatePhase.Loading or UpdatePhase.Unpacking;
        textLabel.Text = waits ? OwnWords.Of("The new version is ready. It takes this one's place when the game starts again.")
            : told == UpdatePhase.Loading ? all > 0 ? OwnWords.Of("Downloading the new version: {0} of {1} MB", mb, all) : OwnWords.Of("Downloading the new version...")
            : told == UpdatePhase.Unpacking ? OwnWords.Of("Checking and unpacking the new version...")
            : told == UpdatePhase.Failed ? OwnWords.Of(problem, problemWith)
            : wentBack ? OwnWords.Of("The new version did not start. This is still the one before.")
            : OwnWords.Of("Update available: {0}", ReleaseName.Shown(shown?.Tag));
        updateButton.Text = OwnWords.Of(waits ? "Restart now" : notOurs ? "Try again" : "Update");
        newsButton.Text = OwnWords.Of("What's new");
        openButton.Text = OwnWords.Of("Open release");
        dismissButton.Text = OwnWords.Of(waits ? "At the next start" : busy ? "Cancel" : "Later");
        updateButton.Visible = waits || !busy && !wentBack && can;
        // the notes come from the same page as the link
        newsButton.Visible = !busy && !notOurs && news.Count > 0;
        openButton.Visible = !busy && !waits && !notOurs && shown != null;
        SetProcess(told == GameUpdate.Phase && busy);       // only a download is looked at in every frame
        Fit();
        panel.Visible = true;
    }

    public override void _Process(double delta)
    {
        if (GameUpdate.Phase != told || GameUpdate.Done >> 20 != toldMb) Tell();
    }

#if MS2_TESTHOOKS
    string test;
    public static readonly string[] TestStates = ["offer", "loading", "unpacking", "ready", "failed", "file", "unsigned", "back"];
    /// <summary>The banner as it is in one of <see cref="TestStates"/>, null = as it is.</summary>
    public void ShowForTest(string state) { (test, wentBack) = (state, false); Tell(); }
    public string[] ButtonTexts => Array.ConvertAll(Array.FindAll(Buttons, b => b.Visible), b => b.Text);
    public void ClickNews() => newsButton.EmitSignal(BaseButton.SignalName.Pressed);
#endif

    /// <summary>Triggers the Update or Restart now button (for tests).</summary>
    public void ClickUpdate() { if (updateButton.Visible) OnUpdatePressed(); }

    void OnUpdatePressed()
    {
        if (GameUpdate.Phase == UpdatePhase.Ready || shown is { } w && GameUpdate.Waiting == w.Tag)
        {
            if (!GameUpdate.Restart(GetTree())) OnDismissPressed();
            return;
        }
        if (shown is not { } notice) return;
        GameUpdate.Get(notice.Tag);
        Tell();
    }

    /// <summary>The window lies under this layer and fills a phone's screen: the banner is back when it goes.</summary>
    void OnNewsPressed()
    {
        if (NewsWindow.Open(news) is not { } window) return;
        behindNews = true;
        Cover();
        window.TreeExited += () => { if (IsInstanceValid(this)) { behindNews = false; Cover(); } };
    }

    bool behindNews;

    /// <summary>A message box (the notice of a crash, a server's question) takes every click on the page, and this layer lies over its dimming:
    /// the banner waits out of sight like the rest of the page under the box, and is back when the box goes, instead of lighting up
    /// with buttons that do nothing.</summary>
    void Cover() => Visible = !behindNews && MessageBoxQueue.IsIdle;

    void OnOpenPressed()
    {
        if (shown is { } notice && UpdateCheck.IsSafeReleaseUrl(notice.Url, UpdateCheckHost.ResolveRepository()))
            WebBrowser.OpenExternal(notice.Url);
    }

    void OnDismissPressed()
    {
        if (GameUpdate.Phase is UpdatePhase.Loading or UpdatePhase.Unpacking) { GameUpdate.Cancel(); return; }      // the offer is there again
        UpdateCheckHost.Dismiss();
        shown = null;
        if (IsInstanceValid(panel)) panel.Visible = false;
    }
}
