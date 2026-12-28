using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/register_window.tscn; args after `--`: --sizes WxH,WxH, --langs NAME,NAME, --scales N,N, --shot-dir DIR,
/// --phone, --classic): the login screen's button for a new account and its window, with the mouse, the keys and the fingers through the
/// engine's input. No server is asked: the offer is told and the answers are the check's. Without an offer the screen has nothing of it.
/// With --looks only the pictures of each language, size and scale of the interface and its texts are made and measured. No password is in a picture or a log.
/// </summary>
public partial class RegisterWindowCheck : Node
{
    /// <summary>An address kept for tests, where nobody answers.</summary>
    internal const string Host = "192.0.2.1";
    internal const int Port = 6553;

    public override void _Ready()
    {
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        if (!packs.Exists("Xml", "table/loginbgbgm.xml")) Flow.GameFlow.SelectLoginBackdrop(packs, null, _ => 0);
        LiveSession.UseServer(Host, Port);
        RegisterOffers.Learn(Host, Port, ExtensionSet.Empty);       // known, so that nobody is asked
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new RegisterWindowDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/login.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class RegisterWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Id = "newplayer", Password = "four words";
    readonly List<string> fails = new();
    readonly List<(string Id, string Password)> sent = new();
    TaskCompletionSource<RegisterAnswer> answer;
    string shots;
    int looked;
    bool phone, classic;
    LoginScene scene;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("register window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (done()) return true; await Frames(1); }
        return done();
    }
    T Of<T>(string field) => (T)typeof(LoginScene).GetField(field, Private)!.GetValue(scene);

    RegisterDesktopPage Desk => scene.AccountPage as RegisterDesktopPage;
    RegisterPhonePage Page => scene.AccountPage as RegisterPhonePage;
    RegisterForm Form => scene.AccountPage?.Form;

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        Check(looked > 0, "nothing was looked at");
        GD.Print(fails.Count == 0 ? $"register window: ok, {looked} looked at" : $"register window: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static int[] Numbers(string name, string other) => (MailWindowCheck.Arg(name) ?? other).Split(',').Select(int.Parse).ToArray();

    async Task Run()
    {
        var args = OS.GetCmdlineUserArgs();
        shots = MailWindowCheck.Arg("--shot-dir");
        (phone, classic) = (args.Contains("--phone"), args.Contains("--classic"));
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        TouchDisplay.TestDevice = phone;
        if (phone && !OS.HasEnvironment("MS2_TOUCH_DPI")) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", "400");
        Settings.OriginalInventory = classic;
        LoginScene.TestRegister = (id, password, _) => { sent.Add((id, password)); return (answer = new()).Task; };
        var sizes = (MailWindowCheck.Arg("--sizes") ?? "1280x720").Split(',').Select(static s => s.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : default).ToArray();
        ScreenMode.ApplyRequest(new WindowRequest(false, false, sizes[0].X, sizes[0].Y));
        if (!await Open("")) return;
        await NoOffer();
        if (!args.Contains("--looks"))
        {
            foreach (var size in sizes)
            {
                await Resize(size);
                await Works($"{size.X}x{size.Y}");
            }
            return;
        }
        var langs = MailWindowCheck.Arg("--langs")?.Split(',') ?? new[] { "" };
        GameOptions.CanSwitchLanguage(0);      // reads the player's file first
        foreach (var (name, value) in new (string, object)[] { ("offered", Enumerable.Range(0, 8).ToArray()), ("askLanguage", false) })
            typeof(GameOptions).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        foreach (string lang in langs)
        {
            if (lang.Length > 0)
            {
                int i = Enumerable.Range(0, 8).First(n => GameOptionLocale.StringDirectory(n).Equals(lang, StringComparison.OrdinalIgnoreCase));
                if (!GameOptions.CanSwitchLanguage(i)) { Check(false, "no texts in " + lang); continue; }
                GameOptions.SwitchLanguageNow(i);
                GetTree().ReloadCurrentScene();
                if (!await Open(lang + " ")) continue;
            }
            foreach (int text in Numbers("--scales", "100"))
            {
                Settings.TextSize = text;       // 150 at most
                UiScale.SetExtraScale(text);
                foreach (var size in sizes)
                {
                    await Resize(size);
                    await Looks($"{lang} {text} {size.X}x{size.Y}".Trim());
                }
            }
        }
    }

    async Task<bool> Open(string language)
    {
        var before = scene;
        if (!await Until(() => GetTree().CurrentScene is LoginScene s && s != before, 60)) { Check(false, language + "no login screen"); return false; }
        scene = (LoginScene)GetTree().CurrentScene;
        if (phone && scene.PhoneForm == null) scene.DrawingChanged();
        if (await Until(() => scene.DialogOpen && Of<LoginBackdrop>("background") != null, 40)) { await Seconds(1); return true; }
        Check(false, language + "no form");
        return false;
    }

    async Task Resize(Vector2I size)
    {
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        scene.DrawingChanged();
        await Seconds(1);
        Check(ScreenMode.PixelSize(GetWindow()) == size, $"the window is {ScreenMode.PixelSize(GetWindow())}, not {size}");
    }

    /// <summary>A server that says nothing of it: nothing is made, and nothing stands there. The word comes while the screen is open.</summary>
    async Task NoOffer()
    {
        Check(scene.AccountEntry == null && Of<object>("registerArt") == null, "a server without it has the button or its pictures");
        var without = await Picture(null);
        RegisterOffers.Learn(RegisterWindowCheck.Host, RegisterWindowCheck.Port, ExtensionSet.Of(ServerExtension.Register));
        Check(await Until(() => scene.AccountEntry is { Visible: true }, 10), "the button does not come with the server's word");
        await Seconds(0.3);
    }

    // ---- what it does

    static void Press(Vector2 at, bool down, bool finger)
    {
        if (finger) { Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down }); return; }
        if (down) Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down, Position = at, GlobalPosition = at });
    }

    async Task Click(Rect2 box)
    {
        Check(new Rect2(Vector2.Zero, ScreenMode.PixelSize(GetWindow())).Encloses(box), $"a press at {box} would be outside the screen");
        foreach (bool down in new[] { true, false }) { Press(box.GetCenter(), down, phone); await Frames(3); }
        await Seconds(phone ? 0.45 : 0.1);      // a press at the same place within 0.35 s belongs to the tap before
    }

    async Task Key(Key key, bool shift = false)
    {
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down, ShiftPressed = shift });
        await Frames(4);
    }

    async Task Type(string text)
    {
        foreach (char ch in text)
        {
            var key = char.IsAsciiLetter(ch) ? (Key)char.ToUpperInvariant(ch) : char.IsAsciiDigit(ch) || ch == ' ' ? (Key)ch : Godot.Key.None;
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = ch, Pressed = true });
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        }
        await Frames(4);
    }

    Rect2 BoxOf(AccountSpot spot)
    {
        if (Desk is { } d) return OnScreen(d.Window.BoxOf(spot));
        var w = Page.Window;
        var p = w.Page.Parts.Concat(w.Page.List.Parts).First(p => p.Name == spot switch { AccountSpot.Id => "id", AccountSpot.Password => "password", AccountSpot.Again => "again", _ => "send" });
        var b = new Rect2(p.Box.X, p.Box.Y, p.Box.W, p.Box.H);
        // of a field that is half out of sight a finger finds the other half
        return spot == AccountSpot.Send ? b : new Rect2(b.Position + new Vector2(w.View.X, w.View.Y - w.Page.List.Scroll.Offset), b.Size).Intersection(PhonePainter.R(w.View));
    }

    Rect2 OnScreen(ServerBox b) => new(Desk.Corner + new Vector2((float)b.X, (float)b.Y) * Desk.Unit, new Vector2((float)b.W, (float)b.H) * Desk.Unit);

    /// <summary>What the login form holds; its password is told by its length only.</summary>
    (string Id, int Password) Login => (scene.Controller.Id, scene.Controller.Password.Length);

    /// <summary>The line of the login form that has the keys: 1 the name, 2 the password.</summary>
    int LoginKeys
    {
        get
        {
            var line = As3View.FocusedInputField(out _);
            return line == null ? 0 : scene.Controller.InPassword ? 2 : 1;
        }
    }

    async Task OpenWindow(string tag)
    {
        Check(scene.AccountEntry is { Visible: true }, tag + ": no button");
        if (scene.AccountEntry == null) return;
        await Click(scene.AccountEntry.Box);
        Check(scene.AccountPage != null, tag + ": the button opens no window");
        Check((phone ? Page != null : Desk != null), tag + ": the window has another look");
        await Seconds(0.3);
    }

    async Task Works(string tag)
    {
        Form0(tag);
        // an id that was typed comes along, the password does not
        scene.Controller.TakeMade("");      // what the size before left there
        if (!phone)
        {
            if (LoginKeys == 2) await Key(Godot.Key.Tab);
            if (LoginKeys == 0) await Key(Godot.Key.Tab);
            await Type("half");
            await Key(Godot.Key.Tab);
            await Type("abc");
            Check(Login == ("half", 3), $"{tag}: typed into the form: {Login}");
        }
        await OpenWindow(tag);
        if (Form == null) return;
        Check(LoginKeys == 0, tag + ": the form under the window has the keys");
        if (phone)
        {
            Check(Page.Fields.Written < 0 && !(SystemKeyboard.Calls?.Any(static c => c.Show) ?? false), tag + ": the keyboard comes before a tap");
            Check(!Page.Window.Shows, tag + ": the passwords can be read when the page opens");
            SystemKeyboard.Test(this, ScreenMode.PixelSize(GetWindow()).Y * 0.55f);
            await Click(BoxOf(AccountSpot.Id));
            await Seconds(0.3);
            Check(Page.Fields.Written == 0 && Page.Window.Keyboard > 0, tag + ": a tap on the id does not bring the keyboard");
        }
        else
        {
            Check(Form.Id == "half" && Form.Password == "", tag + ": the id did not come along, or the password did");
            Check(scene.AccountPage.FocusName == nameof(AccountSpot.Id) && Desk.Fields.Written == 0, $"{tag}: the keys are on {scene.AccountPage.FocusName}");
            await Key(Godot.Key.A);         // over the end of the text: no letter without its sign
            Desk.Fields.Edits[0].SelectAll();
        }
        // a click where the form is reaches nothing of it
        if (!phone) { await Click(new Rect2(OnScreen(new ServerBox(RegisterWindow.Width / 2, 4, 1, 1)).Position, Vector2.One)); Check(LoginKeys == 0 && Desk != null, tag + ": a press went through the window"); }

        await Type(Id + "-over-the-room-of-it");
        Check(Form.Id == Id + "-over-the-room-of-it" && Form.TooLong(RegisterField.Id), $"{tag}: the long id was cut: {Form.Id.Length} letters");
        await Picture(tag + " too long");
        scene.AccountPage.Fields.Edits[0].SelectAll();
        await Type(Id);
        Check(Form.Id == Id && Form.Good(RegisterField.Id) && Login.Id == (phone ? Login.Id : "half"), tag + ": the id is not what was typed");
        await Key(Godot.Key.Enter);
        await Type(Password);
        await Key(Godot.Key.Tab);
        Check(scene.AccountPage.FocusName == nameof(AccountSpot.Again), $"{tag}: Tab goes to {scene.AccountPage.FocusName}");
        await Type("other words");
        Check(!Form.Ready && sent.Count == 0, tag + ": two different passwords can be sent");
        await Key(Godot.Key.Enter);
        Check(sent.Count == 0 && Form.Wrong == RegisterField.Again, tag + ": two different passwords were sent");
        await Picture(tag + " not the same");
        // the wrong text is chosen: the next letters take its place
        await Type(Password);
        Check(Form.Ready && Form.Again == Password, $"{tag}: the second password holds {Form.Again.Length} letters, not {Password.Length}");
        foreach (var e in scene.AccountPage.Fields.Edits.Skip(1)) Check(e.Secret, tag + ": a password can be read");
        await Picture(tag + " filled");
        if (phone) await Eye(tag);
        else await Round(tag);
        await StreamerSwitch(tag);      // the login form forgets its id then, as it always did

        // every answer
        foreach (var (what, given, spot) in new (string, RegisterAnswer, AccountSpot)[]
        {
            ("taken", new(RegisterStatus.Taken), AccountSpot.Id), ("limited", new(RegisterStatus.Limited), AccountSpot.Send), ("closed", new(RegisterStatus.Closed), AccountSpot.Send),
            ("failed", new(RegisterStatus.Failed), AccountSpot.Send), ("not allowed", new(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, 10, 14), AccountSpot.Password),
        })
        {
            int before = sent.Count;
            await Click(BoxOf(AccountSpot.Send));
            Check(sent.Count == before + 1 && sent[^1] == (Id, Password), $"{tag} {what}: sent {sent.Count - before} times");
            Check(Form.Busy, $"{tag} {what}: it does not wait");
            Check(scene.AccountPage.Fields.Edits.All(static e => !e.Editable), $"{tag} {what}: the fields can be written in while it waits");
            if (what == "taken") await Picture(tag + " sending");
            await Click(BoxOf(AccountSpot.Send));
            Check(sent.Count == before + 1, $"{tag} {what}: a second press sends again");
            answer.SetResult(given);
            await Seconds(0.2);
            Check(!Form.Busy && Form.Note.Length > 0, $"{tag} {what}: no word");
            Check(scene.AccountPage.FocusName == spot.ToString(), $"{tag} {what}: the keys are on {scene.AccountPage.FocusName}, not {spot}");
            if (RegisterWindow.IsField(spot) && spot - AccountSpot.Id is var n)
                Check(scene.AccountPage.Fields.Written == n && scene.AccountPage.Fields.Edits[n].GetSelectedText().Length == scene.AccountPage.Fields.Edits[n].Text.Length, $"{tag} {what}: the text of the field is not chosen");
            await Picture(tag + " " + what);
        }
        await BoxOver(tag);
        await StillAtRest(tag);

        // a cancel drops everything
        await Leave(tag, keys: true);
        if (!phone) Check(Login == ("", 3) && LoginKeys == 2, $"{tag}: after Cancel the form holds {Login}, the keys on {LoginKeys}");
        await OpenWindow(tag);
        Check(Form.Password == "" && Form.Again == "" && Form.Note == "", tag + ": a new window knows the old passwords");

        // an answer that comes after a cancel is not heard; then one that is
        await Fill();
        await Click(BoxOf(AccountSpot.Send));
        var late = answer;
        await Leave(tag, keys: false);
        late.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await Seconds(0.2);
        Check(Login.Id != Id, tag + ": an answer after the cancel put the id into the form");
        await OpenWindow(tag);
        await Fill();
        await Click(BoxOf(AccountSpot.Send));
        answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await Seconds(0.3);
        Check(Form.Done, tag + ": it is not done");
        await Picture(tag + " made");
        if (phone) await Click(BoxOf(AccountSpot.Send)); else await Key(Godot.Key.Enter);
        await Seconds(0.3);
        Check(scene.AccountPage == null && Login == (Id, 0), $"{tag}: after OK the form holds {Login}");
        Check(LoginKeys == (phone ? 0 : 2), $"{tag}: after OK the keys are on {LoginKeys}");
        Check(!scene.Controller.Connecting, tag + ": a login began by itself");
        await Picture(tag + " after");

        // on a stream the new id is not shown
        Settings.StreamerMode = true;
        await OpenWindow(tag);
        await Fill();
        Check(scene.AccountPage.Fields.Edits[0].Secret, tag + ": the id can be read on a stream");
        await Click(BoxOf(AccountSpot.Send));
        answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await Seconds(0.3);
        await Click(BoxOf(phone ? AccountSpot.Send : AccountSpot.Cancel));
        await Seconds(0.2);
        Check(scene.AccountPage == null && Login == (Id, 0) && scene.Controller.IdHidden, $"{tag}: on a stream the form holds {Login}, hidden {scene.Controller.IdHidden}");
        Check(LoginKeys == (phone ? 0 : 2), $"{tag}: on a stream the keys are on {LoginKeys} after OK");
        await Picture(tag + " after on a stream");
        Rect2 badge = StreamerModeBadge.Box, under = scene.AccountEntry.Box;
        Check(badge.HasArea() && !badge.Intersects(under) && scene.GetViewportRect().Encloses(badge), $"{tag}: the streamer badge {badge} is not clear of the button {under}");
        scene.DrawingChanged();
        await Seconds(1);
        Check(Login == (Id, 0) && scene.Controller.IdHidden, tag + ": built again the form shows the new id");
        Settings.StreamerMode = false;
        await Frames(3);
        Check(Login.Id == Id && !scene.Controller.IdHidden, tag + ": the id stays hidden after the stream");
        if (phone) { SystemKeyboard.Test(this, 0); SystemKeyboard.Calls.Clear(); }
        sent.Clear();
        looked++;
    }

    async Task Fill()
    {
        string[] texts = { Id, Password, Password };
        for (int i = 0; i < 3; i++)
        {
            if (phone) { if (i == 0) await Click(BoxOf(AccountSpot.Id)); else await Key(Godot.Key.Enter); await Seconds(0.3); }
            else await Click(BoxOf(AccountSpot.Id + i));
            scene.AccountPage.Fields.Edits[i].SelectAll();
            await Type(texts[i]);
        }
        Check(Form.Ready, "the filled window cannot be sent");
    }

    async Task Leave(string tag, bool keys)
    {
        if (phone) await Back(tag); else if (keys) await Key(Godot.Key.Escape); else await Click(BoxOf(AccountSpot.Cancel));
        await Seconds(0.2);
        Check(scene.AccountPage == null, tag + ": the window does not close");
        await Until(() => scene.AccountEntry is { Visible: true }, 2);
    }

    /// <summary>The device's back key puts the keyboard away first.</summary>
    async Task Back(string tag)
    {
        if (Page.Window.Keyboard > 0)
        {
            Check(scene.GoBack(), tag + ": the back key is not taken");
            await Until(() => Page == null || Page.Window.Keyboard == 0, 3);
            Check(Page != null && Page.Window.Keyboard == 0, tag + ": the back key does not put the keyboard away alone");
        }
        if (Page != null) scene.GoBack();
    }

    /// <summary>Tab and the pad go round all parts, a click brings the keys along.</summary>
    async Task Round(string tag)
    {
        var way = new List<string>();
        for (int i = 0; i < 5; i++) { await Key(Godot.Key.Tab); way.Add(scene.AccountPage.FocusName); }
        Check(way.SequenceEqual(new[] { "Send", "Cancel", "Id", "Password", "Again" }), $"{tag}: Tab goes {string.Join(", ", way)}");
        for (int i = 0; i < 3; i++) await Key(Godot.Key.Tab, true);
        Check(scene.AccountPage.FocusName == "Cancel", $"{tag}: Shift and Tab end at {scene.AccountPage.FocusName}");
        await Picture(tag + " ring");
        await Key(Godot.Key.Left);
        Check(scene.AccountPage.FocusName == "Send", tag + ": the arrow does not go to the other button");
        await Key(Godot.Key.Up);
        Check(scene.AccountPage.FocusName == "Again" && Desk.Fields.Written == 2, tag + ": the arrow does not go up to the fields");
        await Click(BoxOf(AccountSpot.Password));
        Check(scene.AccountPage.FocusName == "Password" && Desk.Fields.Written == 1, tag + ": a click does not take the keys");
    }

    async Task Eye(string tag)
    {
        var w = Page.Window;
        Rect2 EyeBox() { var b = w.Page.List.Parts.First(static p => p.Name == "show").Box; return new Rect2(b.X + w.View.X, b.Y + w.View.Y - w.Page.List.Scroll.Offset, b.W, b.H); }
        await Click(BoxOf(AccountSpot.Password));
        await Seconds(0.3);
        await Click(EyeBox());
        Check(w.Shows && Page.Fields.Edits.All(static e => !e.Secret), tag + ": the eye does not show the passwords");
        await Click(EyeBox());
        Check(!w.Shows && Page.Fields.Edits.Skip(1).All(static e => e.Secret), tag + ": the eye does not hide them again");
        await Click(EyeBox());
        Page.Notification((int)NotificationApplicationFocusOut);
        Check(!w.Shows && Page.Fields.Edits.Skip(1).All(static e => e.Secret), tag + ": the passwords can be read behind another app");
    }

    async Task StreamerSwitch(string tag)
    {
        Settings.StreamerMode = true;
        await Frames(3);
        Check(scene.AccountPage.Fields.Edits.All(static e => e.Secret), tag + ": the id can be read when a stream begins");
        if (phone) Check(Page.Window.Page.List.Parts.All(static p => p.Name != "show"), tag + ": an eye that shows nothing");
        Settings.StreamerMode = false;
        await Frames(3);
        Check(!scene.AccountPage.Fields.Edits[0].Secret, tag + ": the id stays hidden");
    }

    /// <summary>A message box over the window, as the question before a password goes out: it has the keys and the mouse.</summary>
    async Task BoxOver(string tag)
    {
        var page = scene.AccountPage;
        MessageBoxLayer.Ensure(scene);
        bool answered = false;
        MessageBoxQueue.ShowWithCallback("one moment", 0, (_, _) => { answered = true; return true; });
        await Seconds(0.8);
        await Picture(tag + " box");
        Check(page.MouseBehaviorRecursive == Control.MouseBehaviorRecursiveEnum.Disabled, tag + ": the window takes the mouse from the box over it");
        await Key(Godot.Key.Enter);
        await Seconds(0.8);
        Check(answered && MessageBoxQueue.Current() == null, tag + ": the box does not take Enter");
        Check(scene.AccountPage == page && !Form.Busy && !scene.Controller.Connecting, tag + ": Enter went on to the window or the form");
        await Frames(3);
        Check(page.MouseBehaviorRecursive == Control.MouseBehaviorRecursiveEnum.Inherited, tag + ": the window takes no mouse after the box");
    }

    /// <summary>With nothing done nothing is drawn: neither the window, nor the button.</summary>
    async Task StillAtRest(string tag)
    {
        int marks = 0;
        IDrawn drawn = phone ? Page.Window : Desk.Window;
        var was = drawn.Changed;
        drawn.Changed = () => { marks++; was?.Invoke(); };
        await Seconds(1);
        drawn.Changed = was;
        Check(marks == 0 && !drawn.Dirty, $"{tag}: at rest the window is drawn {marks} times in a second");
    }

    /// <summary>The button: on the screen, beside the form, no bigger than its button, on a line with those at the left.</summary>
    void Form0(string tag)
    {
        var box = scene.AccountEntry.Box;
        var size = ScreenMode.PixelSize(GetWindow());
        Check(new Rect2(Vector2.Zero, size).Encloses(box), $"{tag}: the button at {box} is outside the screen");
        Rect2 form, login;
        if (scene.PhoneForm is { } p)
        {
            var b = p.Card.Parts.First(static x => x.Name == "log in").Box;
            (form, login) = (new Rect2(p.Card.Box.X, p.Card.Box.Y, p.Card.Box.W, p.Card.Box.H), new Rect2(b.X, b.Y, b.W, b.H));
            Check(box.End.X <= p.M.SafeRight && box.End.Y <= p.M.SafeBottom, $"{tag}: the button at {box} is under the screen's edge");
        }
        else
        {
            var dialog = Of<MovieDialog>("dialog");
            var e = (AsDisplayObject)dialog.Host.Entity;
            var to = GetTree().Root.GetFinalTransform() * dialog.View.GetGlobalTransformWithCanvas();
            Rect2 On(double x, double y, double w, double h) => to * new Rect2((float)(e.x + x * e.scaleX), (float)(e.y + y * e.scaleY), (float)(w * e.scaleX), (float)(h * e.scaleY));
            (form, login) = (On(0, 0, LoginWindow.W, LoginWindow.H), On(LoginWindow.LoginX, LoginWindow.LoginY, LoginWindow.LoginWide, LoginWindow.LoginHigh));
        }
        Check(!box.Intersects(form), $"{tag}: the button at {box} is on the form at {form}");
        Check(box.Size.X <= login.Size.X + 0.5f && box.Size.Y <= login.Size.Y, $"{tag}: the button {box.Size} is bigger than the one to log in {login.Size}");
        if (scene.Title is not { } title) return;
        double left = double.MaxValue, under = 0;
        var onScreen = GetTree().Root.GetFinalTransform() * Of<MovieDialog>("sceneMovie").View.GetGlobalTransformWithCanvas();
        for (int i = 0; i < title.Places.Count; i++)
        {
            var place = title.Places[i];
            var at = onScreen * new Rect2((float)(place.X * title.Scale), (float)(place.Y * title.Scale), (float)(place.Width * title.Scale), (float)(place.Height * title.Scale));
            if (at.Size.X > 0) (left, under) = (Math.Min(left, at.Position.X), Math.Max(under, at.End.Y));
        }
        GD.Print(FormattableString.Invariant($"register window {tag}: the button {box}, {size.X - box.End.X:0.0} from the right as {left:0.0} at the left, ends at {box.End.Y:0.0} as {under:0.0}; {box.Position.X - form.End.X:0} from the form"));
        if (scene.PhoneForm == null) Check(Math.Abs(size.X - box.End.X - left) <= 3 && Math.Abs(box.End.Y - under) <= 3, tag + ": the button is not where the buttons at the left are on their side");
    }

    // ---- how it looks

    async Task Looks(string tag)
    {
        await Seconds(0.4);
        Form0(tag);
        await Picture(tag + " login");
        if (phone && scene.AccountEntry.Phone is { } button) await Measure(tag + " button", button, scene.AccountPage as RegisterPhonePage);
        await OpenWindow(tag);
        if (Form == null) return;
        foreach (string state in new[] { "empty", "wrong", "sending", "made" })
        {
            if (state == "wrong")
            {
                foreach (var (n, text) in new[] { (0, Id), (1, Password), (2, Password) }) { Form.Type(RegisterField.Id + n, text); }
                scene.AccountPage.Fields.Follow();
                Form.Submit();
                answer.SetResult(new RegisterAnswer(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, 8, 16));
            }
            else if (state == "sending") Form.Submit();
            else if (state == "made") answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
            await Seconds(0.3);
            // a caret blinks, and the chosen text has a ground
            GetViewport().GuiReleaseFocus();
            await Frames(6);
            var picture = await Picture($"{tag} {state}");
            if (Page != null) await Measure($"{tag} {state}", Page.Window, Page);
            else Measure($"{tag} {state}", picture);
        }
        if (Page is { } page)
        {
            scene.GoBack();
            await Seconds(0.3);
            await OpenWindow(tag);
            SystemKeyboard.Test(this, ScreenMode.PixelSize(GetWindow()).Y * 0.55f);
            for (int i = 0; i < 3; i++)
            {
                // with large words on a small screen the next field is out of sight: the keyboard's own key leads there
                if (BoxOf(AccountSpot.Id + i).Size.Y > 8) await Click(BoxOf(AccountSpot.Id + i));
                else await Key(Godot.Key.Enter);
                Check(Page.Fields.Written == i, $"{tag}: the keys are not in the field {i}");
                await Seconds(0.4);
                await Picture($"{tag} keyboard {i}");
                await Measure($"{tag} keyboard {i}", Page.Window, Page);
                var b = BoxOf(AccountSpot.Id + i);
                var view = Page.Window.View;
                Check(b.Size.Y >= Page.Window.High - 1 && b.Position.Y >= view.Y - 1 && b.End.Y <= view.Bottom + 1 && view.Bottom < ScreenMode.PixelSize(GetWindow()).Y - Page.Window.Keyboard, $"{tag}: the field {i} at {b} is not in the view {view} above the keyboard");
            }
            await Back(tag);
            SystemKeyboard.Test(this, 0);
            SystemKeyboard.Calls.Clear();
        }
        else await Key(Godot.Key.Escape);
        await Seconds(0.3);
        Check(scene.AccountPage == null, tag + ": the window stays open");
        await Questions(tag);
        looked++;
    }

    /// <summary>The two questions before a password goes out another way than before, the second with the longest host: Escape is the first button.</summary>
    async Task Questions(string tag)
    {
        MessageBoxLayer.Ensure(scene);
        foreach (var (name, host) in new[] { ("plain", null), ("moved", new string('w', 60) + ".example.test") })
        {
            bool? answered = null;
            LiveSession.ShowPasswordQuestion(host, yes => answered = yes);
            var words = Of<UiAssets>("assets");
            var box = MessageBoxQueue.Current();
            string text = words.Str(host == null ? RegisterText.PlainAsk : RegisterText.MovedAsk).Split('{')[0];
            Check(box.Msg.StartsWith(text, StringComparison.Ordinal) && (box.Btn0, box.Btn1) == (words.Str(RegisterText.PlainNo), words.Str(RegisterText.PlainYes)), $"{tag}: the question {name} is in another language: {box.Msg}");
            await Seconds(0.8);
            await Picture($"{tag} question {name}");
            await Key(Godot.Key.Escape);
            await Seconds(0.5);
            Check(answered == false && MessageBoxQueue.Current() == null, $"{tag}: Escape answers the question {name} with {answered}");
        }
    }

    async Task Measure(string name, PhoneWindow window, RegisterPhonePage page)
    {
        var picture = await Picture(null);
        var set = page?.Look ?? PhoneUi.For(Of<UiAssets>("assets"), GetWindow(), RegisterPhoneWindow.LayoutWidth);
        var c = PhoneMeasure.Of(window, set.Ink, set.Art, picture);
        GD.Print($"   register window {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        // the login screen's button is no page that fills the screen
        foreach (var f in c.Faults.Where(static f => !f.StartsWith("button / area: ", StringComparison.Ordinal))) Check(false, $"{name}: {f}");
        if (page != null) FieldLines(name, picture, page.Fields, i => PhoneBox(page, i));
    }

    static Rect2 PhoneBox(RegisterPhonePage page, int i)
    {
        var (t, v) = (page.Window.TextOf(i), page.Window.View);
        var b = new Rect2(t.X + v.X, t.Y + v.Y, t.W, t.H);
        return b.Position.Y < v.Y || b.End.Y > v.Bottom ? default : b;
    }

    /// <summary>What is written in a field stands in its middle: the capitals of the font, so the check measures the caret-free line of the
    /// edit and not a password's marks.</summary>
    void FieldLines(string name, Image picture, RegisterFields fields, Func<int, Rect2> boxOf)
    {
        var e = fields.Edits[0];
        if (e.Text.Length == 0 || boxOf(0) is not { Size.X: > 0 } box) return;
        // small letters without a stem below: the line's middle is a little under theirs
        var ink = ServerListCheck.Seen(picture, box, 2, 60);
        if (ink == null) { Check(false, name + ": the id is not seen"); return; }
        double dy = (ink.Top + ink.Bottom) / 2 - box.GetCenter().Y;
        GD.Print($"   register window {name}: the id's letters {dy:+0.0;-0.0;0.0} from the middle, {ink.Left - box.Position.X:0.0} from the left");
        Check(Math.Abs(dy) <= Math.Max(3, box.Size.Y * 0.1), $"{name}: the id is {dy:0.0} px off the middle of its field");
    }

    /// <summary>The desktop's window by what is seen of it: every text whole in its box and in the middle of it, the edges shared.</summary>
    void Measure(string tag, Image picture)
    {
        var w = Desk.Window;
        double unit = Math.Max(1, Desk.Unit);
        Check(new Rect2(Vector2.Zero, picture.GetSize()).Encloses(OnScreen(new ServerBox(0, 0, RegisterWindow.Width, RegisterWindow.Height))), tag + ": the window does not fit the screen");
        void Middle(string name, Rect2 box, double rim, bool across, float far, double off = 1.5)
        {
            var ink = ServerListCheck.Seen(picture, box, (int)Math.Ceiling(rim * Desk.Unit), far);
            if (ink == null) { Check(false, $"{tag} {name}: nothing seen"); return; }
            double dx = (ink.Left + ink.Right) / 2 - box.GetCenter().X, dy = (ink.Top + ink.Bottom) / 2 - box.GetCenter().Y;
            GD.Print($"   register window {tag} {name}: {(across ? $"{dx:+0.0;-0.0;0.0} across, " : $"from {ink.Left - box.Position.X:0.0} to {box.End.X - ink.Right:0.0}, ")}{dy:+0.0;-0.0;0.0} down, {ink.Bottom - ink.Top} high");
            if (across) Check(Math.Abs(dx) <= off * unit, $"{tag}: {name} is {dx:0.0} px off the middle across");
            Check(Math.Abs(dy) <= off * unit, $"{tag}: {name} is {dy:0.0} px off the middle down");
            Check(ink.Left > box.Position.X && ink.Right < box.End.X, $"{tag}: {name} fills its room from edge to edge");
        }
        Middle("title", OnScreen(new ServerBox(RegisterWindow.Side, RegisterWindow.TitleY, RegisterWindow.Width - 2 * RegisterWindow.Side, RegisterWindow.TitleHeight)), 1, true, 90, 2.5);
        foreach (var spot in new[] { AccountSpot.Send, AccountSpot.Cancel }) if (w.BoxOf(spot).W > 0) Middle(spot.ToString(), OnScreen(w.BoxOf(spot)), 8, true, 40, 2.5);
        for (int i = 0; i < 3; i++)
        {
            var b = w.BoxOf(AccountSpot.Id + i);
            Middle("label " + i, OnScreen(b with { X = RegisterWindow.Side - 2, W = b.X - RegisterWindow.Side - 6 }), 0, false, 90, 3);
            if (i < 2) Middle("rule " + i, OnScreen(new ServerBox(b.X, b.Bottom + RegisterWindow.RuleGap, RegisterWindow.Width - RegisterWindow.Side - b.X + 2, RegisterWindow.RuleHeight)), 0, false, 70, 3);
        }
        FieldLines(tag, picture, Desk.Fields, i => OnScreen(w.BoxOf(AccountSpot.Id + i)));
        // the edges: as much room at the left as at the right, the row of buttons in the middle
        var (send, cancel) = (w.BoxOf(AccountSpot.Send), w.BoxOf(AccountSpot.Cancel));
        double from = send.W > 0 ? send.X : cancel.X, to = RegisterWindow.Width - cancel.Right;
        Check(Math.Abs(from - to) < 0.01, $"{tag}: the buttons stand {from:0.0} from the left and {to:0.0} from the right");
    }

    async Task<Image> Picture(string name)
    {
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shots != null && name != null) image.SavePng($"{shots}/{(classic ? "movies-" : phone ? "phone-" : "")}{name.Replace(' ', '-')}.png");
        return image;
    }
}
