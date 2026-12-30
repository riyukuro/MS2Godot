using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>
/// One-time dismissible tip banner shown on a fresh 1440p/4K install when <see cref="Settings.ApplyFirstRunUiScale"/>
/// initialized a readable UI scale. Offers one-click "Keep" or "Use 100%" (restoring the retail 100% scale live and
/// saving it to <c>user://settings.cfg</c>). Renders at <see cref="UiCanvasOrder.HudOverlay"/> (above the HUD and the
/// front-end scenes, under the NPC talk, the <see cref="MessageBoxLayer"/>, the <see cref="TooltipLayer"/> and the
/// <see cref="MouseCursorLayer"/>) and hides
/// automatically whenever a modal message box or <see cref="ModalDialogController"/> is open (event-driven, zero polling).
/// Creates no nodes and allocates nothing on normal launches. On a phone it has the sizes of the windows for fingers (<see cref="PhoneMetrics"/>).
/// </summary>
public sealed partial class FirstRunScaleBanner : CanvasLayer
{
    /// <summary>CanvasLayer above the HUD (<see cref="UiCanvasOrder.Hud"/>) and the front-end scenes, under the talk
    /// (<see cref="UiCanvasOrder.Talk"/>), the message box, the tooltip and the cursor, so a talk window, modal boxes and the
    /// software cursor always render on top.</summary>
    public const int BannerLayer = UiCanvasOrder.HudOverlay;

    static FirstRunScaleBanner instance;
    PanelContainer panel;
    Label textLabel;
    Button keepButton, classicButton;
    CenterContainer center;
    StyleBoxFlat style;
    HBoxContainer row;
    readonly List<(StyleBoxFlat Face, float Side)> faces = [];      // the buttons' looks with the margin of the PC's
    static readonly string[] ButtonStates = ["normal", "hover", "pressed", "hover_pressed"];
    float around;                           // what stands beside the text in its line, and clear of the window's edges
    int suggestedPercent;
    bool dismissed;

    /// <summary>Active banner instance if currently alive (for checks).</summary>
    public static FirstRunScaleBanner Instance => instance != null && IsInstanceValid(instance) ? instance : null;

    /// <summary>Whether the banner panel is currently visible.</summary>
    public bool Shown => panel is { Visible: true };

    /// <summary>Where the banner ends below the window's top; 0 while it is not up.</summary>
    public static float Bottom => Instance is { Shown: true } b ? b.panel.GetGlobalRect().End.Y : 0;

    /// <summary>The banner's box in the window, and its three texts (for checks).</summary>
    public Rect2 Box => panel?.GetGlobalRect() ?? default;
    public string[] Texts => [textLabel?.Text, keepButton?.Text, classicButton?.Text];
    /// <summary>The boxes of its text and two buttons, and their text sizes (for checks).</summary>
    public (Rect2 Box, int Size)[] Parts => [.. new Control[] { textLabel, keepButton, classicButton }.Select(c => (c.GetGlobalRect(), c.GetThemeFontSize("font_size")))];

    /// <summary>Ensures the one-time banner is shown if a fresh-install UI scale was suggested on this launch; otherwise no-op.</summary>
    public static FirstRunScaleBanner Ensure(Node any)
    {
        int pct = Settings.FirstRunUiScaleSuggested;
        if (pct <= GameOption.Interface.DefaultExperimentalScale) return null;
        if (instance != null && IsInstanceValid(instance)) return instance;
        instance = new FirstRunScaleBanner { Name = "FirstRunScaleBanner", suggestedPercent = pct };
        any.GetTree().Root.CallDeferred(Node.MethodName.AddChild, instance);
        return instance;
    }

    /// <summary>Triggers the Keep button handler (for checks).</summary>
    public void ClickKeep() => Dismiss();

    /// <summary>Triggers the Use 100% button handler (for checks).</summary>
    public void ClickUseClassic() => UseClassic();

    public override void _Ready()
    {
        Layer = BannerLayer;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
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

        row = new HBoxContainer();
        panel.AddChild(row);

        var font = LanguagePick.ReadableFont();     // a language may need the fallbacks
        textLabel = new Label { VerticalAlignment = VerticalAlignment.Center };
        textLabel.AddThemeFontOverride("font", font);
        textLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        row.AddChild(textLabel);

        Button Choice(System.Action pressed)
        {
            var b = new Button().Clicks();
            b.AddThemeFontOverride("font", font);
            b.Pressed += pressed;
            row.AddChild(b);
            foreach (string state in ButtonStates)
                if (b.GetThemeStylebox(state) is StyleBoxFlat face) { b.AddThemeStyleboxOverride(state, face = (StyleBoxFlat)face.Duplicate()); faces.Add((face, face.ContentMarginLeft)); }
            return b;
        }
        keepButton = Choice(Dismiss);
        classicButton = Choice(UseClassic);

        AddChild(root);
        SetProcess(false);
        Say();

        GameOptions.LanguageSwitched += Say;
        GetTree().Root.SizeChanged += Fit;
        MessageBoxQueue.ShownChanged += SyncModalVisibility;
        ModalDialogController.ModalChanged += SyncModalVisibility;
        SyncModalVisibility();
    }

