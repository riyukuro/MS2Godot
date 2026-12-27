using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;

namespace Ms2Godot.Tests;

/// <summary>
/// What lies over the page takes the mouse and the finger, with events that come in the way a player's do (--only options for this part
/// alone): the options window, a message box and the settings backup window. The page under them takes none, and has them again after.
/// </summary>
public partial class ServerListCheck
{
    /// <summary>A press and a release at a pixel of the picture: a finger on the page for fingers, the mouse on the others.</summary>
    async Task Click(Vector2 at, bool finger)
    {
        await LiveWait.Until(GetTree(), () => false, 24);       // a press where the last one was would be that one's second
        if (finger) { await Finger(GetViewport().GetFinalTransform() * at); return; }
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        await Frames(2);
        foreach (bool down in new[] { true, false })
        {
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, true);
            await Frames(2);
        }
    }

    MovieDialog Dialog => page.Options?.Movie;
    PhoneOptionWindow OnPhone => (Dialog?.View?.Native as Ui.Native.PhoneOptionCanvas)?.Window;
    OptionWindow OnDesktop => page.Options?.Host.Movie?.Native as OptionWindow;
    OptionForm Form => OnPhone?.Form ?? OnDesktop?.Form;

    Vector2 InWindow(OptionBox b)
    {
        var e = (Ms2.Avm2.Flash.AsDisplayObject)page.Options.Host.Movie.Host.Entity;
        return Dialog.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + b.X + b.Width / 2), (float)(e.y + b.Y + b.Height / 2));
    }

    /// <summary>The middle of a part of the options for fingers, brought into the view of its list.</summary>
    Vector2? InPhone(string name)
    {
        var w = OnPhone;
        w.Settle();
        foreach (var a in w.Areas.Reverse())
        {
            if (a.Hidden || a.Find(name) is not { } p) continue;
            var b = p.Box;
            if (!a.Parts.Contains(p))
            {
                a.List.Show(p);
                w.Mark(a);
                w.Settle();
                b = a.Find(name).Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset);
            }
            return Dialog.View.GetGlobalTransformWithCanvas() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f);
        }
        return null;
    }

    async Task Tap(string name, string when)
    {
        if (InPhone(name) is { } at) await Click(at, true);
        else Check(false, $"{when}: no part {name}");
    }

    /// <summary>Another page and a check box of the options, there and back.</summary>
    async Task UseOptions(string when)
    {
        var s = page.Servers;
        var before = (s.Chosen, s.Question, Done: done.Count);
        bool phone = OnPhone != null;
        if (Form == null) { Check(false, when + ": the options have no window of ours"); return; }
        var first = Form.Current;
        var other = Form.CurrentGroup.Sheets.FirstOrDefault(x => x != first && Form.Reachable(x)) ?? Form.Groups.Where(g => g.Enabled && g != Form.CurrentGroup).Select(g => g.Sheets.First(Form.Reachable)).First();
        async Task Go(OptionSheet to)
        {
            if (phone)
            {
                if (OnPhone.Areas.All(a => a.Find("page " + to.Index) == null)) await Tap("group " + Form.Groups.ToList().IndexOf(to.Group), when);
                if (Form.Current != to) await Tap("page " + to.Index, when);
                return;
            }
            if (Form.CurrentGroup != to.Group) await Click(InWindow(OnDesktop.Box(new OptionHit(OptionSpot.Group, Form.Groups.ToList().IndexOf(to.Group)))), false);
            if (Form.Current != to && to.Group.Sheets.Count > 1) await Click(InWindow(OnDesktop.Box(new OptionHit(OptionSpot.Sheet, to.Group.Sheets.Where(x => x.Listed).ToList().IndexOf(to)))), false);
        }
        await Go(other);
        Check(Form.Current == other, $"{when}: a press opens the page {other.Label}, not {Form.Current?.Label}");
        await Go(first);
        Check(Form.Current == first, $"{when}: and one the page {first.Label} again, not {Form.Current?.Label}");

        OptionControl box = null;
        foreach (var sheet in Form.Groups.Where(g => g.Enabled).SelectMany(g => g.Sheets).Where(x => Form.Reachable(x)).OrderBy(x => x != Form.Current))
        {
            Form.Open(sheet);
            await Frames(3);
            box = Form.Current.Rows.FirstOrDefault(c => c.Kind == OptionKind.Check && c.Takes && c.Owner == null && (phone ? InPhone(c.Name) != null : OnDesktop.BoxOf(c).Bottom < OptionWindow.ViewY + OptionWindow.ViewHeight));
            if (box != null) break;
        }
        if (box == null) { Check(false, when + ": no check box on any page"); return; }
        for (int i = 0; i < 2; i++)
        {
            bool was = box.Selected;
            if (phone) await Tap(box.Name, when);
            else
            {
                var b = OnDesktop.BoxOf(box);
                await Click(InWindow(b with { Width = Math.Min(b.Width, 28), Height = Math.Min(b.Height, 28) }), false);
            }
            Check(box.Selected != was, $"{when}: press {i + 1} turns the check box {box.Name}");
        }
        Check(before == (s.Chosen, s.Question, done.Count), $"{when}: the page under it took a press: row {before.Chosen} to {s.Chosen}, question {s.Question}, {string.Join(", ", done.Skip(before.Done))}");
    }

    async Task CloseOptions(string when)
    {
        if (Form == null) return;
        if (OnPhone != null) await Tap("ok", when); else await Click(InWindow(OptionWindow.CloseBox), false);
        await LiveWait.Until(GetTree(), () => !page.Options.IsOpen || MessageBoxLayer.Instance.Shown, 120);
        if (MessageBoxLayer.Instance.Shown)
        {
            // what was changed is given up: the box over the options over the page
            GD.Print($"server list: {when}: the options ask \"{MessageBoxQueue.Current().Msg}\"");
            await LiveWait.Until(GetTree(), () => MessageBoxLayer.Instance.ButtonPoint(0) != null && !MessageBoxLayer.Instance.Controller.InputGuarded, 200);
            await Click(MessageBoxLayer.Instance.ButtonPoint(0) ?? default, page.Page is ServerPhonePage);
        }
        await LiveWait.Until(GetTree(), () => !page.Options.IsOpen, 200);
        Check(!page.Options.IsOpen, when + ": the closing button closes the options");
        if (page.Options.IsOpen) { page.Options.Close(); await Gone(); }
        await Frames(4);
    }

    /// <summary>The page has the mouse and the finger: a press chooses a row.</summary>
    async Task PageTakes(string when)
    {
        var s = page.Servers;
        foreach (int row in new[] { 1, 0 })
        {
            if (page.Page is ServerPlainPage)
            {
                var b = page.Page.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(x => x.IsVisibleInTree() && x.Text.Contains(s.NameOf(row)));
                if (b == null) { Check(false, $"{when}: no button of row {row}"); return; }
                await Click(b.GetGlobalRect().GetCenter(), false);
            }
            else await Press(ServerSpot.Row, "server " + row, row);
            await LiveWait.Frames(GetTree(), 30);     // no double press
            Check(s.Chosen == row && s.Question == ServerAsk.None, $"{when}: the page takes a press again (row {s.Chosen}, not {row}, {s.Question})");
        }
        done.Clear();
    }

    async Task Over()
    {
        MessageBoxLayer.Ensure(this);
        LauncherScene.Connect += Joined;
        LauncherScene.SinglePlayer += Single;
        var windows = Settings.TouchWindows;
        try
        {
            await Open(3);
            bool phone = page.Page is ServerPhonePage;
            done.Clear();
            await OpenOptions();
            await Picture("options-over");
            await UseOptions("options");
            await Picture("options-used");
            await CloseOptions("options");
            await PageTakes("after the options");
            await Boxes();
            await Backup();

            // the page is made again while they are open
            await OpenOptions();
            Settings.TouchWindows = phone ? TouchOptions.Mode.Off : TouchOptions.Mode.On;
            await LiveWait.Until(GetTree(), () => page.Page is ServerPhonePage != phone, 120);
            Check(page.Page is ServerPhonePage != phone, "the other look comes while the options are open: " + page.Page.GetType().Name);
            Settings.TouchWindows = windows;
            await LiveWait.Until(GetTree(), () => page.Page is ServerPhonePage == phone && OnPhone != null == phone, 120);
            await LiveWait.Frames(GetTree(), 40);
            await UseOptions("a new page");
            await CloseOptions("a new page");
            await PageTakes("the new page");

            await Sizes();

            // options that cannot be opened
            page.Options.GetNode("GameOptionLayer").Free();
            await Press(ServerSpot.Options, "options");
            await Frames(4);
            Check(page.Options == null, "the options could not be opened");
            await PageTakes("after a failed open");

            // and the plain page, coming while they are open
            await OpenOptions();
            page.Missing("a picture the check took away");
            await Frames(4);
            Check(page.Page is ServerPlainPage, "the plain page takes over");
            await UseOptions("the plain page");
            await Picture("options-plain");
            await CloseOptions("the plain page");
            await PageTakes("the plain page");
        }
        finally
        {
            Settings.TouchWindows = windows;
            LauncherScene.Connect -= Joined;
            LauncherScene.SinglePlayer -= Single;
        }
    }

    async Task Boxes()
    {
        var s = page.Servers;
        int chosen = s.Chosen, answer = -1;
        MessageBoxQueue.ShowWithCallback("Over the page", 1, (n, _) => { answer = n; return true; });
        await LiveWait.Until(GetTree(), () => MessageBoxLayer.Instance.ButtonPoint(0) != null, 200);
        await LiveWait.Until(GetTree(), () => !MessageBoxLayer.Instance.Controller.InputGuarded, 200);
        await LiveWait.Frames(GetTree(), 20);
        await Picture("box-over");
        if (MessageBoxLayer.Instance.ButtonPoint(0) is not { } at) { Check(false, "no message box"); return; }
        await Click(at, page.Page is ServerPhonePage);
        await LiveWait.Until(GetTree(), () => answer >= 0, 60);
        Check(answer >= 0, "a message box takes a press on its button");
        Check(s.Chosen == chosen && s.Question == ServerAsk.None && done.Count == 0, "and the page under it none");
        await LiveWait.Until(GetTree(), () => !MessageBoxLayer.Instance.Shown, 120);
        await PageTakes("after a message box");
    }

    async Task Backup()
    {
        var s = page.Servers;
        int chosen = s.Chosen;
        var backup = SettingsBackupDialog.OpenExport();
        await Frames(10);
        await Picture("backup-over");
        var close = backup.FindChildren("*", "Button", true, false).OfType<Button>().LastOrDefault(b => b.IsVisibleInTree() && b is not OptionButton);
        if (close == null) { Check(false, "the backup window has no button"); return; }
        await Click(GetViewport().GetVisibleRect().Size * new Vector2(.5f, .12f), page.Page is ServerPhonePage);
        Check(s.Chosen == chosen && s.Question == ServerAsk.None && done.Count == 0, "the page takes no press beside the backup window");
        string text = close.Text;
        await Click(close.GetGlobalRect().GetCenter(), page.Page is ServerPhonePage);
        await Frames(5);
        Check(!IsInstanceValid(backup) || !backup.IsInsideTree() || backup.IsQueuedForDeletion(), $"the backup window's button {text} closes it");
        await PageTakes("after the backup window");
    }

    /// <summary>Another resolution while the options are open: a full window's content alone, then a framed window's.</summary>
    async Task Sizes()
    {
        // sizes the options offer; a phone has its own
        var others = page.Page is ServerPhonePage ? new Vector2I[] { new(size.X * 3 / 4, size.Y * 3 / 4), size } : new Vector2I[] { new(1024, 768), new(1600, 900), size };
        foreach (bool full in new[] { true, false })
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, full, size.X, size.Y));
            await LiveWait.Frames(GetTree(), 30);
            await OpenOptions();
            foreach (var to in others)
            {
                var had = GetWindow().Size;
                ScreenMode.ApplyRequest(new WindowRequest(false, full, to.X, to.Y));
                await LiveWait.Frames(GetTree(), 60);
                string when = $"{(full ? "full window" : "window")} {to.X}x{to.Y}";
                GD.Print($"server list: {when}: the window {had} is now {GetWindow().Size}, the picture {ScreenMode.PixelSize(GetWindow())}, the options {Dialog?.View?.GetGlobalTransformWithCanvas()}");
                Check(Dialog.Fits(ScreenMode.PixelSize(GetWindow())), when + ": the options are placed for the size before");
                if (OnDesktop != null)
                {
                    var middle = InWindow(new OptionBox(0, 0, OptionWindow.CentredWidth, OptionWindow.CentredHeight));
                    var wanted = GetViewport().GetVisibleRect().GetCenter();
                    Check((middle - wanted).Length() < 3, $"{when}: the options stand around {middle}, not {wanted}");
                }
                await Picture($"options-{(full ? "full" : "framed")}-{to.X}");
                await UseOptions(when);
            }
            await CloseOptions(full ? "full window" : "window");
        }
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        await LiveWait.Frames(GetTree(), 30);
        await PageTakes("after the other sizes");
    }
}
