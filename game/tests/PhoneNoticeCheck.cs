using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The notice lines of the HUD (uisystemtext) on a phone, measured: letters at least as large as the phone chat's, two lines at
/// most, the whole text, in the middle, inside the safe area, clear of the buttons, the keyboard, the corner parts and the first-run help.
/// The texts are the longest refusals of the language's own table. <c>--size WxH --text 100..150 --language XX --shot-dir D --hand left</c>;
/// <c>--form pc|tablet</c>: the lines keep the client's place and size. The same is measured for the lines the engine draws and, with
/// <c>--window-ui=classic</c>, for the movie's. <c>--part switch</c>: only the option between the two, changed while they show.</summary>
public partial class PhoneNoticeCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(3120, 1440);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        bool pc = MailWindowCheck.Arg("--form") == "pc";
        Settings.TouchMode = pc ? TouchOptions.Mode.Off : TouchOptions.Mode.On;
        TouchDisplay.TestDevice = !pc;
        Settings.TextSize = int.Parse(MailWindowCheck.Arg("--text") ?? "100");
        Settings.TouchLeftHanded = MailWindowCheck.Arg("--hand") == "left";
        Settings.TouchCompactControls = MailWindowCheck.Arg("--hud") == "full" ? TouchOptions.Mode.Off : TouchOptions.Mode.Auto;
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PhoneNoticeDriver { Name = "PhoneNoticeDriver", Wanted = size });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class PhoneNoticeDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public Vector2I Wanted;
    readonly List<string> fails = new();
    HudScene hud;
    string shotDir;

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print("phone notice FAIL: " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    /// <summary>Waits for what a slow machine reaches later; at most ten seconds.</summary>
    async Task Until(Func<bool> reached)
    {
        for (double end = Time.GetTicksMsec() + 10000; !reached() && Time.GetTicksMsec() < end;) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    MovieDialog Movie => Field<MovieDialog>("systemText");

    public override void _Ready() { shotDir = MailWindowCheck.Arg("--shot-dir"); _ = Guarded(); }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("phone notice: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    const float ChatLetters = 34, OpenChatLetters = 40;     // the phone chat's, at the reference height
    static readonly (int Type, string Clip, float Letters, bool Older)[] Lines =
    [
        (SystemTextController.FieldName, "m_fieldMessage", ChatLetters, false),     // it waits for the yellow line
        (SystemTextController.Warning, "m_gameWarnMessage", OpenChatLetters, true), (SystemTextController.Warning2, "m_gameWarnMessage2", ChatLetters, false),
        (SystemTextController.Info, "m_gameInfoMessage", ChatLetters, false), (SystemTextController.Info2, "m_gameInfoMessage2", ChatLetters, false),
        (SystemTextController.Quest, "m_questMessage", 0, true), (SystemTextController.Gm, "m_gmMessage", ChatLetters, false),
        (SystemTextController.Letter, "m_letterMessage", ChatLetters, false),
        (SystemTextController.Emergency, "m_emergency", ChatLetters, false), (SystemTextController.Interact, "m_interactMessage", ChatLetters, false),
        (SystemTextController.GuildMegaphone, "m_guildMegaphoneMessage", ChatLetters, true), (SystemTextController.AiWarning, "m_aiWarningMessage", ChatLetters, true),
    ];

    T Call<T>(string name, params object[] args) => (T)typeof(HudScene).GetMethod(name, Private).Invoke(hud, args);
    Rect2 Place(TouchHudPart part) => Call<Rect2>("TouchPlaceBox", part);
    Rect2 Help => (Rect2)typeof(HudScene).GetField("touchHelpBox", Private).GetValue(hud);
    /// <summary>The engine's lines, null while the movie shows them.</summary>
    NativeSystemText Part => hud.SystemText.Native;
    AsMovieClip Clip(string name) => ((AsContainer)Movie.Host.Entity).Children.First(c => c.InstanceName == name) as AsMovieClip;

    /// <summary>A text with letters: its rows, the pixels they cover, the size of its letters, how much of it shows, whether its field holds
    /// all of it; <c>Leaves</c>: the quest line that goes off the screen.</summary>
    readonly record struct Said(string Clip, string Text, int Rows, Rect2 Box, float Letters, double Alpha, bool Whole, bool Leaves);

    /// <summary>A line's texts that are on the screen, or all lines'.</summary>
    List<Said> Now(string of = null)
    {
        var said = new List<Said>();
        if (Part == null)
        {
            foreach (var line in Lines)
                if (of == null || of == line.Clip)
                    foreach (var f in Texts(Clip(line.Clip)))
                        if (f.Text.Trim().Length > 0 && f.EffectivelyVisible)
                        {
                            var (box, letters) = Drawn(f);
                            double alpha = 1;
                            for (AsDisplayObject o = f; o != null; o = o.Parent) alpha = Math.Min(alpha, o.alpha);
                            said.Add(new(line.Clip, f.Text, Count(f), box, letters, alpha, f.textHeight <= f.Box.H - 3.9 && f.textWidth <= f.Box.W - 3.9, f.Parent.InstanceName == "step3"));
                        }
            return said;
        }
        if (Canvas(Movie.View) is not { } canvas) return said;
        var to = canvas.GetGlobalTransformWithCanvas();
        foreach (var t in canvas.Now())
        {
            string clip = Lines.First(l => l.Type == t.Type).Clip;
            if ((of == null || of == clip) && t.Said.Trim().Length > 0 && t.Alpha > 0)
                said.Add(new(clip, t.Said, t.Rows, to * t.Box, t.Letters * to.Y.Length(), t.Alpha, t.Whole, t.Text == 2));
        }
        return said;
    }

    internal static Ms2Godot.Ui.Native.SystemTextCanvas Canvas(Node of) => Find<Ms2Godot.Ui.Native.SystemTextCanvas>(of);

    static T Find<T>(Node of) where T : Node
    {
        if (of is T c) return c;
        for (int i = 0; i < of.GetChildCount(); i++) if (Find<T>(of.GetChild(i)) is { } found) return found;
        return null;
    }

    /// <summary>A line that was measured makes room for the next one: the movie's is hidden, the engine's come to their end.</summary>
    void Hide(string clip)
    {
        if (Part == null) { Clip(clip).visible = false; return; }
        var turn = typeof(NativeSystemText).GetMethod("Turn", Private, Type.EmptyTypes);
        for (int i = 0; i < 4000 && Part.Showing; i++)
        {
            if (Part.Of(SystemTextController.AiWarning).Frame > 1) Part.EndAiWarning();
            // the controller stops it while it paces the lines itself
            Part.StartClock();
            turn.Invoke(Part, null);
        }
        Check(!Part.Showing, clip + ": comes to its end" + Up());
    }

    /// <summary>The engine's lines that are not at their end.</summary>
    string Up() => Part == null ? "" : string.Concat(Lines.Where(l => Part.Of(l.Type).Frame > 1).Select(l => $" [{l.Clip} frame {Part.Of(l.Type).Frame}, {Part.Waiting(l.Type)} wait]"));

    static IEnumerable<AsTextField> Texts(AsContainer of)
    {
        foreach (var c in of.Children)
            if (c is AsTextField f) yield return f;
            else if (c is AsContainer inner) foreach (var t in Texts(inner)) yield return t;
    }

    Vector2 Pixel(AsDisplayObject o, double x, double y)
    {
        var (gx, gy) = o.LocalToGlobal(x, y);
        return Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)gx, (float)gy);
    }

    /// <summary>The lines with letters: a line handed on as html ends with an empty one.</summary>
    static int Count(AsTextField f) => f.numLines - (f.Text[^1] is '\n' or '\r' ? 1 : 0);

    /// <summary>The pixels the lines of a text cover, and its letters' size.</summary>
    (Rect2 Box, float Letters) Drawn(AsTextField f)
    {
        int lines = Count(f);
        double w = f.textWidth, h = f.textHeight * lines / f.numLines, line = TextMeasure.LineHeight(f.FontClass, f.FontSize, f.Leading);
        double y = f.VerticalAlign == "center" ? f.Box.Y + (f.Box.H - h) / 2 : f.Box.Y + 2, x = f.Box.X + (f.Box.W - w) / 2;
        if (f.InstanceName == "textField" && f.Parent.InstanceName == "") x = f.Box.X + f.getLineMetrics(0).x;
        var at = Pixel(f, x, y);
        return (new Rect2(at, Pixel(f, x + w, y + h) - at), (float)(f.FontSize * h / (lines * line - f.Leading)) * (Pixel(f, 0, 1).Y - Pixel(f, 0, 0).Y));
    }

    async Task Shot(string name)
    {
        if (shotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(Path.Combine(shotDir, name + ".png"));
    }

    static string Language => MailWindowCheck.Arg("--language") ?? "EN";
    static bool Korean(string t) => Ms2.Formats.World.GameStrings.IsKorean(t);

    /// <summary>The longest plain texts of the language's table that a line of this many letters can be asked to hold.</summary>
    string[] LongTexts()
    {
        int most = Language is "KR" or "CN" or "JP" ? 62 : 125;
        var texts = new Ms2.Formats.World.GameStrings(Field<UiAssets>("assets").Packs, Language.ToLowerInvariant()).CommonTables().Common.Values;
        // a data set whose Korean table holds another language: the client's own Korean texts
        return Longest((Language == "KR" ? texts.Concat(Ms2.Formats.World.OwnTexts.Of("kr").Values).Where(Korean) : texts)
            .Where(t => t.Length <= most && t.IndexOfAny(['<', '{', '$', '\\', '\n', '&']) < 0)).Take(2).ToArray();
    }

    string LongMapName()
    {
        var names = new Ms2.Formats.World.GameStrings(Field<UiAssets>("assets").Packs, Language.ToLowerInvariant()).Shared("mapname");
        return Longest(names.Values.Where(t => !t.Contains('#') && (Language != "KR" || Korean(t)))).FirstOrDefault()
            ?? Longest(Ms2.Formats.World.OwnTexts.Of("kr").Values.Where(t => t.Length <= 14 && Korean(t))).First();
    }

    static IEnumerable<string> Longest(IEnumerable<string> of) => of.Distinct().OrderByDescending(t => t.Length).ThenBy(t => t, StringComparer.Ordinal);

    void Show(int type, string text)
    {
        if (type == SystemTextController.AiWarning) hud.SystemText.ShowTimedMessage(text, type, 4000);
        else hud.SystemText.ShowMessage(text, type, 0);
    }

    async Task Run()
    {
        Settings.TouchHelpRead = false;     // an earlier run in the same user folder may have closed it
        await Frames(3);
        for (int i = 0; i < 1200 && (hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        for (int i = 0; i < 1800 && !(Ms2Godot.Field.LoadComplete && hud.SystemText is { } lines && (lines.Native != null || lines.Host?.Entity != null)); i++) await Frames(1);
        for (int i = 0; i < 24 && Help.Size.X <= 0; i++) await Seconds(.5);      // the field's own name goes first
        var texts = LongTexts();
        Check(texts.Length == 2, "the table has long texts");
        if (texts.Length < 2) return;
        foreach (string t in texts) GD.Print($"phone notice text ({t.Length}): {t}");
        bool phone = PhoneWindows.Form == WindowForm.Phone;
        GD.Print($"phone notice drawn by the {(Part != null ? "engine" : "movie")}, form {PhoneWindows.Form}, the client's place {Movie.PcPlace}, now {Movie.Fitted}, help {Help}");
        Check(phone == (MailWindowCheck.Arg("--form") == null), $"form {PhoneWindows.Form}");
        if (phone && Settings.TouchCompactControls != TouchOptions.Mode.Off) Check(Help.Size.X > 0, "the first-run help shows before the notices");
        string map = LongMapName();
        GD.Print($"phone notice map name ({map.Length}): {map}");
        if (MailWindowCheck.Arg("--part") == "switch") { await Switch(texts, phone); return; }
        if (MailWindowCheck.Arg("--part") == "cinematic") { await CutScene(texts, phone); return; }
        if (MailWindowCheck.Arg("--part") == "film") { await Film(phone); return; }
        if (MailWindowCheck.Arg("--part") == "bar") { await Caption(texts[0]); await Offers(); await TopBar(texts[0]); return; }
        foreach (var line in Lines) await One(line, line.Type == SystemTextController.FieldName ? [map] : texts, phone);
        if (!phone) return;
        TouchDisplay.TestKeyboard = Wanted.Y * .55f;
        await Frames(5);
        await One(Lines[1], texts, true, "keys");
        await One(Lines[10], texts, true, "keys");
        TouchDisplay.TestKeyboard = 0;
        await Together(texts);
        if (Part != null) await Announced(texts);
        if (Part != null) await Lobby(texts);
        if (Part != null) await Ticker(texts[0]);
        if (Part != null) await Caption(texts[0]);
        if (Part != null) await Offers();
        if (Part != null) await Notes(texts);
        if (Part != null) await Rewards(texts[0]);
        if (Part != null) await Tab();
        if (Part != null) await TopBar(texts[0]);
        await Changing(texts[0]);
        foreach (var line in Lines) Hide(line.Clip);
        await Seconds(.3);
        Check(Help.Size.X > 0, "the first-run help is back after the notices");
    }

    /// <summary>A line that has ended may stay with all of it faded out.</summary>
    Said[] OnScreen() => Now().Where(t => t.Alpha > .05).ToArray();

    bool NoticeUp => (bool)typeof(HudScene).GetProperty("PhoneNoticeUp", Private).GetValue(hud);

    /// <summary>The lines shown before end by themselves, the announcement too.</summary>
    async Task AllGone()
    {
        if (Part == null) foreach (var line in Lines) Clip(line.Clip).visible = true;
        for (int i = 0; i < 60 && (OnScreen().Length > 0 || NoticeUp); i++) await Seconds(.25);
        await Seconds(.4);
        Check(OnScreen().Length == 0, "the lines end by themselves: " + string.Join("; ", OnScreen()));
        Check(!NoticeUp, "no line is up any more" + Up());
    }

    /// <summary>What a player's group, a game master and a refusal say in one moment stands apart, over the buttons.</summary>
    async Task Together(string[] texts)
    {
        Said[] now = [];
        for (int again = 0; again < 4 && now.Length < 3; again++)      // they leave by themselves: shown once more when a slow run came too late
        {
            foreach (int type in new[] { SystemTextController.Gm, SystemTextController.GuildMegaphone, SystemTextController.Warning })
            {
                if (type == SystemTextController.Gm) await AllGone();
                Show(type, texts[type == SystemTextController.Warning ? 1 : 0]);
            }
            await Still("m_gameWarnMessage", .6);
            await Arrived();
            // before the picture: with a slow one the warning has begun to leave
            now = OnScreen();
        }
        await Shot("together");
        GD.Print("phone notice together: " + string.Join("; ", now));
        Check(now.Length == 3, $"together: three lines, not {now.Length}");
        for (int i = 0; i < now.Length; i++)
        {
            Check(now[i].Box.End.Y <= Place(TouchHudPart.Buttons).Position.Y && now[i].Box.Position.Y >= 0, $"together: {now[i]} on the free part of the screen");
            for (int k = 0; k < i; k++) Check(!now[i].Box.Grow(-1).Intersects(now[k].Box.Grow(-1)), $"together: {now[i]} over {now[k]}");
        }
    }

    /// <summary>An announcement and a refusal, both on the screen. They leave by themselves: shown once more when a slow run came too late.</summary>
    async Task UnderAnnouncement(string text, string line, string helpWaits)
    {
        for (int again = 0; again < 4; again++)
        {
            hud.TopLayer.ShowMessage(text, 4000);
            for (int i = 0; i < 20 && helpWaits != null && Help.Size.X > 0; i++) await Seconds(.05);
            if (helpWaits != null) Check(Help.Size.X <= 0, helpWaits + ": the first-run help waits");
            Show(SystemTextController.Warning, line);
            await Seconds(.6);
            await Still("m_gameWarnMessage", 0);
            await Arrived();
            if (OnScreen().Length > 0 && hud.TopLayer.Native is not { Frame: < 0 }) return;
            await AllGone();
        }
    }

    /// <summary>The announcement over all windows: one row and the longest text, a refusal under it.</summary>
    async Task Announced(string[] texts)
    {
        var m = PhoneUi.MetricsFor(GetWindow(), 1);
        float k = (float)(m.K * m.TextScale), under = 0;
        async Task<float> Alone()
        {
            await AllGone();
            Show(SystemTextController.Warning, texts[1]);
            await Still("m_gameWarnMessage", .3);
            var alone = OnScreen();
            Check(alone.Length == 1, $"the line alone: {string.Join("; ", alone.Select(l => l.Box))}");
            return alone.Length == 1 ? alone[0].Box.Position.Y : -1;
        }
        float before = await Alone();
        foreach (var (what, text) in new[] { ("announcement", texts[1][..Math.Min(12, texts[1].Length)].Trim()), ("announcement-long", texts[0]) })
        {
            await AllGone();
            await UnderAnnouncement(text, texts[1], what);
            var canvas = Find<Ms2Godot.Ui.Native.TopLayerNotifyCanvas>(Field<MovieDialog>("topLayer").View);
            var to = canvas.GetGlobalTransformWithCanvas();
            var (rows, own, size) = canvas.Now();
            var box = to * own;
            float letters = size * to.Y.Length();
            var line = OnScreen();
            await Shot(what);
            string at = $"{what} {box} letters {letters:0.0} rows {rows}, the line {string.Join("; ", line.Select(l => l.Box))}";
            GD.Print("phone notice " + at);
            Check(rows is 1 or 2, at + ": two rows at most");
            Check(letters >= ChatLetters * k - .5f, at + $": letters, wanted {ChatLetters * k:0.0}");
            Check(box.Position.X >= m.SafeLeft - 1 && box.End.X <= m.SafeRight + 1 && box.Position.Y >= m.SafeTop, at + ": in the safe area");
            Check(Mathf.Abs(box.GetCenter().X - Wanted.X * .5f) <= 4 * k, at + ": in the middle");
            Check(line.Length == 1 && line[0].Box.Position.Y >= box.End.Y, at + ": the line stands under it");
            Check(box.End.Y <= Place(TouchHudPart.Buttons).Position.Y, at + ": over the buttons");
            if (line.Length == 1) under = line[0].Box.Position.Y;
        }
        for (int i = 0; i < 40 && hud.TopLayer.Native is { Frame: >= 0 }; i++) await Seconds(.25);
        Check(hud.TopLayer.Native is not { Frame: >= 0 }, "the announcement ends by itself");
        // with large letters the line can stand under the announcement's place by itself
        float after = await Alone();
        Check(Mathf.Abs(after - before) <= 1 && before <= under + 1 && (Settings.TextSize > 100 || before < under - 16 * k),
            $"the line makes room for the announcement and goes back: {before}, {under}, {after}");
    }

    /// <summary>The room before a dungeon: its title, the announcement and a refusal stand one under the other, and none pushes another.</summary>
    async Task Lobby(string[] texts)
    {
        await AllGone();
        int room = (int)Field<Ms2.Ui.UiModel>("hudModel").Tables.DungeonRooms.RoomList[0].Id;
        typeof(HudScene).GetMethod("OnDungeonWaiting", Private).Invoke(hud, [new Ms2.Net.Packets.DungeonWaiting(room, 4)]);
        await Seconds(.5);
        var movie = Field<MovieDialog>("dungeonLobbyMovie");
        Check(movie != null && Find<Ms2Godot.Ui.Native.DungeonLobbyCanvas>(movie.View) != null, "lobby: the engine draws the title");
        if (movie == null || Find<Ms2Godot.Ui.Native.DungeonLobbyCanvas>(movie.View) is not { } title) return;
        Rect2 Band() => title.GetGlobalTransformWithCanvas() * new Rect2(0, 0, (float)NativeLobbyTitle.Wide, (float)NativeLobbyTitle.High);
        Rect2 Announcement() { var c = Find<Ms2Godot.Ui.Native.TopLayerNotifyCanvas>(Field<MovieDialog>("topLayer").View); return c.GetGlobalTransformWithCanvas() * c.Now().Item2; }
        var alone = Band();
        await UnderAnnouncement(texts[1], texts[1], null);
        var (band, box, line) = (Band(), Announcement(), OnScreen());
        for (int i = 0; i < 10; i++)
        {
            await Frames(1);
            Check(Band() == band && Announcement().Position.IsEqualApprox(box.Position), $"lobby: the title moved from {band} to {Band()}, the announcement from {box} to {Announcement()}");
        }
        await Shot("lobby");
        string at = $"lobby: title {band}, announcement {box}, line {string.Join("; ", line.Select(l => l.Box))}";
        GD.Print("phone notice " + at);
        Check(band == alone, at + $": the title was at {alone} before the announcement");
        Check(box.Position.Y >= band.End.Y - 1, at + ": the announcement stands under the title");
        Check(line.Length == 1 && line[0].Box.Position.Y >= box.End.Y, at + ": the line stands under the announcement");
        typeof(HudScene).GetMethod("CloseDungeonLobby", Private).Invoke(hud, null);
        await Frames(3);
        Check(Announcement().Position.Y < box.Position.Y, $"lobby: without the title the announcement stands higher again, {Announcement()} after {box}");
    }

    /// <summary>The ticker: under the chat line, as wide, clear of all the parts beside it, and large enough for a finger.</summary>
    async Task Ticker(string text)
    {
        hud.CommunityPopup.Show(text, "");
        for (int i = 0; i < 40 && hud.CommunityPopup.Native is null; i++) await Seconds(.1);
        await Seconds(5);       // the line runs in from the right
        var screen = PhoneUi.ScreenOf(GetWindow());
        var movie = Field<MovieDialog>("communityPopup");
        var part = hud.CommunityPopup.Native;
        Check(movie != null && part != null, "the ticker is up");
        if (movie == null || part == null) return;
        var to = Find<Ms2Godot.Ui.Native.CommunityPopupCanvas>(movie.View).GetGlobalTransformWithCanvas();
        var panel = Ms2.Ui.Hud.NativeCommunityPopup.Panel;
        var box = to * new Rect2(0, 0, (float)panel.W, (float)panel.H);
        float unit = to.Y.Length(), tap = (float)part.Reach * unit;
        await Shot("ticker");
        string at = $"ticker {box}, {unit:0.00} pixels a unit, a finger's height {tap:0}";
        GD.Print("phone notice " + at + ", chat " + Place(TouchHudPart.ChatLine));
        Check(tap >= PhoneMetrics.TapMm * screen.Dpi / 25.4 - 1, at + ": large enough for a finger");
        // as far to the side as the chat line above it, which may go to the screen's own edge
        Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.Position.Y >= screen.Top - 1, at + ": in the safe area");
        foreach (var other in Enum.GetValues<TouchHudPart>())
        {
            if (other == TouchHudPart.Screen) continue;
            var its = Place(other);
            if (its.Size.X > 0 && its.Grow(-1).Intersects(box)) Check(false, $"{at}: over {other} {its}");
        }
        hud.CommunityPopup.Close();
        await Seconds(.3);
    }

    /// <summary>The action key's caption: words of a readable size without a key, inside the safe area and off what a finger uses.</summary>
    async Task Caption(string text)
    {
        using var said = new SaidCaption(hud);
        var c = hud.ActionTooltip;
        var screen = PhoneUi.ScreenOf(GetWindow());
        Check(c.Native != null, "the caption is native");
        if (c.Native is not { } part) return;
        foreach (var (name, words, kind) in new[] { ("word", "Talk", "key"), ("line", text[..Math.Min(text.Length, 40)], "key"), ("watch", "Talk", "watch") })
        {
            said.Say(words, kind);
            await Seconds(.7);
            await Until(() => part.Frame == NativeActionTooltip.Standing);
            await Shot("caption-" + name);
            var to = Find<Ms2Godot.Ui.Native.ActionTooltipCanvas>(Field<MovieDialog>("actionTooltip").View).GetGlobalTransformWithCanvas();
            var box = to * new Rect2(0, 0, (float)part.PanelW, (float)NativeActionTooltip.PanelH);
            float letters = 15 * to.Y.Length();
            string at = $"caption {name} {box}, letters {letters:0} pixels";
            GD.Print("phone notice " + at);
            Check(part.Frame == NativeActionTooltip.Standing, $"{at}: it stands, frame {part.Frame}");
            Check(!part.HasKey, at + ": no key for a finger");
            Check(letters >= 34 * PhoneMetrics.ScaleFor(screen, 0), at + ": large enough to read");
            Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.Position.Y >= screen.Top - 1 && box.End.Y <= screen.Height - screen.Bottom + 1, at + ": in the safe area");
            foreach (var other in Enum.GetValues<TouchHudPart>())
            {
                if (other is TouchHudPart.Screen or TouchHudPart.ChatText || other == TouchHudPart.KillCount && !hud.KillCountShown) continue;
                var its = Place(other);
                if (its.Size.X > 0 && its.Grow(-1).Intersects(box)) Check(false, $"{at}: over {other} {its}");
            }
        }
        // a target beside each part that stands on the screen, and under the notes: it keeps off them
        var (target, project) = (c.Target, c.Project);
        using var sign = new EventSign(hud);
        var notes = Field<WhisperNotifyController>("whisperNotify");
        notes?.AddWhisper(77200, text, "");
        await Seconds(.5);
        var noted = Call<RectD>("get_WhisperNotesBox");
        Check(noted.W > 0, "a note is up beside the caption");
        await Until(() => sign.Box.Position.X > GetWindow().Size.X / 2);        // it is laid beside the map after its first frames
        Check(sign.Box.Size.X > 0, "an event's tile is up beside the caption");
        var pc = Field<MovieDialog>("actionTooltip").PcPlace;
        // the notes first: theirs fades by itself
        foreach (var (name, beside) in new[] { ("notes", new Rect2((float)noted.X, (float)noted.Y, (float)noted.W, (float)noted.H)), ("minimap", Place(TouchHudPart.Minimap)), ("quests", Place(TouchHudPart.QuestStrip)), ("event", sign.Box) })
        {
            if (beside.Size.X <= 0) continue;
            var middle = beside.GetCenter();
            c.Target = () => new Ms2.Formats.Model.Vec3(1, 1, 1);
            c.Project = _ => ((middle.X - pc.X) / pc.Scale, (middle.Y - pc.Y) / pc.Scale);
            said.Say("Talk", "key");
            await Seconds(.8);
            var to = Find<Ms2Godot.Ui.Native.ActionTooltipCanvas>(Field<MovieDialog>("actionTooltip").View).GetGlobalTransformWithCanvas();
            var box = to * new Rect2(0, 0, (float)part.PanelW, (float)NativeActionTooltip.PanelH);
            GD.Print($"phone notice caption for a target under the {name} {beside}: {box}");
            await Shot("caption-by-" + name);
            Check(!beside.Grow(-1).Intersects(box), $"caption {box}: over the {name} {beside}");
        }
        await StaysUnderAWindow("caption", () => Find<Ms2Godot.Ui.Native.ActionTooltipCanvas>(Field<MovieDialog>("actionTooltip").View));
        (c.Target, c.Project) = (target, project);
        said.Take();
        await Until(() => part.Frame == NativeActionTooltip.Gone);
        Check(part.Frame == NativeActionTooltip.Gone, "the caption goes with its action");
    }

    /// <summary>What the offers are asked from: the check fishes and plays without doing either. What the scene asks is put back.</summary>
    sealed class SaidOffers : IDisposable
    {
        readonly SmartPushField field;
        readonly (Func<bool> Fishing, Func<int> Instrument, Func<int, bool> Buff) was;
        public bool Up, On;

        public SaidOffers(SmartPushManager manager)
        {
            field = (SmartPushField)typeof(SmartPushManager).GetField("field", Private)!.GetValue(manager);
            was = (field.FishingAllowed, field.Instrument, field.EventBuff);
            field.FishingAllowed = () => Up;
            field.Instrument = () => Up ? 1 : 0;
            field.EventBuff = kind => On && kind == 1;
        }

        public void Dispose() => (field.FishingAllowed, field.Instrument, field.EventBuff) = was;
    }

    /// <summary>An event's gift tile beside the small map, as with an event of the server; away again with the end of the block.</summary>
    sealed class EventSign : IDisposable
    {
        readonly HudScene hud;
        readonly MovieDialog tile;

        static FieldInfo Of(string name) => typeof(HudScene).GetField(name, Private);

        public EventSign(HudScene hud)
        {
            this.hud = hud;
            const long now = 1_500_000_000;
            Ms2.Net.Packets.DtRewardEvent[] held = [new(12, [new(0, 820, 0, 20000004, 2, 1, 0, 0, 0)], true, 1, false, false)];
            var board = new DtEventBoard { Events = () => held, Values = new GameEventUserValues(() => now), ServerNow = () => now, Level = () => 60 };
            var c = new DtEventDialogController(board) { Minimap = () => ((bool, double?)?)typeof(HudScene).GetMethod("EventFieldMinimap", Private)!.Invoke(hud, null) };
            tile = new MovieDialog((UiAssets)Of("assets")!.GetValue(hud), c, (UiModel)Of("hudModel")!.GetValue(hud), ScreenMode.PixelSize(hud.GetWindow()));
            Of("dtEvent")!.SetValue(hud, c);
            Of("dtEventMovie")!.SetValue(hud, tile);
            ((Node)Of("uiRoot")!.GetValue(hud))!.AddChild(tile);
        }

        public Rect2 Box => Of("eventTilesBox")!.GetValue(hud) is RectD { W: > 0 } b ? new((float)b.X, (float)b.Y, (float)b.W, (float)b.H) : default;

        public void Dispose()
        {
            Of("dtEvent")!.SetValue(hud, null);
            Of("dtEventMovie")!.SetValue(hud, null);
            tile.Host.Unload();
            tile.QueueFree();
        }
    }

    /// <summary>The offer buttons: large enough for a finger and to read, inside the safe area, off what a finger uses.</summary>
    async Task Offers()
    {
        var screen = PhoneUi.ScreenOf(GetWindow());
        var strip = Field<SmartPushStripController>("smartPushStrip");
        using var said = new SaidOffers(Field<SmartPushManager>("smartPushManager"));
        foreach (bool on in new[] { false, true })
        {
            (said.Up, said.On) = (true, on);
            await Seconds(.9);
            await Shot(on ? "offers-on" : "offers");
            if (strip.Native is not { } part) { Check(false, "the offers are native"); return; }
            Check(part.Buttons.Count == 2, $"two offers, {part.Buttons.Count} there");
            var to = Find<Ms2Godot.Ui.Native.SmartPushCanvas>(Field<MovieDialog>("smartPushMovie").View).GetGlobalTransformWithCanvas();
            float scale = to.Y.Length(), least = (float)(PhoneMetrics.TapMm * screen.Dpi / 25.4) - 1;
            foreach (var b in part.Buttons)
            {
                var its = part.PlaceOf(b);
                var box = to * new Rect2((float)its.X, (float)its.Y, (float)its.W, (float)its.H);
                string at = $"offer \"{b.Text}\" {box}, letters {15 * scale:0} pixels";
                GD.Print("phone notice " + at);
                Check(box.Size.X >= least && box.Size.Y >= least, at + ": large enough for a finger");
                Check(15 * scale >= 34 * PhoneMetrics.ScaleFor(screen, 0), at + ": large enough to read");
                Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.Position.Y >= screen.Top - 1 && box.End.Y <= screen.Height - screen.Bottom + 1, at + ": in the safe area");
                foreach (var other in Enum.GetValues<TouchHudPart>())
                {
                    // the chat's lines fade by themselves, and the place of a kill count is free without one
                    if (other is TouchHudPart.Screen or TouchHudPart.ChatText || other == TouchHudPart.KillCount && !hud.KillCountShown) continue;
                    var place = Place(other);
                    if (place.Size.X > 0 && place.Grow(-1).Intersects(box)) Check(false, $"{at}: over {other} {place}");
                }
            }
        }
        await StaysUnderAWindow("offers", () => Find<Ms2Godot.Ui.Native.SmartPushCanvas>(Field<MovieDialog>("smartPushMovie").View));
        said.Up = false;
        await Seconds(.5);
        Check(strip.Native.Buttons.Count == 0, "the offers go with what they offer");
    }

    /// <summary>The reward toasts: over the health globe, clear of the parts beside them, and their button large enough for a finger.</summary>
    async Task Rewards(string text)
    {
        var c = Call<RewardNotifyController>("EnsureRewardNotify");
        var movie = Field<MovieDialog>("rewardNotifyMovie");
        Check(c?.Native != null && movie != null, "the toasts are native");
        if (c?.Native is not { } part || movie == null) return;
        var screen = PhoneUi.ScreenOf(GetWindow());
        (string Name, Action Show)[] cases =
        [
            ("money", () => c.ShowMoney(12345678, 5)),
            ("long", () => c.ShowAchieve(text[..Math.Min(text.Length, 60)], "", 0)),
            ("level", c.ShowSkillLevelUp),
            ("row", c.ShowSkillLevelUp),        // with the notice buttons over the health globe
        ];
        var buttons = Field<HighlightGameMenuController>("highlightMenu")?.Native;
        foreach (var (name, show) in cases)
        {
            if (name == "row") buttons?.ShowKinds(63);
            for (int i = 0; i < 40 && part.Shown != null; i++) part.Complete();
            show();
            for (int i = 0; i < 20 && part.Shown == null; i++) await Seconds(.1);
            await Seconds(.8);
            Check(part.Shown != null, $"toast {name}: none shows");
            if (part.Shown == null) continue;
            var canvas = Find<Ms2Godot.Ui.Native.RewardNotifyCanvas>(movie.View);
            var to = canvas.GetGlobalTransformWithCanvas();
            float unit = to.Y.Length(), wide = (float)Math.Max(part.TitleWidth, RewardPlace.Band);
            var field = NativeRewardNotify.Bounds;
            var box = to * new Rect2((float)(field.W - wide) / 2, 0, wide, (float)field.H);
            await Shot("toast-" + name);
            string at = $"toast {name} {box}, {unit:0.00} pixels a unit, title {part.TitleWidth:0}";
            GD.Print($"phone notice {at}, stick {Place(TouchHudPart.Stick)}, buttons {Place(TouchHudPart.Buttons)}, globe {Place(TouchHudPart.StatBar)}");
            Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.End.Y <= screen.Height - screen.Bottom + 1, at + ": in the safe area");
            Check(unit * 16 * Math.Max(100, Settings.TextSize) / 100 >= 34 * PhoneMetrics.ScaleFor(screen, 0), at + ": large enough to read");
            Check(name != "long" || canvas.LineGap != null, at + ": no line over the title");
            if (canvas.LineGap is { } gap) Check(gap.Now >= gap.Plain - .5f, $"{at}: the line over the title runs into it, {gap.Now:0.0} units between them instead of {gap.Plain:0.0}");
            if (part.Shown.Type == NativeRewardNotify.LevelUp)
            {
                var b = part.ButtonHits;
                Check(b.H * unit >= PhoneMetrics.TapMm * screen.Dpi / 25.4 - 1, at + ": its button large enough for a finger");
                float label = canvas.LabelLetters * unit;
                GD.Print($"phone notice {at}: letters of {label:0.0} pixels on the button");
                Check(label >= 34 * PhoneMetrics.ScaleFor(screen, 0), $"{at}: the button's letters are too small, {label:0.0} pixels");
                box = box.Merge(to * new Rect2((float)b.X, (float)b.Y, (float)b.W, (float)b.H));
            }
            foreach (var other in Enum.GetValues<TouchHudPart>())
            {
                if (other is TouchHudPart.Home or TouchHudPart.Safe or TouchHudPart.Across or TouchHudPart.Screen) continue;
                if (other == TouchHudPart.ChatText) continue;    // its lines fade by themselves, and a toast of two seconds takes no finger from them
                var its = Place(other);
                if (its.Size.X > 0 && its.Grow(-1).Intersects(box)) Check(false, $"{at}: over {other} {its}");
            }
            Check(Help.Size.X <= 0 || !Help.Intersects(box), $"{at}: over the first-run help {Help}");
            var row = Call<RectD>("HighlightRow", false);
            Check(name != "row" || row.W > 0, $"{at}: the notice buttons are not up");
            if (row.W > 0) Check(!new Rect2((float)row.X, (float)row.Y, (float)row.W, (float)row.H).Grow(-1).Intersects(box), $"{at}: over the notice buttons {row}");
        }
        buttons?.ShowKinds(0);
        part.Complete();
        await Seconds(.3);
    }

    /// <summary>The tab of the notice page: beside the open menu, its buttons large enough for a finger, the open panel on the screen
    /// from top to bottom, and the phone's Back and the menu's close fold it.</summary>
    async Task Tab()
    {
        var movie = Field<MovieDialog>("notice");
        var c = movie?.Host.Controller as NoticeDialogController;
        Check(c?.Native != null, "the notice tab is native");
        if (c?.Native is not { } part) return;
        c.Service = new WebBrowserService();        // no browser is asked
        c.NoticeUrl = "";
        Check(!MovieDialog.IsViewShown(movie), "the tab is away with the menu closed");
        Menu("Menu");
        await Seconds(.6);
        Check(MovieDialog.IsViewShown(movie), "the tab stands beside the open menu");
        await Shot("tab-menu");
        var screen = PhoneUi.ScreenOf(GetWindow());
        double least = PhoneMetrics.TapMm * screen.Dpi / 25.4 - 1;
        var entity = (AsDisplayObject)movie.Host.Entity;
        Rect2 On(RectD r) => movie.View.GetGlobalTransformWithCanvas() * new Rect2((float)(entity.x + r.X), (float)(entity.y + r.Y), (float)r.W, (float)r.H);
        var handle = On(part.HandleArea with { X = NativeNoticeDialog.Handle.X + part.X });
        GD.Print($"phone notice tab: handle {handle}, reach {part.Reach:0.0} units, room {Place(TouchHudPart.Notice)}");
        Check(handle.Position.X >= screen.Left - 1 && handle.Position.Y >= 0 && handle.End.Y <= screen.Height, $"the handle {handle} in the safe area");
        Check(part.Reach * movie.View.GetGlobalTransformWithCanvas().X.X >= least, "the handle is large enough for a finger");
        foreach (var other in Enum.GetValues<TouchHudPart>())
        {
            if (other is TouchHudPart.Home or TouchHudPart.Safe or TouchHudPart.Across or TouchHudPart.Screen or TouchHudPart.Notice) continue;
            var its = Place(other);
            if (its.Size.X > 0 && its.Grow(-1).Intersects(handle)) GD.Print($"phone notice tab: the handle over {other} {its}");
        }
        c.ToggleShowHide();
        await Seconds(.8);
        await Shot("tab-open");
        var panel = On(NativeNoticeDialog.Panel with { X = part.X });
        var page = On(part.PageArea with { X = part.PageArea.X + part.X });
        var web = On(part.Web with { X = part.Web.X + part.X });
        GD.Print($"phone notice tab: open, panel {panel}, page {page}, web button {web}");
        Check(part.Open && page.Position.Y >= 0 && page.End.Y <= screen.Height + 1 && web.Position.Y >= 0, "the page and its button on the screen");
        Check((bool)Call<object>("FoldNotice"), "Back folds the open tab");
        await Seconds(.6);
        Check(!part.Open && part.Away, "the panel is away after Back");
        c.ToggleShowHide();
        await Seconds(.6);
        Menu("None");
        await Seconds(.6);
        Check(!part.Open && !MovieDialog.IsViewShown(movie), "the menu's close folds the tab");
    }

    bool OnAButton(Rect2 box)
    {
        var layout = Field<TouchLayout>("touchLayout");
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
        {
            Vector2 middle = new(layout.X(b), layout.Y(b));
            if (layout.Radius(b) > 0 && middle.Clamp(box.Position, box.End).DistanceTo(middle) < layout.Radius(b) - 1) return true;
        }
        return false;
    }

    /// <summary>The bar at the top: away without the menu; beside it large enough for a finger and to read, in the safe area, off all
    /// that stays on the screen with the menu open.</summary>
    async Task TopBar(string text)
    {
        var movie = Field<MovieDialog>("upperHud");
        var c = Field<UpperHudController>("upperHudSide");
        Check(c?.Native != null, "the top bar is native");
        if (c?.Native is not { } part) return;
        bool lean = Settings.TouchCompactControls != TouchOptions.Mode.Off;     // with the full controls it is always there
        Check(MovieDialog.IsViewShown(movie) != lean, "the top bar is away with the menu closed, with the few controls only");
        // before the menu: a new window closes it
        using var sign = new EventSign(hud);
        await Until(() => sign.Box.Position.X > GetWindow().Size.X / 2);        // it is laid beside the map after its first frames
        Check(sign.Box.Size.X > 0, "an event's tile is up beside the top bar");
        Menu("Menu");
        await Seconds(.6);
        Check(MovieDialog.IsViewShown(movie), "the top bar stands beside the open menu");
        var screen = PhoneUi.ScreenOf(GetWindow());
        double least = PhoneMetrics.TapMm * screen.Dpi / 25.4 - 1;
        foreach (string with in new[] { "", " with a notice", " under a kill count" })
        {
            bool full = with.Length > 0, kills = with.Contains("kill");
            if (full && !kills) c.SetNotice(text);
            for (int i = 0; i < 25 && kills; i++) hud.KillCount.OnNpcKilled(true, 1, 0, false, 50, 50);
            await Seconds(!full ? .2 : kills ? .5 : 2);
            await Shot(!full ? "top" : kills ? "top-kills" : "top-notice");
            Check(MovieDialog.IsViewShown(movie), $"the top bar stands{with}");
            Check(hud.KillCountShown == kills, $"the kill count shows: {kills}");
            var entity = (AsDisplayObject)movie.Host.Entity;
            var to = movie.View.GetGlobalTransformWithCanvas();
            Rect2 On(RectD r) => to * new Rect2((float)(entity.x + r.X), (float)(entity.y + r.Y), (float)r.W, (float)r.H);
            var box = On(part.Room);
            // the line under the row is shorter than the row
            Rect2 row = On(new RectD(0, 0, part.Room.W, part.RowsH)), line = On(part.NoticePlace);
            string at = $"top bar {box}{with}, letters {16 * to.Y.Length():0} pixels";
            GD.Print($"phone notice {at}, rows {part.RowsH:0}, widest {part.Widest:0}, money \"{part.Meso}\" \"{part.Merat}\"");
            Check(part.Finger, at + ": in the form for a finger");
            Check(Math.Abs(part.LetterSize - 16 * Math.Clamp(Settings.TextSize, 100, Ms2.Ui.Accessibility.TextSizePolicy.MaxPercent) / 100.0) < .5, $"{at}: the letters are of size {part.LetterSize}, not of the text size {Settings.TextSize}");
            Check(16 * to.Y.Length() >= 34 * PhoneMetrics.ScaleFor(screen, 0), at + ": large enough to read");
            Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.Position.Y >= screen.Top - 1 && box.End.Y <= screen.Height, at + ": in the safe area");
            Check(!full || part.NoticeRun.Length > 0, at + ": the notice runs");
            foreach (var b in Enum.GetValues<TopButton>().Select(k => part[k]).Where(b => b.Shown))
            {
                var its = On(new RectD(b.X, b.Y, NativeUpperHud.FingerButton, NativeUpperHud.FingerButton));
                Check(its.Size.X >= least && its.Size.Y >= least && box.Grow(1).Encloses(its), $"{at}: {b.Kind} {its} large enough for a finger");
            }
            var tile = sign.Box.Grow(-1);
            GD.Print($"phone notice event tile {sign.Box}, guide's cards {Place(TouchHudPart.Navigator)}");
            // all the room it may fill, with larger amounts as well
            var room = On(new RectD(0, 0, part.Widest, part.RowsH));
            Check(!tile.Intersects(room) && !(full && tile.Intersects(line)), $"{at}: its room {room} goes over the event's tile {sign.Box}");
            foreach (var other in Enum.GetValues<TouchHudPart>())
            {
                if (other is TouchHudPart.Home or TouchHudPart.Safe or TouchHudPart.Across or TouchHudPart.Screen) continue;
                if (other == TouchHudPart.ChatText) continue;                   // its lines fade by themselves
                // a kill count's place is kept, and free without one; a small phone has no room for the bar below it
                if (other == TouchHudPart.KillCount && (!kills || Wanted.Y < 800)) continue;
                var its = Place(other).Grow(-1);
                bool over = its.Size.X > 0 && (its.Intersects(row) || full && its.Intersects(line));
                // the buttons stand in a ring: nothing is in the corners of the box round them
                if (other == TouchHudPart.Buttons) over = over && (OnAButton(row) || full && OnAButton(line));
                if (over) Check(false, $"{at}: over {other} {its}");
            }
        }
        hud.KillCount.Hide();
        c.SetNotice("");
        Menu("None");
        await Seconds(.6);
        Check(MovieDialog.IsViewShown(movie) != lean, "the top bar goes with the menu, with the few controls only");
        await Until(() => !hud.KillCountShown);     // it fades, and the bar stands under it until then
        Check(!hud.KillCountShown, "the kill count is away");
        await Seconds(.3);
        if (!lean) await StaysUnderAWindow("top bar", () => Find<Ms2Godot.Ui.Native.UpperHudCanvas>(movie.View));
    }

    /// <summary>A window over the whole screen lets the parts under it show through: what stands among them does not move onto them.</summary>
    async Task StaysUnderAWindow(string what, Func<CanvasItem> canvas)
    {
        var was = canvas().GetGlobalTransformWithCanvas();
        typeof(HudScene).GetMethod("ToggleInventory", Private).Invoke(hud, null);
        await Until(() => PhoneWindows.Covers);
        await Seconds(.4);
        await Shot(what.Replace(' ', '-') + "-under-window");
        Check(PhoneWindows.Covers, $"{what}: a window is over it");
        var now = canvas().GetGlobalTransformWithCanvas();
        GD.Print($"phone notice {what} under a window: {was.Origin} {now.Origin}");
        Check(now.IsEqualApprox(was), $"{what}: under a window it moves from {was} to {now}");
        typeof(HudScene).GetMethod("ToggleInventory", Private).Invoke(hud, null);
        await Until(() => !PhoneWindows.Covers);
        await Seconds(.4);
    }

    /// <summary>The whisper, gift and boss notes: under the chat line, clear of all the parts beside them, and large enough to read.</summary>
    async Task Notes(string[] texts)
    {
        var c = Field<WhisperNotifyController>("whisperNotify");
        var movie = Field<MovieDialog>("whisperNotifyMovie");
        Check(c?.Native != null && movie != null, "the notes are native");
        if (c?.Native == null || movie == null) return;
        var screen = PhoneUi.ScreenOf(GetWindow());
        foreach (bool ticker in new[] { false, true })
        {
            if (ticker) { hud.CommunityPopup.Show(texts[0], ""); await Seconds(.6); }
            for (int i = 0; i < 3; i++)
            {
                if (i == 1) c.AddSystemWhisper("boss", "", texts[1]);
                else c.AddWhisper(77000 + i + (ticker ? 10 : 0), texts[i % texts.Length], "");
                await Seconds(.1);
            }
            await Seconds(.7);
            var canvas = Find<Ms2Godot.Ui.Native.WhisperNotifyCanvas>(movie.View);
            var rows = c.Native.Rows.Where(r => r.Alpha > .5).ToArray();
            string at = "notes" + (ticker ? " under the ticker" : "");
            Check(canvas != null && rows.Length > 0, at + ": none stands");
            Check(Help.Size.X <= 0, at + ": the first-run help waits");
            if (canvas == null || rows.Length == 0) return;
            var to = canvas.GetGlobalTransformWithCanvas();
            var boxes = rows.Select(r => to * new Rect2((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height)).ToArray();
            await Shot("notes" + (ticker ? "-ticker" : ""));
            float unit = to.Y.Length(), letters = unit * (float)NativeWhisperNotify.LetterSize * Settings.TextSize / 100;
            double smallest = 34 * PhoneMetrics.ScaleFor(screen, 0);
            GD.Print($"phone notice {at}: {string.Join("; ", boxes)}, {unit:0.00} pixels a unit, letters {letters:0}");
            Check(letters >= NativeWhisperNotify.LetterSize * PhoneMetrics.ScaleFor(screen, 0) * 2.4, $"{at}: letters of {letters:0} pixels");
            Check(rows[^1].Y == 0, at + ": the newest stands on top");
            foreach (var box in boxes)
            {
                Check(box.Position.X >= screen.Left - 1 && box.End.X <= screen.Width - screen.Right + 1 && box.Position.Y >= screen.Top - 1, $"{at}: {box} in the safe area");
                foreach (var other in Enum.GetValues<TouchHudPart>())
                {
                    if (other == TouchHudPart.Screen) continue;
                    if (other == TouchHudPart.ChatText && letters <= smallest + 1) continue;    // its lines fade and take no finger; smaller letters would be worse
                    var its = Place(other);
                    if (its.Size.X > 0 && its.Grow(-1).Intersects(box)) Check(false, $"{at}: {box} over {other} {its}");
                }
                foreach (var next in boxes) if (next != box && next.Grow(-1).Intersects(box)) Check(false, $"{at}: {box} over {next}");
            }
            if (ticker && Find<Ms2Godot.Ui.Native.CommunityPopupCanvas>(Field<MovieDialog>("communityPopup")?.View) is { } line)
            {
                var panel = NativeCommunityPopup.Panel;
                var over = line.GetGlobalTransformWithCanvas() * new Rect2(0, 0, (float)panel.W, (float)panel.H);
                Check(boxes.All(b => !b.Intersects(over)), $"{at}: over it, {over}");
            }
            hud.CommunityPopup.Close();
            for (int i = 0; i < 80 && c.Native.Rows.Count > 0; i++) await Seconds(.25);
            Check(c.Native.Rows.Count == 0, at + ": they end by themselves");
        }
    }

    /// <summary>The phone turned, a window opened and closed, and the options changed while a line is up.</summary>
    async Task Changing(string text)
    {
        var safe = TouchDisplay.TestSafe;
        async Task<bool> Now(string what, bool phone, Action set)
        {
            await AllGone();
            Show(SystemTextController.Warning, text);
            await Still("m_gameWarnMessage", .3);
            set();
            await Seconds(.4);
            if (OnScreen().Length == 0) { Show(SystemTextController.Warning, text); await Still("m_gameWarnMessage", .3); }     // a slow run came too late
            // before the picture, as above
            var on = OnScreen();
            await Shot(what);
            GD.Print($"phone notice {what}: form {PhoneWindows.Form} {string.Join("; ", on)}");
            Check(on.Length == 1, $"{what}: the line stays up, {on.Length} on the screen");
            Check((Movie.Fitted != null) == phone, $"{what}: {(phone ? "fitted" : "the client's place")}");
            if (on.Length != 1) return false;
            var m = PhoneUi.MetricsFor(GetWindow(), 1);
            Check(on[0].Box.Position.X >= m.SafeLeft - 1 && on[0].Box.End.X <= m.SafeRight + 1 && Mathf.Abs(on[0].Box.GetCenter().X - Wanted.X * .5f) <= 6 * m.K, $"{what}: {on[0].Box} in the middle, inside the edges");
            if (!phone) Check(Part != null ? Part.PhoneRoom == null : Clip("m_gameWarnMessage") is { scaleX: 1 } c && Texts(c).All(f => f.scaleX == 1), $"{what}: the client's sizes");
            return true;
        }
        var turned = new Vector4(safe.Z, safe.Y, safe.X, safe.W);
        await Now("turned", true, () => TouchDisplay.TestSafe = turned);
        await Now("turned back", true, () => TouchDisplay.TestSafe = safe);
        await Now("window open", true, () => typeof(HudScene).GetMethod("ToggleInventory", Private).Invoke(hud, null));
        Check(PhoneWindows.Covers, "window open: it has the screen");
        await Now("window closed", true, () => typeof(HudScene).GetMethod("ToggleInventory", Private).Invoke(hud, null));
        var (windows, compact) = (Settings.TouchWindows, Settings.TouchCompactControls);
        await Now("original size", false, () => Settings.TouchWindows = TouchOptions.Mode.Off);
        await Now("phone size", true, () => Settings.TouchWindows = windows);
        await Now("compact off", true, () => Settings.TouchCompactControls = TouchOptions.Mode.Off);
        await Now("compact on", true, () => Settings.TouchCompactControls = compact);
        await AllGone();
    }

    /// <summary>The older text goes over to another field: no frame shows it before it is fitted.</summary>
    async Task Handover(string clip, bool phone, double seconds)
    {
        bool whole = true;
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);     // what the frame has drawn
            foreach (var t in Now(clip)) whole &= !phone || t.Rows <= 2;
        }
        Check(whole, clip + ": fitted in every frame");
    }

    /// <summary>Until the movie's own movement of the line has ended (a slow run has fewer frames for it).</summary>
    async Task Still(string clip, double least)
    {
        await Seconds(least);
        var last = Vector4.Zero;
        ulong end = Time.GetTicksMsec() + 1500, since = Time.GetTicksMsec();     // by time: with slow frames the line is gone after a few
        for (int same = 0; (same < 2 || Time.GetTicksMsec() < since + 130) && Time.GetTicksMsec() < end; await Frames(1))
        {
            var now = Vector4.Zero;
            foreach (var t in Now(clip)) { var b = t.Box; now += new Vector4(b.Position.X, b.Position.Y, b.Size.X, b.Size.Y); }
            if (now.IsEqualApprox(last)) same++;
            else (same, since) = (0, Time.GetTicksMsec());
            if (MailWindowCheck.Arg("--moves") != null) GD.Print($"phone notice move {clip} {Time.GetTicksMsec() - end + 1500} {now}");
            last = now;
        }
    }

    /// <summary>Until no line comes in any more: on a slow machine one stands still for a few frames before it moves to its place.</summary>
    async Task Arrived()
    {
        for (int i = 0; i < 40 && OnScreen().Any(t => !t.Leaves && t.Alpha < .97); i++) await Seconds(.05);
    }

    async Task One((int Type, string Clip, float Letters, bool Older) line, string[] texts, bool phone, string tag = "")
    {
        string clip = line.Clip;
        if (Part == null) Clip(clip).visible = true;
        // a line shown before goes first: the movie queues the red line behind it
        for (int i = 0; tag.Length > 0 && i < 40 && (Part != null ? Part.Showing : Texts(Clip(clip)).Any(f => f.Text.Trim().Length > 0)); i++) await Seconds(.25);
        string name = line.Clip + tag;
        for (int again = 0; again < 4; again++)      // it leaves by itself: shown once more when a slow run came too late
        {
            Show(line.Type, texts[0]);
            await Still(clip, .6);
            if (line.Older) { Show(line.Type, texts[1]); await Handover(clip, phone, .6); await Still(clip, 0); }
            await Shot(name);
            if (Now(clip).Count > 0) break;
        }
        if (!phone) { Check(Movie.Fitted == null && (Part != null ? Part.PhoneRoom == null : Clip(clip).scaleX == 1), name + ": the client's place"); Hide(clip); return; }
        var m = PhoneUi.MetricsFor(GetWindow(), 1);
        float k = (float)(m.K * m.TextScale), floor = m.SafeBottom - TouchDisplay.Keyboard(GetViewport());
        floor = Mathf.Min(floor, Place(TouchHudPart.Buttons).Position.Y);
        var shown = Now(clip);
        Check(shown.Count > 0, name + ": shows a text");
        Check(Help.Size.X <= 0, name + ": the help waits");
        Rect2 before = default;
        foreach (var f in shown)
        {
            var (box, letters) = (f.Box, f.Letters);
            string at = $"{name} '{f.Text[..Math.Min(12, f.Text.Length)]}' {box} letters {letters:0.0} lines {f.Rows}";
            GD.Print($"phone notice {at} alpha {f.Alpha:0.00}");
            Check(texts.Any(t => f.Text.Contains(t)), at + ": whole text");
            Check(f.Rows <= (line.Type == SystemTextController.FieldName ? 3 : 2), at + ": two lines");
            Check(f.Whole, at + ": inside its box");
            Check(letters >= (line.Letters == 0 ? ChatLetters * .8f : line.Letters) * k - (line.Type == SystemTextController.Emergency ? 1.5f : .5f), at + $": letters, wanted {line.Letters * k:0.0}");
            Check(box.Position.X >= m.SafeLeft - 1 && box.End.X <= m.SafeRight + 1 && (box.Position.Y >= m.SafeTop || f.Leaves), at + ": in the safe area");
            Check(box.End.Y <= floor, at + $": above the buttons and the keyboard ({floor:0})");
            if (line.Type != SystemTextController.Emergency)     // its text begins beside a figure
                Check(Mathf.Abs(box.GetCenter().X - Wanted.X * .5f) <= 4 * k + (line.Type == SystemTextController.FieldName ? 12 * k : 0), at + ": in the middle");
            if (before.Size.X > 0) Check(before.Grow(-2).Intersects(box.Grow(-2)) == false, at + $": clear of the older line {before}");
            before = box;
            foreach (var part in new[] { TouchHudPart.Minimap, TouchHudPart.Navigator, TouchHudPart.StatBar, TouchHudPart.Stick, TouchHudPart.QuestStrip, TouchHudPart.ChatLine })
                if (Place(part) is { Size.X: > 0 } p && p.Intersects(box)) GD.Print($"phone notice NOTE {at}: over {part} {p}");
        }
        Hide(clip);
    }
}
