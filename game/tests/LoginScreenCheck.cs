using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/login_screen.tscn; args after `--`: --sizes WxH,WxH, --langs NAME,NAME, --shot-dir DIR): the login screen's
/// logo, marks, buttons and form in each language and size, drawn by the engine and, once "Original windows" was switched on, by the
/// movies: the same picture on a PC, with what was typed kept. The moving picture behind is left out (res://tests/login_picture.tscn
/// compares it). On a phone (<c>--phone</c>, MS2_TOUCH_DPI): the parts stand on the screen and not on each other. Quits with 0 when it holds.
/// </summary>
public partial class LoginScreenCheck : Node
{
    public override void _Ready()
    {
        // the picture the game's start picks for the global client's data, which has no table of them
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        if (!packs.Exists("Xml", "table/loginbgbgm.xml")) Flow.GameFlow.SelectLoginBackdrop(packs, null, _ => 0);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LoginScreenDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/login.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class LoginScreenDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Typed = "tester", Secret = "abc";
    readonly List<string> fails = new();
    string shots;
    int looked;
    LoginScene scene;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("login screen FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (done()) return true; await Frames(1); }
        return done();
    }
    T Of<T>(string field) => (T)typeof(LoginScene).GetField(field, Private)!.GetValue(scene);

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        Check(looked > 0, "nothing was looked at");
        GD.Print(fails.Count == 0 ? $"login screen: ok, {looked} looked at" : $"login screen: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        shots = MailWindowCheck.Arg("--shot-dir");
        TouchDisplay.TestDevice = OS.GetCmdlineUserArgs().Contains("--phone");
        if (TouchDisplay.TestDevice && !OS.HasEnvironment("MS2_TOUCH_DPI")) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", "400");
        if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
        var sizes = (MailWindowCheck.Arg("--sizes") ?? "1280x720").Split(',').Select(static s => s.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : default).ToArray();
        var langs = MailWindowCheck.Arg("--langs")?.Split(',');
        if (langs == null) { await Looks(sizes, ""); return; }
        GameOptions.CanSwitchLanguage(0);      // reads the player's file first
        foreach (var (name, value) in new (string, object)[] { ("offered", Enumerable.Range(0, 8).ToArray()), ("askLanguage", false) })
            typeof(GameOptions).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        for (int i = 0; i < 8; i++)
        {
            string name = GameOptionLocale.StringDirectory(i);
            if (!langs.Contains(name, StringComparer.OrdinalIgnoreCase) || !GameOptions.CanSwitchLanguage(i)) continue;
            GameOptions.SwitchLanguageNow(i);
            if (scene != null) GetTree().ReloadCurrentScene();
            await Looks(sizes, name + " ");
        }
    }

    async Task Looks(Vector2I[] sizes, string language)
    {
        var before = scene;
        if (!await Until(() => GetTree().CurrentScene is LoginScene s && s != before, 60)) { Check(false, language + "no login screen"); return; }
        scene = (LoginScene)GetTree().CurrentScene;
        // a phone may tell its final screen when the title stands and the form does not yet
        if (TouchDisplay.TestDevice && scene.PhoneForm == null) ScreenMode.ApplyRequest(new WindowRequest(false, false, sizes[0].X, sizes[0].Y));
        // the picture behind moves, and the form comes with its title
        if (!await Until(() => scene.DialogOpen && Of<LoginBackdrop>("background") != null, 40))
        {
            Shot(language + "no form");
            Check(false, $"{language}no form (form {scene.DialogOpen}, picture {Of<LoginBackdrop>("background") != null}, ticket start {scene.Scene.Passport})");
            return;
        }
        if (scene.PhoneForm != null) { await Seconds(1); SameScreen(language + "at the start"); }
        Of<LoginBackdrop>("background").Visible = false;
        // the button that ends the game is there from the second showing on, in the client too
        foreach (bool classic in new[] { true, false }) await Look(classic);
        foreach (var size in sizes)
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
            await Seconds(2.5);
            string tag = $"{language}{size.X}x{size.Y}";
            // a window manager keeps a window inside a display that is too small, and then the pictures are of another size
            Check(GetWindow().Size == size, $"{tag}: the window is {GetWindow().Size.X}x{GetWindow().Size.Y}, the display is too small for the size asked");
            Check(scene.Controller.Native != null && scene.Scene.Native != null, tag + ": a movie opens, not the engine's own");
            scene.Controller.Native?.Fill(Typed, Secret, false);
            // a name that was filled in is chosen, as in the client; the movie's player here leaves that out
            if (scene.Controller.Native?.Id is NativeTextField id) id.Select(0, 0);
            GetViewport().GuiReleaseFocus();
            await Seconds(1);
            Image ownLit = null;
            if (scene.PhoneForm == null)
            {
                ownLit = await Lit(tag + " lit", 60);
                await Lit(null, 150);
            }
            var own = Shot(tag);
            looked++;
            // and as a player sees it, over the picture that moves
            Of<LoginBackdrop>("background").Visible = true;
            await Frames(4);
            Shot(tag + " whole");
            Of<LoginBackdrop>("background").Visible = false;
            await Frames(4);
            var line = scene.PhoneForm != null ? default : LocaleLine();
            Inside(tag, own.GetSize());
            if (looked == 1) await Runs(tag);
            if (scene.PhoneForm != null)
            {
                await OnPhone(tag);
                continue;
            }
            await Look(true);
            await Seconds(2.5);
            // the movie marks the name when its line gets the focus
            if (scene.Controller.Host.Get(scene.Controller.Host.Entity, "m_inputID") is AsObject input && scene.Controller.Host.Get(input, "textField") is AsTextField typed) typed.setSelection(0, 0);
            Check(scene.Controller.Native == null && scene.Scene.Native == null, tag + ": the movies do not open");
            Check((scene.Controller.Id, scene.Controller.Password) == (Typed, Secret), tag + ": what was typed is lost");
            Compare(tag + " with the light", await Lit(tag + " lit movie", 60), ownLit, line, 40);
            Compare(tag, await Lit(tag + " movie", 150), own, line, 32);
            await Look(false);
        }
    }

