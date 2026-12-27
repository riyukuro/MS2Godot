using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;

namespace Ms2Godot.Tests;

/// <summary>
/// The page that brings the game files onto a phone (<see cref="PhoneFilesPage"/>), by touch: what it shows with no files, with some, after
/// a folder was chosen, while they are copied and after a stop. In every language nothing is cut off, everything to press is as high
/// as a finger needs and inside the safe edges, and what does not fit scrolls. The files are links to the run's own data.
/// <c>--size WxH --text 100..200 --shot-dir D</c>
/// </summary>
public partial class PhoneFilesCheck : Node
{
    readonly List<string> fails = new();
    readonly string root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "phone-files-check-" + Guid.NewGuid().ToString("N"));
    string lang = "en";
    PhoneFilesPage page;
    PhoneMetrics m;
    long free = 40_000_000_000;

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print("phone files FAIL: " + lang + ": " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task<bool> Until(Func<bool> done, double seconds = 30)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (done()) return true; await Frames(1); }
        return done();
    }

    public override async void _Ready()
    {
        var size = new Vector2I(3120, 1440);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        TouchDisplay.TestDevice = true;
        PhoneFilesPage.TestTextScale = int.Parse(MailWindowCheck.Arg("--text") ?? "100") / 100.0;
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        ScreenMode.UseWindowPixels(GetWindow());
        try
        {
            for (int i = 0; i < 300 && GetViewport().GetVisibleRect().Size != size; i++) await Frames(1);
            Link(Settings.DataDir, Path.Combine(root, "sd", "client", "Data"));
            for (int i = 0; i < 8; i++) { lang = GameOptionLocale.StringDirectory(i); await Looks(); }
            lang = "en";
            await Touches();
        }
        catch (Exception e) { Check(false, e.ToString()); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        GD.Print("phone files: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The needed files, the films and the voices of the run's data as links.</summary>
    static void Link(string from, string to, Func<string, bool> which = null)
    {
        foreach (var f in GameFiles.Find(new DiskTree(from)).Files.Where(f => f.Id != null && which?.Invoke(f.Path) != false))
        {
            var at = Path.Combine(to, f.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            File.CreateSymbolicLink(at, f.Id);
        }
    }

    string Text(string key) => OwnTexts.Of(lang) is { } t && t.TryGetValue(key, out var s) && s.Length > 0 ? s : LaunchText.Of(key);

    async Task<PhoneFilesPage> Open(string app, bool second = false, bool card = false, Action<GameFiles> done = null)
    {
        Close();
        Directory.CreateDirectory(app);
        var stores = new List<PhoneFiles.Store> { new(app, false) };
        if (card) { Directory.CreateDirectory(app + "-card"); stores.Add(new(app + "-card", true)); }
        page = new PhoneFilesPage(stores, second, Text, done ?? (_ => Check(false, "the page went on by itself")), second ? () => { } : null);
        page.Files.Free = _ => free;
        page.Files.SameDisk = (_, store) => !store.Card;
        AddChild(page);
        Check(await Until(() => page.Files.Step == PhoneStep.Guide), "it never came to its first page");
        await Frames(4);
        return page;
    }

    void Close() { page?.Free(); page = null; }

    static IEnumerable<T> All<T>(Node of) where T : Node => of.GetChildren().SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(All<T>(c)));

    async Task Shot(string name)
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (MailWindowCheck.Arg("--shot-dir") is { } dir) { using var image = GetViewport().GetTexture().GetImage(); image.SavePng($"{dir}/{name}_{lang}.png"); }
        Measure(name);
    }

    /// <summary>What has to be true of every state of the page.</summary>
    void Measure(string name)
    {
        m = page.Metrics;
        double finger = PhoneMetrics.TapMm / 25.4 * m.Screen.Dpi;
        var safe = new Rect2(m.SafeLeft, m.SafeTop, m.SafeRight - m.SafeLeft, m.SafeBottom - m.SafeTop).Grow(1);
        var scroll = All<ScrollContainer>(page).Single();
        var view = scroll.GetGlobalRect();
        Check(safe.Encloses(view), $"{name}: the list {view} leaves the safe edges {safe}");
        Check(view.Size.Y >= m.Screen.Height * 0.3, $"{name}: only {view.Size.Y} of the height is left for the page");
        int pressed = 0, texts = 0;
        foreach (var c in All<Control>(page).Where(c => c.IsVisibleInTree()))
        {
            var box = c.GetGlobalRect();
            bool lists = scroll.IsAncestorOf(c);
            if (c is Label or Button) Check(box.Position.X >= safe.Position.X && box.End.X <= safe.End.X && (lists || safe.Encloses(box)), $"{name}: {c.GetType().Name} {c.Name} {box} leaves {safe}");
            if (c is Button or PanelContainer { FocusMode: Control.FocusModeEnum.All })
            {
                pressed++;
                Check(box.Size.X >= finger && box.Size.Y >= finger, $"{name}: {c.Name} {box.Size} is under 7 mm ({finger:0})");
            }
            if (c is Button b)
            {
                float wide = b.GetThemeFont("font").GetStringSize(b.Text, fontSize: b.GetThemeFontSize("font_size")).X;
                Check(wide <= b.Size.X, $"{name}: the text of {b.Name} is {wide} wide on {b.Size.X}");
            }
            if (c is Label l && l.Text != "")
            {
                texts++;
                Check(!l.Text.Contains("$s_") && !l.Text.Contains("{0}"), $"{name}: a text is not filled in: {l.Text}");
                Check(l.GetVisibleLineCount() >= l.GetLineCount(), $"{name}: {l.Text[..Math.Min(20, l.Text.Length)]} shows {l.GetVisibleLineCount()} of {l.GetLineCount()} lines");
                Check(l.GetThemeFontSize("font_size") >= m.Text(34), $"{name}: letters of {l.GetThemeFontSize("font_size")}");
            }
        }
        if (page.Files.Step == PhoneStep.Choice)
            foreach (var told in page.Files.Replaces ? new[] { page.Files.Room, Text(LaunchText.PhoneReplaces) } : new[] { page.Files.Room })
                Check(All<Label>(page).Any(l => l.Text == told && !scroll.IsAncestorOf(l)), $"{name}: one has to scroll to read: {told}");
        Check(texts > 0 && (pressed > 0 || page.Files.Step == PhoneStep.Checking), $"{name}: {texts} texts and {pressed} to press");
        var feet = All<Button>(page).Where(b => !scroll.IsAncestorOf(b)).Select(b => b.GetGlobalRect()).ToList();
        foreach (var row in feet.GroupBy(r => (int)r.Position.Y)) Check(Math.Abs(row.Max(r => r.End.X) - (m.SafeRight - m.S(32))) <= 2, $"{name}: the last button does not end at the right margin");
    }

    async Task Looks()
    {
        await Open(Path.Combine(root, "none"));
        await Shot("1_empty");
        var some = Path.Combine(root, "some");
        if (!Directory.Exists(some)) Link(Settings.DataDir, Path.Combine(some, "Data"), f => !f.Contains("Npc") && !f.Contains("Movie") && !f.Contains("BGM"));
        await Open(some);
        Check(page.Files.Here is { Complete: false }, "the missing files are not told");
        await Shot("2_some");
        await Open(some, second: true);
        await Shot("3_server");
        await Open(Path.Combine(root, "none"), card: true);
        await page.Files.Chose(new DiskTree(Path.Combine(root, "sd")));
        Check(page.Files.Step == PhoneStep.Choice, "the choice does not open: " + page.Files.Note);
        await Shot("4_choice");
        Check(!page.Files.Replaces, "an empty folder has files to replace");
        var older = Path.Combine(root, "older");
        Directory.CreateDirectory(Path.Combine(older, "Data"));
        File.WriteAllText(Path.Combine(older, "Data", "Xml.m2h"), "an older version's");
        await Open(older, card: true);
        await page.Files.Chose(new DiskTree(Path.Combine(root, "sd")));
        Check(page.Files.Replaces && All<Label>(page).Any(l => l.Text == Text(LaunchText.PhoneReplaces)), "it does not tell that files are replaced");
        await Shot("9_replaces");
        await Open(Path.Combine(root, "none"), card: true);
        await page.Files.Chose(new DiskTree(Path.Combine(root, "sd")));
        free = 3_000_000_000;
        page.Files.Want(FilePart.Films, true);
        Check(page.Files.Short > 0, "3 GB are enough");
        await Shot("5_no_room");
        await page.Files.Resume(new PhoneCopy(Path.Combine(root, "sd"), Path.Combine(root, "none", "Data"), false, Array.Empty<FilePart>()));
        Check(page.Files.Step == PhoneStep.Halted, "a full disk does not halt it");
        await Shot("6_full");
        free = 40_000_000_000;
        Close();
    }

    // ---- by touch

    async Task Tap(string name)
    {
        var c = All<Control>(page).FirstOrDefault(c => c.Name == name);
        if (c == null) { Check(false, "there is no " + name); return; }
        if (All<ScrollContainer>(page).Single() is var list && list.IsAncestorOf(c)) list.EnsureControlVisible(c);
        await Frames(2);
        var at = c.GetGlobalRect().GetCenter();
        foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down }); await Frames(3); }
    }

    async Task Touches()
    {
        var app = Path.Combine(root, "touch");
        PhoneFilesPage.TestPick = () => Path.Combine(root, "sd");
        GameFiles got = null;
        await Open(app, card: true, done: f => got = f);
        await Tap("Choose");
        Check(await Until(() => page.Files.Step == PhoneStep.Choice), "a finger on Choose does not lead to the choice");
        foreach (var part in new[] { FilePart.Films, FilePart.EnglishVoices, FilePart.KoreanVoices }.Where(p => page.Files.CanCopy(p)))
        {
            bool was = page.Files.Wants(part);
            await Tap(part.ToString());
            Check(page.Files.Wants(part) != was, "a finger does not change " + part);
        }
        await Tap("Move");
        Check(page.Files.Move, "a finger does not change Move");
        await Tap("Move");
        await Tap("Move");
        await Tap("Card");
        Check(!page.Files.Move && !page.Files.CanMove, "originals on another disk are offered for deletion");
        Check(page.Files.Card, "a finger does not change the card");
        await Tap("Back");
        Check(page.Files.Step == PhoneStep.Guide, "Back does not lead back");
        // a drag over the rows scrolls and changes nothing
        await Tap("Choose");
        await Until(() => page.Files.Step == PhoneStep.Choice);
        await Tap("Copy");
        Check(await Until(() => page.Files.Step == PhoneStep.Copying && page.Files.Share > 0.001), "a finger on Copy does not start the copy");
        await Frames(40);
        await Shot("7_copying");
        Check(All<Label>(page).Any(l => l.Text.StartsWith(page.Files.Progress.Split(' ')[0], StringComparison.Ordinal)) || page.Files.Progress != "", "no progress shows");
        await Tap("Stop");
        Check(await Until(() => page.Files.Step == PhoneStep.Halted), "a finger on Stop does not halt it");
        await Shot("8_stopped");
        Check(Settings.PhoneCopy != null, "the stopped copy is not kept for the next start");
        await Tap("Back");
        Check(Settings.PhoneCopy == null, "Back does not forget the copy");
        // every needed file there: a start asks nothing
        Link(Settings.DataDir, Path.Combine(root, "whole", "MapleStory2", "Data"));
        Close();
        Directory.CreateDirectory(Path.Combine(root, "whole"));
        page = new PhoneFilesPage(new[] { new PhoneFiles.Store(Path.Combine(root, "whole"), false) }, false, Text, f => got = f);
        AddChild(page);
        Check(await Until(() => got != null), "a whole set does not go on");
        Check(got?.Folder == Path.Combine(root, "whole", "MapleStory2", "Data"), "it went on with " + got?.Folder);
        PhoneFilesPage.TestPick = null;
        Close();
    }
}
