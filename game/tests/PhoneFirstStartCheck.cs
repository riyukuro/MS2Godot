using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Formats.Options;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The note of a first start (<see cref="FirstRunScaleBanner"/>) on a phone: its text and its two buttons have the sizes of the windows
/// for fingers in every language, it stands inside the safe edges with the window's corners free, and a finger answers it.
/// <c>--size WxH --text 100..150 --shot-dir D</c></summary>
public partial class PhoneFirstStartCheck : Node
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print("first start FAIL: " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override async void _Ready()
    {
        var size = new Vector2I(3120, 1440);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TouchMode = TouchOptions.Mode.On;
        TouchDisplay.TestDevice = true;
        Settings.TextSize = int.Parse(MailWindowCheck.Arg("--text") ?? "100");
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        ScreenMode.UseWindowPixels(GetWindow());        // as the start screens and the HUD
        if (GameOptions.LanguagePickNeeded) GameOptions.ConfirmLanguage(GameOptions.PreselectedLanguage);
        typeof(GameOptions).GetField("offered", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, Enumerable.Range(0, 8).ToArray());
        try
        {
            for (int i = 0; i < 300 && GetViewport().GetVisibleRect().Size != size; i++) await Frames(1);
            await Run();
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("first start: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task<FirstRunScaleBanner> Open()
    {
        Settings.FirstRunUiScaleSuggested = 150;
        var b = FirstRunScaleBanner.Ensure(this);
        await Frames(6);
        Check(b is { Shown: true }, "the note is not there");
        return b;
    }

    async Task Tap(Rect2 box)
    {
        var at = box.GetCenter();
        foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down }); await Frames(4); }
    }

    async Task Run()
    {
        Check(PhoneUi.Chosen(GetWindow()), "this is no phone");
        var banner = await Open();
        var m = PhoneUi.MetricsFor(GetWindow(), PhonePartySearchWindow.LayoutWidth);
        var free = new Rect2(m.SafeLeft + m.Button + m.Gap, m.SafeTop, m.SafeRight - m.SafeLeft - 2 * (m.Button + m.Gap), m.SafeBottom - m.SafeTop);
        double finger = PhoneMetrics.TapMm / 25.4 * m.Screen.Dpi - 1;
        for (int i = 0; i < 8; i++)
        {
            string name = GameOptionLocale.StringDirectory(i);
            GameOptions.SwitchLanguageNow(i);
            await Frames(4);
            var parts = banner.Parts;
            GD.Print($"first start {name}: {banner.Box}, text {parts[0]}, buttons {parts[1]} {parts[2]}");
            Check(free.Encloses(banner.Box), $"{name}: {banner.Box} leaves {free}");
            foreach (var (box, letters) in parts)
            {
                Check(banner.Box.Encloses(box), $"{name}: {box} is not whole in the note {banner.Box}");
                Check(letters >= m.Text(40), $"{name}: a text of {letters}, not {m.Text(40)}");
                if (box != parts[0].Box) Check(box.Size.Y <= m.Button * 5 / 4, $"{name}: the button {box} is as high as the text");
                if (box != parts[0].Box) Check(box.Size.X >= finger && box.Size.Y >= finger, $"{name}: the button {box} is under 7 mm");
            }
            Check(parts[1].Box.Position.X - parts[0].Box.End.X >= m.Gap && parts[2].Box.Position.X - parts[1].Box.End.X >= m.Gap, $"{name}: its parts stand too close");
            Check(parts.All(p => Mathf.Abs(p.Box.GetCenter().Y - banner.Box.GetCenter().Y) <= 1), $"{name}: its parts are not in one line");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (MailWindowCheck.Arg("--shot-dir") is { } dir) { using var image = GetViewport().GetTexture().GetImage(); image.SavePng($"{dir}/{name}.png"); }
        }
        await Tap(banner.Parts[1].Box);
        Check(!IsInstanceValid(banner) && Settings.FirstRunUiScaleSuggested == 0, "a finger on the first button does not close it");
        Settings.UiScale = 150;
        banner = await Open();
        await Tap(banner.Parts[2].Box);
        Check(!IsInstanceValid(banner) && Settings.UiScale == GameOption.Interface.DefaultExperimentalScale, "a finger on the second button does not take the usual size");
    }
}