    /// <summary>A phone's form: measured as it is drawn, with no keyboard before a finger touches a line, and over the keyboard with both
    /// lines once one was touched.</summary>
    async Task OnPhone(string tag)
    {
        await Measured(tag);
        SameScreen(tag);
        Check(SystemKeyboard.Calls is not { } early || !early.Any(static c => c.Show), tag + ": the keyboard was asked for before a line was touched");
        var form = scene.PhoneForm;
        float high = (float)Math.Round(form.M.Screen.Height * 0.55);
        SystemKeyboard.Test(this, high);
        foreach (bool secret in new[] { false, true })
        {
            var line = secret ? form.PasswordBox : form.IdBox;
            var at = new Vector2(line.X + line.W / 2f, line.Y + line.H / 2f);
            foreach (bool down in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down });
                await Frames(3);
            }
            await Seconds(0.6);
            Check((secret ? form.View.Password : form.View.Id) is { Focused: true }, $"{tag}: a finger at {at} did not reach the {(secret ? "password" : "name")}");
            Check(SystemKeyboard.Calls.LastOrDefault(static c => c.Show) is { Show: true } call && call.Kind == DisplayServer.VirtualKeyboardType.Password == secret, tag + ": the keyboard is not told what the line is for");
            int top = form.M.Screen.Height - (int)high;
            Check(form.IdBox.Y >= form.M.SafeTop && form.PasswordBox.Bottom <= top, $"{tag}: the lines at {form.IdBox} and {form.PasswordBox} are not all over the keyboard from {top} on");
            Check(!((SceneTitleWindow)Title.Drawn).LogoShows, tag + ": the logo stands behind the form over the keyboard");
            Shot(tag + (secret ? " keyboard password" : " keyboard name"));
        }
        GetViewport().GuiReleaseFocus();
        SystemKeyboard.Test(this, 0);
        SystemKeyboard.Calls.Clear();
        await Seconds(0.5);
    }

    /// <summary>The parts beside the form are laid out for the screen the form is laid out for.</summary>
    void SameScreen(string tag)
    {
        var m = scene.PhoneForm.M;
        Check(scene.Title?.Room is { } room && room.FormLeft == PhoneLoginWindow.FormLeft(m) && room.Form == PhoneLoginWindow.FormTop(m), tag + ": the logo and the buttons are laid out for another screen than the form");
    }

    async Task Measured(string tag)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var set = ((PhonePageCanvas)Of<MovieDialog>("dialog").View.Native).Set;
        var c = PhoneMeasure.Of(scene.PhoneForm, set.Ink, set.Art, image);
        GD.Print($"   login screen {tag}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        // the form is a card at the lower edge, no page that fills the screen
        foreach (var fault in c.Faults.Where(static f => !f.StartsWith("card / area: ", StringComparison.Ordinal))) Check(false, $"{tag}: {fault}");
    }

    SceneTitleCanvas Title => Of<MovieDialog>("sceneMovie").View.Native as SceneTitleCanvas;

    /// <summary>The frame of the light that runs over the movie's logo without end; from 120 to its last there is none.</summary>
    int LightFrame()
    {
        var movie = Of<MovieDialog>("sceneMovie");
        return movie.Host.Get(movie.Host.Entity, "m_title") is AsMovieClip { numChildren: > 1 } title && title.getChildAt(1) is AsMovieClip light ? light.currentFrame - 1 : -1;
    }

    /// <summary>The picture with the light at a frame of it. The engine's light is told to stand there; for the movie's the game's time
    /// goes slowly up to it and stops, so that the frame the clip is at is the one on the screen, however slow the computer is.</summary>
    async Task<Image> Lit(string name, int frame)
    {
        if (Title is { } own) { Check(await Until(() => own.Shines, 20), $"{name}: the logo does not come"); own.ShineAt(frame); await Frames(4); return name == null ? null : Shot(name); }
        await Until(() => LightFrame() is var f && f >= frame - 20 && f < frame, 30);
        Engine.TimeScale = 0.1;
        Check(await Until(() => LightFrame() == frame, 60), $"the light over the movie's logo never comes to frame {frame}");
        Engine.TimeScale = 0;
        await Frames(4);
        var picture = Shot(name);
        Engine.TimeScale = 1;
        return picture;
    }

    /// <summary>Left alone the light runs, and is gone between two rounds.</summary>
    async Task Runs(string tag)
    {
        Title.ShineAt(-1);
        int lit = 0, dark = 0;
        var still = await Lit(tag + " no light", 150);
        Title.ShineAt(-1);
        for (int i = 0; i < 40 && (lit == 0 || dark == 0); i++)
        {
            await Seconds(0.2);
            // the caret under it blinks
            if (Upper(Shot(tag + " running")).SequenceEqual(Upper(still))) dark++; else lit++;
        }
        Check(lit > 0 && dark > 0, $"{tag}: the light over the logo does not run ({lit} pictures with it, {dark} without)");
        static ReadOnlySpan<byte> Upper(Image i) => i.GetData().AsSpan(0, i.GetWidth() * 3 * (i.GetHeight() * 6 / 10));
    }

    async Task Look(bool classic)
    {
        Settings.OriginalInventory = classic;
        scene.DrawingChanged();
        await Seconds(0.3);
    }

    Image Shot(string name)
    {
        var picture = GetViewport().GetTexture().GetImage();
        if (shots != null) picture.SavePng($"{shots}/{name.Replace(' ', '-')}.png");
        picture.Convert(Image.Format.Rgb8);
        return picture;
    }

    /// <summary>Every button on the screen, and none on the form.</summary>
    void Inside(string tag, Vector2I size)
    {
        var screen = new Rect2(Vector2.Zero, size);
        if (Of<MovieDialog>("sceneMovie").View.Native is not SceneTitleCanvas title) return;
        var win = (SceneTitleWindow)title.Drawn;
        Rect2 form = scene.PhoneForm is { } phone ? new Rect2(phone.Card.Box.X, phone.Card.Box.Y, phone.Card.Box.W, phone.Card.Box.H) : default;
        var onScreen = GetTree().Root.GetFinalTransform() * Of<MovieDialog>("sceneMovie").View.GetGlobalTransformWithCanvas();
        Check(screen.Encloses(form), $"{tag}: the form at {form} is outside the screen");
        for (int i = 0; i < win.Places.Count; i++)
        {
            var p = win.Places[i];
            var at = onScreen * new Rect2((float)(p.X * win.Scale), (float)(p.Y * win.Scale), (float)(p.Width * win.Scale), (float)(p.Height * win.Scale));
            Check(screen.Encloses(at) && !at.Intersects(form), $"{tag}: the button {(SceneTitleSpot)p.Part} at {at} is outside the screen or on the form {form}");
        }
    }

    /// <summary>The line of the locale name: the movie has one English text for all languages, the engine's form has the player's.</summary>
    Rect2I LocaleLine()
    {
        var dialog = Of<MovieDialog>("dialog");
        var e = (AsDisplayObject)dialog.Host.Entity;
        var at = GetTree().Root.GetFinalTransform() * dialog.View.GetGlobalTransformWithCanvas() * new Rect2((float)(e.x + LoginWindow.BoxX * e.scaleX), (float)(e.y + LoginWindow.BoxY * e.scaleY),
            (float)(LoginWindow.BoxWide * e.scaleX), (float)(LoginWindow.BoxHigh * e.scaleY));
        return new Rect2I((Vector2I)at.Position.Floor(), (Vector2I)at.Size.Ceil());
    }

    /// <summary>Two pictures, and where they are apart: a caret and the smoothing of an edge are let through.</summary>
    void Compare(string tag, Image a, Image b, Rect2I line, int most)
    {
        if (a.GetSize() != b.GetSize()) { Check(false, $"{tag}: {a.GetSize()} and {b.GetSize()}"); return; }
        var (p, q) = (a.GetData(), b.GetData());
        int wide = a.GetWidth(), over = 0;
        double sum = 0;
        Rect2I box = default;
        for (int i = 0; i < p.Length; i += 3)
        {
            int d = Math.Max(Math.Abs(p[i] - q[i]), Math.Max(Math.Abs(p[i + 1] - q[i + 1]), Math.Abs(p[i + 2] - q[i + 2])));
            sum += d;
            if (d <= most) continue;
            var at = new Rect2I(i / 3 % wide, i / 3 / wide, 1, 1);
            if (line.HasPoint(at.Position)) continue;
            box = over++ == 0 ? at : box.Merge(at);
        }
        GD.Print(FormattableString.Invariant($"   login screen {tag}: {sum / (p.Length / 3):0.000} of 255 apart, {over} pixels by more than {most}, all in {box}"));
        Check(over < p.Length / 3 / 3000 + 300, tag + ": it looks other than the movies");
    }
}
