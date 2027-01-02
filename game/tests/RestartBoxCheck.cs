using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/restart_box.tscn; args after `--`: --sizes WxH,WxH, --langs NAME,NAME, --scales N,N, --shot-dir DIR, --phone):
/// the message box of the wait for a server that starts again (<see cref="RestartWait"/>) over the login screen, with the mouse, the keys
/// and the fingers through the engine's input. No server is asked: what it answers is the check's. With --looks only the pictures of each
/// state in each language, size and scale are made and measured.
/// </summary>
public partial class RestartBoxCheck : Node
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        if (!packs.Exists("Xml", "table/loginbgbgm.xml")) Flow.GameFlow.SelectLoginBackdrop(packs, null, _ => 0);
        LiveSession.UseServer(RegisterWindowCheck.Host, RegisterWindowCheck.Port);
        RegisterOffers.Learn(RegisterWindowCheck.Host, RegisterWindowCheck.Port, ExtensionSet.Empty);       // known, so that nobody is asked
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new RestartBoxDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/login.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class RestartBoxDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Dpi = 400;

    readonly List<string> fails = new(), ends = new();
    string shots;
    int looked;
    bool phone;
    LoginScene scene;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("restart box FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (done()) return true; await Frames(1); }
        return done();
    }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        Check(looked > 0, "nothing was looked at");
        GD.Print(fails.Count == 0 ? $"restart box: ok, {looked} looked at" : $"restart box: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var args = OS.GetCmdlineUserArgs();
        shots = MailWindowCheck.Arg("--shot-dir");
        phone = args.Contains("--phone");
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        TouchDisplay.TestDevice = phone;
        if (phone) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", Dpi.ToString());
        var sizes = (MailWindowCheck.Arg("--sizes") ?? "1280x720").Split(',').Select(static s => s.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : default).ToArray();
        ScreenMode.ApplyRequest(new WindowRequest(false, false, sizes[0].X, sizes[0].Y));
        if (!await Open("")) return;
        Check(!RestartBoxLayer.IsOpen && MessageBoxQueue.Current() == null, "a login screen like any other has a box");
        if (!args.Contains("--looks"))
        {
            foreach (var size in sizes) { await Resize(size); await Works($"{size.X}x{size.Y}", size); }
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
                foreach (var size in sizes) { await Resize(size); await Looks($"{lang} {text} {size.X}x{size.Y}".Trim(), size); }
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

    /// <summary>The words as the game gives them to the box: in its own language. The Korean folder of a translated data set is in English and
    /// our texts follow it, so the Korean ones come from our own table: they are measured with every data set.</summary>
    static string Say(string key) =>
        InKorean && OwnTexts.Of("kr").TryGetValue(key, out string text) && text.Length > 0 ? text : LaunchText.Of(key, UiAssets.OwnText);

    static bool InKorean => GameOptions.StringLanguage == "kr";

    const string KoreanReason = "\uC0C8 \uC9C0\uC5ED\uACFC \uC0C8 \uBCF4\uC2A4";

    // ---- the input

    async Task Click(Vector2 at, int times = 1)
    {
        for (int i = 0; i < times; i++)
            foreach (bool down in new[] { true, false })
            {
                if (phone) Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down });
                else
                {
                    if (down) Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                    Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down, Position = at, GlobalPosition = at });
                }
                await Frames(2);
            }
        await Seconds(0.5);
    }

    async Task Key(Key key)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
            await Frames(2);
        }
        await Seconds(0.5);
    }

    async Task Back()
    {
        if (phone) GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest); else await Key(Godot.Key.Escape);
        await Seconds(0.5);
    }

    /// <summary>The middle of the box's button in the picture.</summary>
    Vector2 Button(Vector2I size)
    {
        if (MessageBoxLayer.NativeWindow is not { Current: not null } w || w.Laid?.Find(BoxItem.Button, 0) is not { } b) { Check(false, "the box has no button"); return default; }
        var (x, y) = w.PlaceOf(w.Current);
        return new Vector2((float)(x + (b.X + b.Width / 2) * w.Scale), (float)(y + (b.Y + b.Height / 2) * w.Scale)) * (float)UiScale.For(new Vector2(size.X, size.Y));
    }

    // ---- the wait

    /// <summary>A reason longer than one is shown, as it is cut.</summary>
    static readonly string LongReason = SeenText.Cut(string.Concat(Enumerable.Repeat("New maps and a new boss tonight. ", 7)), RestartMessage.MaxReason);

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

    async Task<Wait> Start(string tag, string reason, bool note = true, string server = "Our small server")
    {
        var w = new Wait();
        w.Form = new RestartWait(note ? TakenNote() : null, w.Now + 9 * 60_000 + 58_000, 60)
        {
            Text = Say, Server = server, Reason = reason, Now = () => w.Now, Chance = () => 0.5, LookAt = (_, _) => { w.Asked = true; return w.Look.Task; }, Enter = (_, _) => w.Enter.Task,
        };
        ends.Clear();
        w.Form.Ended += how => ends.Add(how.ToString());
        RestartBoxLayer.Show(this, w.Form);
        w.Form.Start();
        await Shown(w, tag);
        return w;
    }

    /// <summary>The box is up, drawn by the new window, and says what the wait says now.</summary>
    async Task Shown(Wait w, string tag)
    {
        Check(await Until(() => MessageBoxQueue.Current()?.Msg == w.Form.Message, 20), $"{tag}: the box says '{MessageBoxQueue.Current()?.Msg}', not '{w.Form.Message}'");
        await Seconds(0.5);
        Check(MessageBoxLayer.NativeWindow?.Box?.Message == w.Form.Message, $"{tag}: the drawn box says '{MessageBoxLayer.NativeWindow?.Box?.Message}'");
        Check(MessageBoxQueue.Count == 0 && RestartBoxLayer.IsOpen, $"{tag}: {MessageBoxQueue.Count} boxes wait behind it");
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
        await Shown(w, tag);
    }

    void Ended(string tag, params string[] with)
    {
        Check(ends.SequenceEqual(with), $"{tag}: it ended with [{string.Join(' ', ends)}], not [{string.Join(' ', with)}]");
        Check(!RestartBoxLayer.IsOpen && MessageBoxQueue.Current() == null && MessageBoxQueue.Count == 0, tag + ": the box is still there");
        Check(!scene.Controller.Connecting, tag + ": a press went through to the login");
    }

    async Task Works(string tag, Vector2I size)
    {
        // it can be left at each step, however often the button is pressed
        var w = await Start(tag, "New maps");
        await Picture(tag + " wait");
        await Click(Button(size), 2);
        Ended(tag + " leave", "Login");
        w = await Start(tag, "");
        await Back();
        Ended(tag + " back", "Login");
        w = await Start(tag, "");
        await Key(Godot.Key.Enter);
        Ended(tag + " enter", "Login");
        w = await Start(tag, "");
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        await Click(Button(size));
        Ended(tag + " turn", "Login");
        // back, its turn, and in
        w = await Start(tag, "");
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        w.Now += 60_000;
        Check(await Until(() => w.Form.Step == RestartStep.Entering, 5), tag + ": its turn came, and it is at " + w.Form.Step);
        w.Enter.SetResult(RestartTry.In);
        await Seconds(0.5);
        Ended(tag + " in", "In");
        // another server answers there: said, and read before the login screen is free
        w = await Start(tag, "");
        await Found(w, RestartLook.OtherServer, RestartStep.Stopped, tag);
        Check(ends.Count == 0, tag + ": it ends before the player read why");
        await Click(Button(size));
        Ended(tag + " other", "Login");
        // the login screen made anew under it
        w = await Start(tag, "");
        var before = scene;
        GetTree().ReloadCurrentScene();
        if (!await Open(tag + " ")) return;
        Check(scene != before && ends.Count == 0, tag + ": the wait does not stay over a new login screen: " + string.Join(' ', ends));
        await Shown(w, tag + " anew");
        await Click(Button(size));
        Ended(tag + " anew", "Login");
        looked++;
    }

    async Task Looks(string tag, Vector2I size)
    {
        // the game's own box with one button, to hold ours against
        MessageBoxLayer.Ensure(this);
        MessageBoxQueue.ShowWithCallback(Say(LaunchText.RestartIsBack), 0, (_, _) => true);
        Check(await Until(() => MessageBoxLayer.NativeWindow?.Laid != null && MessageBoxLayer.NativeWindow.Box != null, 20), tag + ": the game's own box does not come up");
        await Seconds(0.5);
        await Look(tag + " own", size);
        MessageBoxQueue.Clear(1);
        await Seconds(0.5);

        Wait w = null;
        async Task Counts(int ms)
        {
            var (high, place) = (MessageBoxLayer.NativeWindow.Laid.Height, MessageBoxLayer.NativeWindow.PlaceOf(MessageBoxLayer.NativeWindow.Current));
            string text = w.Form.Message;
            w.Now += ms;
            await Shown(w, tag);
            Check(text != w.Form.Message && high == MessageBoxLayer.NativeWindow.Laid.Height && place == MessageBoxLayer.NativeWindow.PlaceOf(MessageBoxLayer.NativeWindow.Current), $"{tag}: the box jumps when its count goes on to '{w.Form.Message}'");
        }
        async Task One(string name, string why, bool note = true, string server = "Our small server")
        {
            if (w != null) RestartBoxLayer.Drop();
            await Seconds(0.4);
            w = await Start(tag, why, note, server);
            await Look($"{tag} {name}", size);
        }
        string reason = InKorean ? KoreanReason : "New maps and a new boss";
        await One("wait", reason);
        Check(GameStrings.IsKorean(w.Form.Message.Replace(reason, "")) == InKorean, $"{tag}: the box is in another language: '{w.Form.Message}'");
        // a second later: the box has not moved, and only its count is another
        await Counts(1000);
        await One("no reason", "");
        await One("no note", reason, note: false);
        await One("long", LongReason, server: new string('W', 60));
        await One("korean", KoreanReason);
        w.Now += 10 * 60_000;       // it should be back by now
        await Found(w, RestartLook.NotYet, RestartStep.Waiting, tag);
        await Look(tag + " late", size);
        await Found(w, RestartLook.Ready, RestartStep.Turn, tag);
        await Look(tag + " turn", size);
        await Counts(21_000);       // 9 seconds, and the last one
        await Counts(8_000);
        w.Now += 60_000;
        Check(await Until(() => w.Form.Step == RestartStep.Entering, 5), tag + ": its turn came, and it is at " + w.Form.Step);
        await Shown(w, tag);
        await Look(tag + " enter", size);
        foreach (var what in new[] { RestartLook.Unknown, RestartLook.OtherServer })
        {
            RestartBoxLayer.Drop();
            await Seconds(0.4);
            w = await Start(tag, "");
            await Found(w, what, RestartStep.Stopped, tag);
            await Look($"{tag} {what}", size);
        }
        RestartBoxLayer.Drop();
        await Seconds(0.4);
        w = await Start(tag, "", note: false);
        await Found(w, RestartLook.Ready, RestartStep.Stopped, tag);
        await Look(tag + " is back", size);
        RestartBoxLayer.Drop();
        await Seconds(0.4);
        w = await Start(tag, "");
        w.Now += RestartWait.GiveUpMs + 10 * 60_000;
        await Found(w, RestartLook.NotYet, RestartStep.Stopped, tag);
        await Look(tag + " gone", size);
        RestartBoxLayer.Drop();
        await Seconds(0.4);
        looked++;
    }

    async Task Look(string name, Vector2I size)
    {
        using var picture = await Picture(name);
        var faults = MessageBoxWindowCheck.Faults(picture, size, 0, phone ? Math.Ceiling(7 * Dpi / 25.4) : 0, static t => GD.Print("   restart box " + t));
        if (MessageBoxLayer.NativeWindow?.Laid is { } laid) GD.Print($"   restart box {name}: {laid.Width:0}x{laid.Height:0}, {faults.Count} faults");
        foreach (string f in faults) Check(false, $"{name}: {f}");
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