    /// <summary>The texts in the language of the moment: the player may choose another one while the banner is up.</summary>
    void Say()
    {
        var words = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        textLabel.Text = string.Format(words.Str("$s_ms2godot_scale_set"), suggestedPercent,
            words.Str("$s_gameoption_title"), words.Str("$s_gameoption_category_interface"));
        keepButton.Text = words.Str("$s_ms2godot_scale_keep");
        classicButton.Text = words.Str("$s_ms2godot_scale_classic");
        Fit();
    }

    /// <summary>The sizes of a PC's window, or of the windows for fingers with the edges a phone's cut-outs take. The corners of the
    /// window under it stay free there: its cross is in one of them.</summary>
    void Measure()
    {
        int text, label, left, right, high, between, corner, wide, tall, top;
        bool phone = PhoneUi.Chosen(GetWindow());
        if (phone)
        {
            var m = PhoneUi.MetricsFor(GetWindow(), PhonePartySearchWindow.LayoutWidth);
            (text, label, left, right, high, between, corner) = (m.Text(40), m.Text(42), 2 * m.Gap, m.Gap, m.Gap, m.Gap, m.S(12));
            (wide, tall, top) = (m.Button * 3 / 2, m.Button, m.SafeTop + m.Gap);
            around = left + right + 2 * between + 2 * (m.SafeLeft + m.Button + 2 * m.Gap);
        }
        else
        {
            float factor = Mathf.Max(1f, suggestedPercent / 100f);
            int Of(int size) => Mathf.RoundToInt(size * factor);
            (text, label, left, right, high, between, corner) = (Of(14), Of(13), Of(14), Of(10), Of(6), Of(10), Of(6));
            (wide, tall, top) = (0, 0, Of(14));
            around = left + right + 2 * between + 2 * top;
        }
        textLabel.AddThemeFontSizeOverride("font_size", text);
        foreach (var b in new[] { keepButton, classicButton })
        {
            b.AddThemeFontSizeOverride("font_size", label);
            b.CustomMinimumSize = new Vector2(wide, tall);
            b.SizeFlagsVertical = phone ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.Fill;
        }
        foreach (var (face, side) in faces) face.ContentMarginLeft = face.ContentMarginRight = phone ? 2 * between : side;
        style.SetCornerRadiusAll(corner);
        (style.ContentMarginLeft, style.ContentMarginRight, style.ContentMarginTop, style.ContentMarginBottom) = (left, right, high, high);
        row.AddThemeConstantOverride("separation", between);
        center.OffsetTop = top;
    }

    /// <summary>A text wider than the window leaves it takes more lines, so that the buttons stay in the window.</summary>
    void Fit()
    {
        Measure();
        float most = Mathf.Max(1f, GetTree().Root.GetVisibleRect().Size.X - around
            - keepButton.GetCombinedMinimumSize().X - classicButton.GetCombinedMinimumSize().X);
        float width = Mathf.Ceil(textLabel.GetThemeFont("font").GetStringSize(textLabel.Text, HorizontalAlignment.Left, -1, textLabel.GetThemeFontSize("font_size")).X);
        textLabel.AutowrapMode = width > most ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        textLabel.CustomMinimumSize = new Vector2(Mathf.Min(width, most), 0);
        center.QueueSort();     // the box grew with the longer of two texts while they were set
    }

    public override void _ExitTree()
    {
        GameOptions.LanguageSwitched -= Say;
        GetTree().Root.SizeChanged -= Fit;
        MessageBoxQueue.ShownChanged -= SyncModalVisibility;
        ModalDialogController.ModalChanged -= SyncModalVisibility;
        if (instance == this) instance = null;
    }

    void SyncModalVisibility()
    {
        if (!IsInstanceValid(panel)) return;
        panel.Visible = !dismissed && MessageBoxQueue.IsIdle && !ModalDialogController.IsModalDialogShown;
    }

    void UseClassic()
    {
        Settings.SaveUiScale(GameOption.Interface.DefaultExperimentalScale);
        Dismiss();
    }

    void Dismiss()
    {
        dismissed = true;
        Settings.FirstRunUiScaleSuggested = 0;
        if (IsInstanceValid(panel)) panel.Visible = false;
        QueueFree();
    }
}
