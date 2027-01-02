using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net;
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
/// Display check (res://tests/server_data_window.tscn; args after `--`: --sizes WxH,WxH, --langs NAME,NAME, --scales N,N, --shot-dir DIR,
/// --phone): the question about a server's own data over the login screen, with the mouse, the keys and the fingers through the engine's
/// input. No game server is asked: the offer is the check's, and its files are at a listener of its own that takes the call and says nothing.
/// With --looks only the pictures of each step in each language, size and scale are made and measured. With --restart it is the wait for a
/// server that restarts (<see cref="RestartWait"/>), which the same window shows.
/// </summary>
public partial class ServerDataWindowCheck : Node
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        if (!packs.Exists("Xml", "table/loginbgbgm.xml")) Flow.GameFlow.SelectLoginBackdrop(packs, null, _ => 0);
        LiveSession.UseServer(RegisterWindowCheck.Host, RegisterWindowCheck.Port);
        RegisterOffers.Learn(RegisterWindowCheck.Host, RegisterWindowCheck.Port, ExtensionSet.Empty);       // known, so that nobody is asked
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ServerDataWindowDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/login.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class ServerDataWindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const long Size = 734L << 20;
    static readonly string List = new('a', 64);

    readonly List<string> fails = new(), ends = new();
    string shots, store;
    int looked;
    bool phone;
    LoginScene scene;
    ServerDataForm form;
    /// <summary>What the window shows: the form, or the wait for a restart.</summary>
    IAskForm shown;
    bool restarts;
    TcpListener silent;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("server data window FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (done()) return true; await Frames(1); }
        return done();
    }

    ServerDataDesktopPage Desk => ServerDataLayer.Page as ServerDataDesktopPage;
    ServerDataPhonePage Page => ServerDataLayer.Page as ServerDataPhonePage;
    ServerDataStep Step => form.Step;

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        silent?.Stop();
        if (store != null && Directory.Exists(store)) Directory.Delete(store, true);
        Check(looked > 0, "nothing was looked at");
        GD.Print(fails.Count == 0 ? $"server data window: ok, {looked} looked at" : $"server data window: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var args = OS.GetCmdlineUserArgs();
        shots = MailWindowCheck.Arg("--shot-dir");
        phone = args.Contains("--phone");
        restarts = args.Contains("--restart");
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        store = ProjectSettings.GlobalizePath("user://server-data-check");
        (silent = new TcpListener(IPAddress.Loopback, 0)).Start();
        TouchDisplay.TestDevice = phone;
        if (phone && !OS.HasEnvironment("MS2_TOUCH_DPI")) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", "400");
        var sizes = (MailWindowCheck.Arg("--sizes") ?? "1280x720").Split(',').Select(static s => s.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : default).ToArray();
        ScreenMode.ApplyRequest(new WindowRequest(false, false, sizes[0].X, sizes[0].Y));
        if (!await Open("")) return;
        Check(ServerDataLayer.Page == null, "a server without data has the question");
        if (!args.Contains("--looks"))
        {
            foreach (var size in sizes) { await Resize(size); if (restarts) await RestartWorks($"{size.X}x{size.Y}"); else await Works($"{size.X}x{size.Y}"); }
            return;
        }
        GameOptions.CanSwitchLanguage(0);      // reads the player's file first
        foreach (var (name, value) in new (string, object)[] { ("offered", Enumerable.Range(0, 8).ToArray()), ("askLanguage", false) })
            typeof(GameOptions).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        foreach (string lang in MailWindowCheck.Arg("--langs")?.Split(',') ?? new[] { "" })
        {
            if (lang.Length > 0)
            {
                int i = Enumerable.Range(0, 8).First(n => GameOptionLocale.StringDirectory(n).Equals(lang, StringComparison.OrdinalIgnoreCase));
                if (!GameOptions.CanSwitchLanguage(i)) { Check(false, "no texts in " + lang); continue; }
                GameOptions.SwitchLanguageNow(i);
                GetTree().ReloadCurrentScene();
                if (!await Open(lang + " ")) continue;
            }
            foreach (int text in (MailWindowCheck.Arg("--scales") ?? "100").Split(',').Select(int.Parse))
            {
                Settings.TextSize = text;       // 150 at most
                UiScale.SetExtraScale(text);
                foreach (var size in sizes) { await Resize(size); string tag = $"{lang} {text} {size.X}x{size.Y}".Trim(); if (restarts) await RestartLooks(tag); else await Looks(tag); }
            }
        }
    }

    async Task<bool> Open(string language)
    {
        var before = scene;
        if (!await Until(() => GetTree().CurrentScene is LoginScene s && s != before, 60)) { Check(false, language + "no login screen"); return false; }
        scene = (LoginScene)GetTree().CurrentScene;
        if (phone && scene.PhoneForm == null) scene.DrawingChanged();
        if (await Until(() => scene.DialogOpen && typeof(LoginScene).GetField("background", Private)!.GetValue(scene) != null, 40)) { await Seconds(1); return true; }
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

    /// <summary>The words as the game gives them to the window: in its own language.</summary>
    static string Say(string key) => LaunchText.Of(key, UiAssets.OwnText);

    // ---- the question

    void Make(bool needed, bool metered = false, string name = "Garden of the four winds", string server = "Our small server")
    {
        string at = $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/pack";
        form = new ServerDataForm(new ServerDataOffer(List, needed, Size, name, at), null, new ServerDataRule())
        {
            Text = Say, Server = server, Metered = () => metered, Keep = _ => true, Restart = _ => RestartAnswer.Cannot, EndFor = _ => { ends.Add("kept"); return true; },
            Download = o => new PackDownload(new ServerPackStore(store), o, ServerDataPlace.Of(o.Address, "127.0.0.1", IPAddress.Loopback)),
        };
        ends.Clear();
        shown = form;
        form.Ended = (how, _) => ends.Add(how.ToString());
        ServerDataLayer.Show(this, form);
        form.Start();
    }

    async Task Ask(string tag, bool needed, bool metered = false)
    {
        Make(needed, metered);
        Check(await Until(() => ServerDataLayer.Page != null, 20), tag + ": the question has no window");
        Check(phone ? Page != null : Desk != null, tag + ": the window has another look");
        await Seconds(0.45);
        Check(Step == ServerDataStep.Ask, tag + ": it is at " + Step);
    }

    void Force(ServerDataStep step, double part = 0, string problem = "")
    {
        void Set(string field, object value) => typeof(ServerDataForm).GetField(field, Private)!.SetValue(form, value);
        Set("of", Size);
        Set("size", Size);
        Set("got", (long)(Size * part));
        Set("tested", part);
        Set("problem", problem);
        Set("again", true);
        typeof(ServerDataForm).GetProperty(nameof(ServerDataForm.Step))!.SetValue(form, step);
        form.Changed();
    }

    static void Press(Vector2 at, bool down, bool finger)
    {
        if (finger) { Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down }); return; }
        if (down) Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down, Position = at, GlobalPosition = at });
    }

    async Task Click(Rect2 box, int times = 1)
    {
        Check(new Rect2(Vector2.Zero, ScreenMode.PixelSize(GetWindow())).Encloses(box), $"a press at {box} would be outside the screen");
        for (int i = 0; i < times; i++) foreach (bool down in new[] { true, false }) { Press(box.GetCenter(), down, phone); await Frames(2); }
        await Seconds(0.45);      // a press this soon belongs to the one before
    }

    async Task Key(Key key)
    {
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
        await Frames(4);
    }

    Rect2 BoxOf(ServerDataSpot spot)
    {
        if (Desk is { } d) return d.Window.PlaceOf(new PlaceHit((int)spot)) is { } p ? OnScreen(p.X, p.Y, p.Width, p.Height) : default;
        if (Page is not { } page) return default;
        page.Window.Settle();
        var b = page.Window.Areas.Select(a => a.Find(spot == ServerDataSpot.Yes ? "yes" : spot == ServerDataSpot.No ? "no" : "back")).FirstOrDefault(static x => x != null)?.Box ?? default;
        return new Rect2(b.X, b.Y, b.W, b.H);
    }

    Rect2 OnScreen(double x, double y, double w, double h) => new(Desk.Corner + new Vector2((float)x, (float)y) * Desk.Unit, new Vector2((float)w, (float)h) * Desk.Unit);

    void Ended(string tag, params string[] with)
    {
        Check(ends.SequenceEqual(with), $"{tag}: it ended with [{string.Join(' ', ends)}], not [{string.Join(' ', with)}]");
        Check(!ServerDataLayer.IsOpen && ServerDataLayer.Page == null, tag + ": the question is still there");
    }

    // ---- what it does

    async Task Works(string tag)
    {
        var controller = scene.Controller;
        // no to one that is needed, once, however often it is pressed
        await Ask(tag, needed: true);
        await Picture(tag + " ask");
        await Click(BoxOf(ServerDataSpot.No), 2);
        Ended(tag + " no", "Back");
        // no to one that need not be
        await Ask(tag, needed: false);
        await Click(BoxOf(ServerDataSpot.No));
        Ended(tag + " without", "Without");
        // a second press as the question comes, and the two questions of a line that is paid by the byte
        await Ask(tag, needed: true, metered: true);
        await Click(BoxOf(ServerDataSpot.Yes), 2);
        Check(Step == ServerDataStep.Mobile, tag + ": a double press answers both questions: " + Step);
        await Click(BoxOf(ServerDataSpot.No));
        Check(Step == ServerDataStep.Ask && ends.Count == 0, tag + ": Cancel leads to " + Step);
        // the load waits for a server that says nothing; Cancel and the back key are the way back to the question
        await Click(BoxOf(ServerDataSpot.Yes));
        await Click(BoxOf(ServerDataSpot.Yes));
        Check(Step == ServerDataStep.Looking && BoxOf(ServerDataSpot.Yes).Size.X == 0, tag + ": the load is at " + Step);
        await Click(BoxOf(ServerDataSpot.No));
        Check(await Until(() => Step == ServerDataStep.Ask, 5), tag + ": a stopped load is at " + Step);
        await Seconds(0.45);
        if (phone)
        {
            await Click(BoxOf(ServerDataSpot.Close));
            Ended(tag + " title", "Back");
            await Ask(tag, needed: false);
            Check(scene.GoBack() || ServerDataLayer.GoBack(), tag + ": the back key is not taken");
            await Seconds(0.2);
            Ended(tag + " back", "Back");
        }
        else
        {
            await Key(Godot.Key.Escape);
            Ended(tag + " Escape", "Back");
            await Keys(tag);
        }
        // a message box goes before it
        await Ask(tag, needed: true);
        MessageBoxLayer.Ensure(scene);
        bool? answered = null;
        LiveSession.ShowPasswordQuestion(null, yes => answered = yes);
        await Seconds(0.8);
        await Key(Godot.Key.Escape);
        await Seconds(0.5);
        Check(answered == false && ends.Count == 0 && ServerDataLayer.IsOpen, tag + ": Escape in a message box goes to the question under it too");
        // the login screen is made anew under it, and the next question takes the place of this one within a frame
        var before = scene;
        var first = form;
        GetTree().ReloadCurrentScene();
        if (!await Open(tag + " ")) return;
        Check(scene != before && ServerDataLayer.IsOpen && form == first && ends.Count == 0, tag + ": the question does not stay over a new login screen: " + string.Join(' ', ends));
        var ended = 0;
        first.Ended = (_, _) => ended++;
        first.Ended += (_, _) => { };
        Make(needed: false);
        Check(ended == 1, $"{tag}: the question before ended {ended} times");
        Check(await Until(() => ServerDataLayer.Page?.Form == form, 5), tag + ": the next question has no window");
        await Seconds(0.45);
        Check(GetTree().Root.GetChildren().OfType<ServerDataLayer>().Count() == 1, tag + ": two questions");
        await Click(BoxOf(ServerDataSpot.No));
        Ended(tag + " next", "Without");
        // closed and opened again within one frame
        await Ask(tag, needed: true);
        form.Drop();
        Make(needed: false);
        Check(await Until(() => ServerDataLayer.Page?.Form == form, 5), tag + ": opened again within a frame it has no window");
        await Seconds(0.45);
        Check(GetTree().Root.GetChildren().OfType<ServerDataLayer>().Count(static l => !l.IsQueuedForDeletion()) == 1, tag + ": two questions after one frame");
        await Click(BoxOf(ServerDataSpot.No));
        Ended(tag + " again", "Without");
        Check(!scene.Controller.Connecting, tag + ": a press went through to the login");
        looked++;
    }

    async Task Keys(string tag)
    {
        await Ask(tag, needed: true, metered: true);
        await Key(Godot.Key.Enter);
        Check(Step == ServerDataStep.Mobile, tag + ": Enter leads to " + Step);
        await Key(Godot.Key.Enter);
        Check(Step == ServerDataStep.Mobile, tag + ": a second Enter at once leads to " + Step);
        await Seconds(0.45);
        await Key(Godot.Key.Enter);
        await Seconds(0.45);
        await Key(Godot.Key.Enter);
        Check(Step == ServerDataStep.Looking, tag + ": Enter while it loads leads to " + Step);
        await Key(Godot.Key.Escape);
        Check(await Until(() => Step == ServerDataStep.Ask, 5), tag + ": Escape in the load leads to " + Step);
        await Seconds(0.45);
        await Key(Godot.Key.Right);
        await Picture(tag + " keys");
        await Key(Godot.Key.Enter);
        Ended(tag + " keys", "Back");
        await Ask(tag, needed: true);
        await Click(new Rect2(OnScreen(ServerDataWindow.Wide / 2, 4, 1, 1).Position, Vector2.One));
        await Click(new Rect2(4, 4, 1, 1));
        Check(Step == ServerDataStep.Ask && ServerDataLayer.IsOpen, tag + ": a press beside the buttons does something");
        Force(ServerDataStep.Close);
        await Seconds(0.45);
        await Key(Godot.Key.Enter);
        Ended(tag + " close", "kept", "Restart");
    }

    // ---- how it looks

    async Task Looks(string tag)
    {
        await Ask(tag, needed: true);
        // the Korean folder of a translated data set is in English, and our texts follow it
        bool english = GameOptions.StringLanguage is "en" || GameOptions.StringLanguage is "kr" && !GameStrings.IsKorean(UiAssets.OwnText("$s_login_msg_id") ?? "");
        Check(english == (form.What == LaunchText.Of(LaunchText.PackWhat)), $"{tag}: the texts are in another language than {GameOptions.StringLanguage}: {form.What}");
        await Look(tag + " ask");
        form.Drop();
        await Frames(2);
        Make(false, false, new string('W', 100), new string('M', 60));
        await Until(() => ServerDataLayer.Page != null, 20);
        await Look(tag + " long");
        form.Drop();
        await Frames(2);
        await Ask(tag, needed: false);
        await Look(tag + " optional");
        foreach (var (name, step, part) in new[] { ("mobile", ServerDataStep.Mobile, 0.0), ("looking", ServerDataStep.Looking, 0), ("loading", ServerDataStep.Loading, 0.37), ("testing", ServerDataStep.Testing, 0.62), ("restart", ServerDataStep.Restarting, 1), ("close", ServerDataStep.Close, 1) })
        {
            Force(step, part);
            await Look($"{tag} {name}");
        }
        foreach (string key in new[] { LaunchText.PackBadAddress, LaunchText.PackUnreachable, LaunchText.PackMoved, LaunchText.PackBroken, LaunchText.PackNewer, LaunchText.PackLarger, LaunchText.PackNoSpace, LaunchText.PackDisk, LaunchText.NotStarted })
        {
            Force(ServerDataStep.Failed, 0.5, string.Format(Say(key), ByteText.Of(Size)));
            await Look($"{tag} {key.Split('_')[^1]}");
        }
        form.Drop();
        await Frames(2);
        looked++;
    }

    // ---- the wait for a restart

    /// <summary>A reason as long as the server takes one.</summary>
    static readonly string LongReason = string.Concat(Enumerable.Repeat("New maps and a new boss tonight. ", 7))[..200];

    sealed class Wait
    {
        public long Now = 1_000_000;
        public RestartWait Form;
        public TaskCompletionSource<RestartLook> Look = new();
        public bool Asked;
        public TaskCompletionSource<RestartTry> Enter = new();
    }

    /// <summary>A note as the server gives one, with no signature: nothing here checks it.</summary>
    static ReturnNote TakenNote()
    {
        var made = new ReturnNote(new byte[ReturnNote.PlanSize]);
        byte[] note = [1, .. made.PlanId, .. new byte[sizeof(long)], .. made.ClientKey, .. new byte[ReturnNote.SignatureSize]];
        if (!made.Take(new RestartNote(made.PlanId, new byte[ReturnNote.KeySize], note))) throw new InvalidOperationException("the note is not taken");
        return made;
    }

    async Task<Wait> StartWait(string tag, string reason, bool note = true, string server = "Our small server")
    {
        var w = new Wait();
        w.Form = new RestartWait(note ? TakenNote() : null, w.Now + 9 * 60_000 + 58_000, 60)
        {
            Text = Say, Server = server, Reason = reason, Now = () => w.Now, Chance = () => 0.5, LookAt = (_, _) => { w.Asked = true; return w.Look.Task; }, Enter = (_, _) => w.Enter.Task,
        };
        ends.Clear();
        shown = w.Form;
        w.Form.Ended += how => ends.Add(how.ToString());
        ServerDataLayer.Show(this, w.Form);
        w.Form.Start();
        Check(await Until(() => ServerDataLayer.Page != null, 20), tag + ": the wait has no window");
        Check(phone ? Page != null : Desk != null, tag + ": the window has another look");
        await Seconds(0.45);
        return w;
    }

    /// <summary>The next look at the server is due, and this is what it finds.</summary>
    async Task Found(Wait w, RestartLook what, RestartStep then, string tag)
    {
        w.Now += RestartWait.LongestPauseMs * 2;
        Check(await Until(() => w.Asked, 5), tag + ": it does not look for the server");
        var asked = w.Look;
        (w.Look, w.Asked) = (new(), false);
        asked.SetResult(what);
        Check(await Until(() => w.Form.Step == then, 5), $"{tag}: after {what} the wait is at {w.Form.Step}, not {then}");
        await Seconds(0.45);
    }

    async Task RestartWorks(string tag)
    {
        // it can be left at each step, however often the button is pressed
        var w = await StartWait(tag, "New maps");
        await Picture(tag + " wait");
        await Click(BoxOf(ServerDataSpot.No), 2);
        Ended(tag + " leave", "Login");
        w = await StartWait(tag, "");
        if (phone) Check(scene.GoBack() || ServerDataLayer.GoBack(), tag + ": the back key is not taken"); else await Key(Godot.Key.Escape);
        await Seconds(0.2);
        Ended(tag + " back", "Login");
        w = await StartWait(tag, "");
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        await Click(BoxOf(ServerDataSpot.No));
        Ended(tag + " turn", "Login");
        // back, its turn, and in
        w = await StartWait(tag, "");
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        w.Now += 60_000;
        Check(await Until(() => w.Form.Step == RestartStep.Entering, 5), tag + ": its turn came, and it is at " + w.Form.Step);
        w.Enter.SetResult(RestartTry.In);
        await Seconds(0.45);
        Ended(tag + " in", "In");
        // another server answers there: said, and read before the login screen comes
        w = await StartWait(tag, "");
        await Found(w, RestartLook.OtherServer, RestartStep.Stopped, tag);
        Check(ends.Count == 0, tag + ": it ends before the player read why");
        await Click(BoxOf(ServerDataSpot.Yes));
        Ended(tag + " other", "Login");
        // the login screen made anew under it
        w = await StartWait(tag, "");
        var before = scene;
        GetTree().ReloadCurrentScene();
        if (!await Open(tag + " ")) return;
        Check(scene != before && ServerDataLayer.IsOpen && ends.Count == 0, tag + ": the wait does not stay over a new login screen: " + string.Join(' ', ends));
        await Click(BoxOf(ServerDataSpot.No));
        Ended(tag + " anew", "Login");
        Check(!scene.Controller.Connecting, tag + ": a press went through to the login");
        looked++;
    }

    async Task RestartLooks(string tag)
    {
        async Task<Wait> One(string name, string reason, bool note = true, string server = "Our small server")
        {
            (shown as RestartWait)?.Drop();
            await Frames(2);
            var w = await StartWait(tag, reason, note, server);
            await Look($"{tag} {name}");
            return w;
        }
        await One("wait", "New maps and a new boss");
        await One("no reason", "");
        await One("no note", "New maps and a new boss", note: false);
        await One("long", LongReason, server: new string('W', 60));
        var w = await One("korean", "\uC0C8 \uC9C0\uC5ED\uACFC \uC0C8 \uBCF4\uC2A4");
        w.Now += 10 * 60_000;       // it should be back by now
        await Found(w, RestartLook.NotYet, RestartStep.Waiting, tag);
        await Look(tag + " late");
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        await Look(tag + " turn");
        w.Now += 60_000;
        Check(await Until(() => w.Form.Step == RestartStep.Entering, 5), tag + ": its turn came, and it is at " + w.Form.Step);
        await Look(tag + " enter");
        foreach (var what in new[] { RestartLook.Unknown, RestartLook.OtherServer })
        {
            w = await StartWait(tag, "");
            await Found(w, what, RestartStep.Stopped, tag);
            await Look($"{tag} {what}");
            w.Form.Yes();
            await Frames(2);
        }
        w = await StartWait(tag, "", note: false);
        await Found(w, RestartLook.Ready, RestartStep.Stopped, tag);
        await Look(tag + " is back");
        w.Form.Yes();
        await Frames(2);
        w = await StartWait(tag, "");
        w.Now += RestartWait.GiveUpMs + 10 * 60_000;
        await Found(w, RestartLook.NotYet, RestartStep.Stopped, tag);
        await Look(tag + " gone");
        w.Form.Yes();
        await Frames(2);
        looked++;
    }

    async Task Look(string name)
    {
        await Seconds(0.15);
        var picture = await Picture(name);
        if (Page is { } page)
        {
            var set = PhoneUi.For(UiAssets.Shared(PackSet.Shared(Settings.DataDir)), GetWindow(), ServerDataPhoneWindow.LayoutWidth);
            var c = PhoneMeasure.Of(page.Window, set.Ink, set.Art, picture);
            GD.Print($"   server data window {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
            foreach (var f in c.Faults) if (shown.YesText.Length + shown.NoText.Length > 0 || f != "window: nothing to measure") Check(false, $"{name}: {f}");     // no buttons while it starts again
            return;
        }
        if (Desk is not { } desk) { Check(false, name + ": no window"); return; }
        double unit = Math.Max(1, desk.Unit);
        const double x = ServerDataWindow.Side, w = ServerDataWindow.Wide - 2 * ServerDataWindow.Side;
        Check(new Rect2(Vector2.Zero, picture.GetSize()).Encloses(OnScreen(0, 0, ServerDataWindow.Wide, ServerDataWindow.High)), name + ": the window does not fit the screen");
        void Middle(string what, Rect2 box, double rim, float far, double down, string text = "")
        {
            var ink = ServerListCheck.Seen(picture, box, (int)Math.Ceiling(rim * desk.Unit), far);
            if (ink == null) { Check(false, $"{name} {what}: nothing seen"); return; }
            double dx = (ink.Left + ink.Right) / 2 - box.GetCenter().X, dy = (ink.Top + ink.Bottom) / 2 - box.GetCenter().Y;
            GD.Print($"   server data window {name} {what}: {dx:+0.0;-0.0;0.0} across, {dy:+0.0;-0.0;0.0} down, {ink.Right - ink.Left:0} of {box.Size.X:0} wide, {ink.Bottom - ink.Top:0} of {box.Size.Y:0} high");
            // a line that ends in a stop or comma of a whole letter's width stands up to a quarter of a letter further left than its ink says
            if (text.AsSpan().IndexOfAny('\u3001', '\u3002', '\uff0c') >= 0) dx += Math.Clamp(-dx, 0, 14 * desk.Unit / 4);
            Check(Math.Abs(dx) <= 2.5 * unit, $"{name}: {what} is {dx:0.0} px off the middle across");
            Check(Math.Abs(dy) <= down * unit, $"{name}: {what} is {dy:0.0} px off the middle down");
            Check(ink.Left > box.Position.X && ink.Right < box.End.X && ink.Top >= box.Position.Y && ink.Bottom <= box.End.Y, $"{name}: {what} fills its room from edge to edge");
        }
        // the rooms are a little wider than the texts may be
        Middle("title", OnScreen(x - 4, ServerDataWindow.TitleY, w + 8, ServerDataWindow.TitleHeight), 0, 90, 3);
        Middle("pack", OnScreen(x - 4, ServerDataWindow.NameY, w + 8, ServerDataWindow.NameHeight), 0, 90, 3.5);
        var (y, high) = desk.Window.LineRoom;
        Middle("line", OnScreen(x - 4, y, w + 8, high), 0, 90, 5, shown.Line);
        Check(shown.SizeText.Length == 0 || y + high <= ServerDataWindow.SizeY, name + ": the line's room reaches over the line under it");
        if (shown.SizeText.Length > 0) Middle("size", OnScreen(x - 4, ServerDataWindow.SizeY, w + 8, ServerDataWindow.SizeHeight), 0, 90, 3.5);
        if (shown.What.Length > 0) Middle("what", OnScreen(x - 4, ServerDataWindow.WhatY, w + 8, ServerDataWindow.WhatHeight), 0, 70, 5, shown.What);
        if (shown.Note.Length > 0) Middle("note", OnScreen(x - 4, ServerDataWindow.NoteY, w + 8, ServerDataWindow.NoteHeight), 0, 70, 5, shown.Note);
        if (shown.Progress.Length > 0) Middle("count", OnScreen(x - 4, ServerDataWindow.CountY, w + 8, ServerDataWindow.CountHeight), 0, 90, 3.5);
        foreach (var spot in new[] { ServerDataSpot.Yes, ServerDataSpot.No }) if (BoxOf(spot) is { Size.X: > 0 } b) Middle(spot.ToString(), b, 8, 40, 2.5);
    }

    async Task<Image> Picture(string name)
    {
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shots != null) image.SavePng($"{shots}/{(phone ? "phone-" : "")}{name.Replace(' ', '-')}.png");
        return image;
    }
}
