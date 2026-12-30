using System;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// Small non-blocking update notice shown on the Launcher and Login screens when <see cref="UpdateCheckHost"/>
/// detects a newer GitHub release. Opens the release URL in the system browser only when clicked (through
/// <see cref="WebBrowser.OpenExternal"/>, which respects MS2_SHELL_OPEN_LOG in tests) and can be dismissed.
/// On a phone it has the sizes of the windows for fingers (<see cref="Ms2.Ui.Phone.PhoneMetrics"/>), as <see cref="FirstRunScaleBanner"/>.
/// </summary>
public sealed partial class UpdateNoticeBanner : CanvasLayer
{
    PanelContainer panel;
    Label textLabel;
    Button openButton, dismissButton;
    CenterContainer center;
    StyleBoxFlat style;
    HBoxContainer row;
    UpdateNotice? shown;

    static UpdateNoticeBanner instance;

    /// <summary>Where the banner ends below the window's top; 0 while it is not up.</summary>
    public static float Bottom => instance?.panel is { Visible: true } p ? p.GetGlobalRect().End.Y : 0;

    /// <summary>The boxes of the banner, its text and its two buttons, and their text sizes (for checks).</summary>
    public (Rect2 Box, int Size)[] Parts => [(panel.GetGlobalRect(), 0), .. Array.ConvertAll<Control, (Rect2, int)>([textLabel, openButton, dismissButton], c => (c.GetGlobalRect(), c.GetThemeFontSize("font_size")))];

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

        row = new HBoxContainer();
        panel.AddChild(row);

        textLabel = new Label();
        textLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        row.AddChild(textLabel);

        openButton = new Button { Text = OwnWords.Of("Open release") }.Clicks();
        openButton.Pressed += OnOpenPressed;
        row.AddChild(openButton);

        var dismiss = dismissButton = new Button { Text = OwnWords.Of("Dismiss") }.Clicks();
        dismiss.Pressed += OnDismissPressed;
        row.AddChild(dismiss);

        AddChild(root);
        SetProcess(false);
        Fit();
        GetTree().Root.SizeChanged += Fit;

        UpdateCheckHost.CheckCompleted += OnCheckCompleted;
        if (UpdateCheckHost.Available is { } existing)
            ShowNotice(existing);
        else if (!UpdateCheckHost.Completed && Settings.UpdateCheck)
            UpdateCheckHost.StartOnce();
    }

    public override void _ExitTree()
    {
        UpdateCheckHost.CheckCompleted -= OnCheckCompleted;
        GetTree().Root.SizeChanged -= Fit;
        if (instance == this) instance = null;
    }

    /// <summary>The sizes of a PC's window, or a phone's. The corners of the window under it stay free there: its cross is in one of them.</summary>
    void Fit()
    {
        int text = 14, label = 13, left = 14, right = 10, high = 6, between = 10, corner = 6, wide = 0, tall = 0, top = 14;
        float around = 0f;
        bool phone = PhoneUi.Chosen(GetWindow());
        if (phone)
        {
            var m = PhoneUi.MetricsFor(GetWindow(), PhonePartySearchWindow.LayoutWidth);
            (text, label, left, right, high, between, corner) = (m.Text(40), m.Text(42), 2 * m.Gap, m.Gap, m.Gap, m.Gap, m.S(12));
            (wide, tall, top) = (m.Button * 3 / 2, m.Button, m.SafeTop + m.Gap);
            around = left + right + 2 * between + 2 * (m.SafeLeft + m.Button + 2 * m.Gap);
        }
        textLabel.AddThemeFontSizeOverride("font_size", text);
        foreach (var b in new[] { openButton, dismissButton })
        {
            b.AddThemeFontSizeOverride("font_size", label);
            float words = !phone ? 0f : b.GetThemeFont("font").GetStringSize(b.Text, HorizontalAlignment.Left, -1, label).X + 4 * between;
            b.CustomMinimumSize = new Vector2(Mathf.Max(wide, Mathf.Ceil(words)), tall);
            b.SizeFlagsVertical = phone ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.Fill;
        }
        style.SetCornerRadiusAll(corner);
        (style.ContentMarginLeft, style.ContentMarginRight, style.ContentMarginTop, style.ContentMarginBottom) = (left, right, high, high);
        row.AddThemeConstantOverride("separation", between);
        center.OffsetTop = top;
        // a text wider than the window leaves it takes more lines, so that the buttons stay in the window
        float width = Mathf.Ceil(textLabel.GetThemeFont("font").GetStringSize(textLabel.Text, HorizontalAlignment.Left, -1, text).X);
        float most = !phone ? width : Mathf.Max(1f, GetTree().Root.GetVisibleRect().Size.X - around
            - openButton.GetCombinedMinimumSize().X - dismissButton.GetCombinedMinimumSize().X);
        textLabel.AutowrapMode = width > most ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        textLabel.CustomMinimumSize = new Vector2(phone ? Mathf.Min(width, most) : 0f, 0f);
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
        textLabel.Text = OwnWords.Of("Update available: {0}", notice.Tag);
        openButton.TooltipText = notice.Url;
        Fit();
        panel.Visible = true;
    }

    void OnOpenPressed()
    {
        if (shown is { } notice && UpdateCheck.IsSafeReleaseUrl(notice.Url, UpdateCheckHost.ResolveRepository()))
            WebBrowser.OpenExternal(notice.Url);
    }

    void OnDismissPressed()
    {
        UpdateCheckHost.Dismiss();
        shown = null;
        if (IsInstanceValid(panel)) panel.Visible = false;
    }
}
