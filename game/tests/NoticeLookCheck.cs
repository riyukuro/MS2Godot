using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The lines and notices over the field drawn natively beside the movies' (res://tests/notice_look.tscn): the offline HUD says the
/// same in both modes, stepped by one clock, and the whole picture is compared in the same frames. <c>-- --out DIR</c> gets a picture
/// per case (the movie's, ours, the difference). Quits with 1 when more than <c>--allow N</c> pixels (60) of a case differ clearly or
/// an edge of what is drawn stands more than a pixel off (<c>--only a,b</c>: cases whose name starts so).
/// </summary>
public partial class NoticeLookCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new NoticeLookDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class NoticeLookDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const double Frame = 1000.0 / 60;
    long seconds = 5000;     // the server's, for the ticker
    static readonly Color Back = new(0.45f, 0.55f, 0.4f);
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    double tick = 1_000_000;
    int wait, failures;
    bool started;

    static object Get(object o, string name) => o.GetType().GetField(name, Private)?.GetValue(o);
    static string Arg(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
    static bool Asked(string name) => Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);

    static void Say(string s) => GD.Print("notice look: " + s);
    void Fail(string what) { failures++; Say("FAIL " + what); }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 900_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || ++wait < 30) return;
        hud = h;
        started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        Say($"{(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s)), {(Time.GetTicksMsec() - startMs) / 1000} s");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>A notice in both forms.</summary>
    /// <param name="Late">Its window is only there while something shows.</param>
    sealed record Part(string Name, string Field, string Show, Func<bool> Native, Action Step, Action Empty, bool Late = false);

    MovieDialog DialogOf(Part p) => (MovieDialog)Get(hud, p.Field);

    /// <summary>The part in one of its forms with nothing on it: the form is changed there and back.</summary>
    void Fresh(Part p, bool classic)
    {
        // the clock is told in whole ms: from the middle of one, every frame of both forms comes in the same step
        tick = Math.Ceiling(tick / 50) * 50 + .5;
        foreach (bool now in new[] { !classic, classic })
        {
            Settings.OriginalInventory = now;
            hud.GetType().GetMethod(p.Show, Private, Type.EmptyTypes).Invoke(hud, null);
        }
        p.Empty();
        if (!p.Late && p.Native() == classic) Fail($"{p.Name}: the mode did not change (original {classic})");
        Own(p);
    }

    void Own(Part p)
    {
        if (DialogOf(p) is not { } d) return;
        d.View.AutoPlay = false;
        d.Player.Clock = () => tick;
    }

    void Step(Part p, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            tick += Frame;
            p.Step();
            DialogOf(p)?.Player.Advance(Frame, 1);
        }
    }

    /// <summary>The rest of the interface blinks and changes by itself.</summary>
    void Alone(MovieDialog dialog)
    {
        var way = new HashSet<Node>();
        for (Node n = dialog.View; n != null && n != hud; n = n.GetParent()) way.Add(n);
        foreach (var own in way)
            foreach (var n in own.GetParent().GetChildren())
                if (n is CanvasLayer layer) layer.Visible = way.Contains(n);
                else if (n is CanvasItem item && (item.Modulate.A > 0) != way.Contains(n)) item.Modulate = way.Contains(n) ? Colors.White : Colors.Transparent;
    }

    async Task<Image> Drawn(Part p)
    {
        if (DialogOf(p) is { } dialog) Alone(dialog);
        if (MouseCursorLayer.Instance is { } pointer) pointer.Visible = false;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    /// <summary>One case: what is said, by the frames it is said before, and the frames looked at.</summary>
    async Task Case(Part p, string name, Action<int> say, params int[] at)
    {
        if (!Asked(name)) return;
        var seen = new List<Image>();
        foreach (bool classic in new[] { true, false })
        {
            Fresh(p, classic);
            await Frames(1);
            int now = 0;
            foreach (int f in at)
            {
                for (; now < f; now++) { say(now); Step(p, 1); }
                if (p.Late && DialogOf(p) != null && p.Native() == classic) Fail($"{p.Name}: shown in the other form (original {classic})");
                seen.Add(await Drawn(p));
            }
        }
        for (int i = 0; i < at.Length; i++) Judge($"{name}-{at[i]:000}", seen[i], seen[i + at.Length], EdgesOnly(name, at[i]));
        foreach (var s in seen) s.Dispose();
    }

    /// <summary>The pixels that differ clearly; those in a line one pixel wide apart (a picture's edge at a part of a pixel).</summary>
    static (int Apart, int Lines) Differ(byte[] p, byte[] q, byte[] d)
    {
        int apart = 0, lines = 0;
        bool before = false, one = false;
        for (int i = 0; i + 2 < p.Length; i += 3)
        {
            int m = 0;
            for (int k = 0; k < 3; k++)
            {
                int by = Math.Abs(p[i + k] - q[i + k]);
                m = Math.Max(m, by);
                d[i + k] = (byte)Math.Min(255, by * 4);
            }
            bool far = m > 16;
            if (far && before) { apart += one ? 2 : 1; one = false; }
            else if (far) one = true;
            else if (one) { lines++; one = false; }
            before = far;
        }
        return (apart, lines);
    }

    /// <summary>The box of what is drawn over the plain ground.</summary>
    static Rect2I Ink(byte[] p, int w, int h)
    {
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++, i += 3)
            {
                if (Math.Abs(p[i] - Back.R8) + Math.Abs(p[i + 1] - Back.G8) + Math.Abs(p[i + 2] - Back.B8) < 48) continue;
                (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
            }
        return r < 0 ? default : new Rect2I(l, t, r - l + 1, b - t + 1);
    }

    /// <summary>Where the letters may stand a part of a pixel apart, so that only the place of the whole is judged: lines that come in
    /// or go magnified (another raster size), the quest's, whose clip is a little higher than wide (the movie takes the letters' size
    /// from the height), and a centred row of several, which the movie places by a width of its own measure and we by the drawn
    /// letters'.</summary>
    static bool EdgesOnly(string name, int frame) =>
        name.StartsWith("news") && frame is > 5 and < 20 || name.StartsWith("interact") && frame is > 2 and < 18 || name.StartsWith("quest")
        // the ticker's light while it crosses the middle: its mask has round corners, and in the movie's view such a mask swallows part of
        // the light added under it (with a plain rectangle in its place both are the same to the pixel)
        || name == "ticker" && frame is 40 or 500
        // the letter's text while it is larger than it stands, and the megaphone's in the frames it rolls in: letters at a part of a pixel
        || name == "letter" && frame is 5 or 20 or 75 or 150 || name == "guilds" && frame == 70
        // the movie breaks this line one word early in the other font, and its notes stand up to a pixel apart once one has gone
        || name == "note-boss-font" || name == "note-three" && frame == 120
        || name.Contains("-long") || name.Contains("-text")
        // the movie's view fades a speaker behind a mask twice as they come and go, with the picture and with its mask
        || (name == "side-talk" || name == "side-war") && frame == 184 || name == "side-bottom" && frame != 60
        // a chapter's name is a picture of letters the movie draws a little larger than they are: letters at a part of a pixel
        || name.StartsWith("book-name") && frame == 250
        // in the other font, and with one story in this one, the movie offers to scroll a story of which every line is seen
        || name is "book-font" or "book-goes-font" or "book-item"
        // the light that runs over the pressed button is a sixtieth of a second apart
        || name.StartsWith("book-goes") && frame == 205
        // the movie's book is larger than this window, and what ends the page lies below it: ours is made as large as fits
        || name.StartsWith("book") && name.Contains("-scale150")
        // the guide's balloon centres its words by a width of the movie's own measure, and its plates grow, shrink and carry words at a
        // part of a pixel; so does the line on a screen of another scale
        || name.StartsWith("guide-arrows") && name != "guide-arrows-plain" || name == "guide-sum" && frame is not (22 or 26 or 40)
        // the last row of a tip's ground falls on half a pixel while it grows
        || name.StartsWith("guide-tip") && frame is > 10 and < 30
        || name.StartsWith("guide-line") && name.Contains("-scale150")
        // letters the other font lacks stand on the line of its own here, and two pixels under it in the movie
        || name is "side-war-font" or "side-wedding-font" || name.StartsWith("guide-") && name.EndsWith("-font");

    void Judge(string name, Image movie, Image ours, bool edgesOnly)
    {
        int allow = int.TryParse(Arg("--allow"), out int n) ? n : 60;
        var size = movie.GetSize();
        if (size != ours.GetSize()) { Fail($"{name}: {size} and {ours.GetSize()}"); return; }
        byte[] p = movie.GetData(), q = ours.GetData(), d = new byte[p.Length];
        var (apart, lines) = Differ(p, q, d);
        Rect2I a = Ink(p, size.X, size.Y), b = Ink(q, size.X, size.Y);
        var off = new[] { b.Position.X - a.Position.X, b.Position.Y - a.Position.Y, b.End.X - a.End.X, b.End.Y - a.End.Y };
        Say($"{name}: {apart} pixels differ clearly, {lines} in lines one pixel wide; drawn {a.Size.X}x{a.Size.Y} at {a.Position}, edges off by {string.Join(" ", off)}");
        if (apart > allow && !edgesOnly) Fail($"{name}: {apart} pixels differ");
        // the movie keeps the emergency text's room of the plain size, so a larger text breaks out of the band: ours stays in it
        if (name.StartsWith("emergency-text")) off = [off[0], off[1], off[2], Math.Max(0, off[3])];
        // the movie's notes keep the plain size's width and height too
        if (name.StartsWith("note-") && name.Contains("-text")) off = [off[0], off[1], Math.Min(0, off[2]), Math.Min(0, off[3])];
        // the side talk grows upwards with a longer text; the movie's balloon keeps the height of the plain size
        if (name.StartsWith("side-talk-long-text")) off = [off[0], Math.Max(0, off[1]), off[2], off[3]];
        // almost gone, and faded twice by the movie's view (see EdgesOnly): what is left of it is too faint to have an edge
        if (name == "side-talk-190" && apart == 0) off = [0, 0, 0, 0];
        if (a.HasArea() && b.HasArea() && off.Any(o => Math.Abs(o) > 1)) Fail($"{name}: an edge stands off");
        if (a.HasArea() != b.HasArea()) Fail($"{name}: drawn {a.Size} and {b.Size}");
        if (Arg("--out") is not { } dir) return;
        var room = a.HasArea() ? b.HasArea() ? a.Merge(b) : a : b;
        if (!room.HasArea()) return;
        room = room.Grow(12).Intersection(new Rect2I(Vector2I.Zero, size));
        using var diff = Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgb8, d);
        using var sheet = Image.CreateEmpty(room.Size.X, room.Size.Y * 3 + 8, false, Image.Format.Rgb8);
        sheet.Fill(Colors.Magenta);
        sheet.BlitRect(movie, room, Vector2I.Zero);
        sheet.BlitRect(ours, room, new Vector2I(0, room.Size.Y + 4));
        sheet.BlitRect(diff, room, new Vector2I(0, room.Size.Y * 2 + 8));
        sheet.SavePng($"{dir}/{name}.png");
    }

    const string Short = "The skill is not ready yet.", Marked = "You got <font color=\"#ffe787\">Fire Wave</font> from the chest.";
    const string Long = "This is a much longer line that a server or a quest may well send, with so many words in it that one row of the clip cannot hold them all.";

    static Action<int> Once(Action what) => f => { if (f == 0) what(); };

    /// <summary>What the last case said is not kept, as at a change of the field.</summary>
    void EmptyLines()
    {
        hud.SystemText.ForgetParked();
        var slot = hud.GetType().GetField("systemText", Private);
        var make = hud.GetType().GetMethod("NewSystemText", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make));
    }

    async Task Lines(string how, bool all)
    {
        var part = new Part("lines", "systemText", "ShowSystemText", () => hud.SystemText.PartHost != null, () => { hud.SystemText.Process(); hud.SystemText.Native?.Step(); }, () => EmptyLines());
        Task One(string name, int type, string text, params int[] at) =>
            Case(part, name + how, Once(() => { if (type == SystemTextController.AiWarning) hud.SystemText.ShowTimedMessage(text, type, 5000); else hud.SystemText.ShowMessage(text, type, 0); }), at);
        Task Row(string name, int type, int every, params int[] at) =>
            Case(part, name + how, f => { if (f % every == 0 && f < every * 3) hud.SystemText.ShowMessage($"{Short} {f / every + 1}", type, 0); }, at);
        await One("warning", SystemTextController.Warning, Short, all ? new[] { 1, 5, 10, 30, 55 } : new[] { 30 });
        await One("news", SystemTextController.Info, Marked, all ? new[] { 1, 5, 9, 14, 20, 30, 50, 100, 170, 176 } : new[] { 100 });
        await One("field", SystemTextController.FieldName, "Tria", all ? new[] { 1, 6, 14, 24, 40, 60, 100, 140, 148 } : new[] { 100 });
        await One("emergency", SystemTextController.Emergency, Short, all ? new[] { 1, 6, 12, 18, 40, 300, 545, 555 } : new[] { 300 });
        await One("interact", SystemTextController.Interact, Short, all ? new[] { 2, 10, 18, 30, 45, 70, 100, 170, 181, 200 } : new[] { 100 });
        await One("warning2", SystemTextController.Warning2, Marked, all ? new[] { 2, 8, 15, 30, 60, 110 } : new[] { 60 });
        await One("warning-long", SystemTextController.Warning, Long, 30);
        await One("gm-long", SystemTextController.Gm, Long, 50);
        if (!all) return;
        await One("news2", SystemTextController.Info2, Short, 2, 8, 15, 30, 60, 110);
        await One("letter", SystemTextController.Letter, Short, 5, 20, 40, 75, 110, 150, 225);
        await One("letter-long", SystemTextController.Letter, Long, 110);
        await One("letter-word", SystemTextController.Letter, "Mail", 110);
        await One("quest", SystemTextController.Quest, Marked, 5, 15, 40, 70, 90);
        await One("gm", SystemTextController.Gm, Short, 5, 20, 60, 100, 115);
        await One("ai", SystemTextController.AiWarning, Short, 5, 12, 40, 100);
        await One("guild", SystemTextController.GuildMegaphone, Short, 5, 12, 40, 75, 100);
        await One("news-long", SystemTextController.Info, Long, 100);
        await One("emergency-long", SystemTextController.Emergency, Long, 300);
        await One("interact-long", SystemTextController.Interact, Long, 100);
        await One("ai-long", SystemTextController.AiWarning, Long, 40);
        await Row("warnings", SystemTextController.Warning, 7, 12, 50, 56, 100, 110);
        await Row("quests", SystemTextController.Quest, 7, 12, 30, 50, 60, 90);
        await Row("guilds", SystemTextController.GuildMegaphone, 7, 12, 70, 75, 80);
    }

    async Task Announcements(string how, bool all)
    {
        var part = new Part("announcement", "topLayer", "ShowTopLayer", () => hud.TopLayer.PartHost != null, () => hud.TopLayer.Native?.Step(), () => hud.TopLayer.Hide(), Late: true);
        void Said(string text)
        {
            hud.TopLayer.ShowMessage(text, 1500);
            Own(part);
        }
        await Case(part, "announcement" + how, Once(() => Said(Short)), all ? new[] { 1, 10, 20, 40, 95, 110, 121 } : new[] { 40 });
        if (!all) return;
        await Case(part, "announcement-marked", Once(() => Said(Marked)), 40);
        await Case(part, "announcement-again", f => { if (f is 0 or 50) Said(f == 0 ? Short : "Another one."); }, 40, 55, 90);
    }

    async Task Ticker(string how, bool all)
    {
        var part = new Part("ticker", "communityPopup", "ShowCommunityPopup", () => hud.CommunityPopup.PartHost != null,
            () => { hud.CommunityPopup.Tick(Frame / 1000); hud.CommunityPopup.Native?.Step(); }, () => { while (hud.CommunityPopup.IsOpen) { seconds += CommunityPopupController.LineSeconds + 1; hud.CommunityPopup.Tick(0); } }, Late: true);
        Action<int> Said(string text) => Once(() => { hud.CommunityPopup.Show(text, ""); Own(part); });
        hud.SetProcess(false);      // it scrolls the line by the time of the real frames
        await Case(part, "ticker" + how, Said(Short), all ? new[] { 1, 40, 70, 95, 120, 330, 500 } : new[] { 330 });
        if (all) await Case(part, "ticker-long", Said(Marked + Long), 330, 700);
        hud.SetProcess(true);
    }

    /// <summary>The picture of an npc of the game's data, for a sender and for a boss.</summary>
    static string Face(HudScene hud)
    {
        var npcs = Ms2Godot.World.FieldContents.Npcs(((UiAssets)Get(hud, "assets")).Packs);
        for (int id = 11000001; id < 11001000; id++) if (npcs.Find(id)?.Portrait is { Length: > 0 } picture) return picture;
        return "";
    }

    async Task Notes(string how, bool all)
    {
        var c = (WhisperNotifyController)Get(hud, "whisperNotify");
        c.Ticks = () => (long)tick;
        var slot = hud.GetType().GetField("whisperNotifyMovie", Private);
        var make = hud.GetType().GetMethod("NewWhisperNotify", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("notes", "whisperNotifyMovie", "ShowWhisperNotify", () => c.PartHost != null, () => c.Native?.Step(),
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        string face = Face(hud);
        if (face == "") Fail("notes: no npc has a picture");
        long sender = 1000;
        Action<int> Whisper(string text) => Once(() => c.AddWhisper(++sender, text, face));
        Action<int> Boss(string text) => Once(() => c.AddSystemWhisper("boss", face, text));
        int[] life = [2, 6, 10, 14, 17, 25, 60, 183, 186], one = [60];
        await Case(part, "note-whisper" + how, Whisper(Short), all ? life : one);
        await Case(part, "note-boss" + how, Boss(Marked), all ? life : one);
        await Case(part, "note-boss-long" + how, Boss(Long), 60);
        if (!all) return;
        await Case(part, "note-whisper-long", Whisper(Marked + " " + Long), 60);
        await Case(part, "note-whisper-word", Whisper("Hi"), 60);
        var items = c.Model.Tables.Items;
        int gift = items.Ids().First(id => items.Get(id) is { SlotMax: > 1, IconPath.Length: > 0 });
        await Case(part, "note-gift", Once(() => c.OnGift("Sender", gift, 3, 5)), life);
        await Case(part, "note-three", f =>
        {
            if (f == 0) Whisper(Short)(0);
            if (f == 30) Boss(Short)(0);
            if (f == 60) Whisper("Hi")(0);
            if (f == 90) Boss(Marked)(0);
        }, 58, 88, 120);
    }

    async Task Rewards(string how, bool all)
    {
        var c = (RewardNotifyController)hud.GetType().GetMethod("EnsureRewardNotify", Private).Invoke(hud, null);
        c.TickMs = () => (uint)tick;
        var slot = hud.GetType().GetField("rewardNotifyMovie", Private);
        var make = hud.GetType().GetMethod("NewRewardNotify", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("rewards", "rewardNotifyMovie", "ShowRewardNotify", () => c.PartHost != null, () => { c.Update(); c.Native?.Step(); },
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        var items = c.Model.Tables.Items;
        string icon = items.Get(items.Ids().First(id => items.Get(id) is { IconPath.Length: > 0 })).IconPath, face = Face(hud);
        int[] life = [2, 8, 14, 22, 32, 45, 60, 80, 99, 104, 110, 116], one = [60];
        Task Toast(string name, Action what, int[] at) => Case(part, "toast-" + name + how, Once(what), at);
        await Toast("item", () => c.ShowItem(20000001, 5, 0xffff00, "Blade", icon, true), all ? life : one);
        await Toast("achieve", () => c.ShowAchieve("Won the first of many fights", icon, 1), all ? life : one);
        await Toast("fish", () => c.ShowFishingSuccess(1, "Carp", icon, 33, 1, 2), all ? life : one);
        await Toast("stamp", () => c.ShowStamp("The first stamp", 1, "pinkbean"), all ? life : one);
        await Toast("level", c.ShowSkillLevelUp, all ? [2, 8, 14, 22, 32, 45, 60, 80, 120, 300, 588, 596] : one);
        await Toast("item-long", () => c.ShowIconNotice(icon, Long, 1), one);
        if (!all) return;
        await Toast("exp", () => c.ShowExp(12345, 0), life);
        await Toast("money", () => c.ShowMoney(100, 5), one);
        foreach (int grade in new[] { 1, 2, 3, 4, 6 }) await Toast("grade" + grade, () => c.ShowItem(20000001, grade, 0xffffff, "Blade", icon, false), one);
        await Toast("achieve-great", () => c.ShowAchieve("Won", face, 9), one);
        await Toast("learn", () => c.ShowLearnSkill("Slash", false, icon), life);
        await Toast("learn-passive", () => c.ShowLearnSkill("Slash", true, icon), life);
        await Toast("message", () => c.AppendReward(c.Host.Obj(("type", NativeRewardNotify.SkillMessage), ("msg", Marked), ("skillType", 1000), ("skillIconPath", icon))), [2, 14, 32, 60, 90, 99, 110, 125, 200]);
        await Toast("merat", () => c.ShowMeratNotice(5), life);
        await Toast("merat-red", () => c.ShowMeratRedNotice(5), life);
        await Toast("fish-big", () => c.ShowFishingSuccess(1, "Carp", icon, 133, 3, 3), life);
        await Toast("fish-none", () => c.ShowFishingSuccess(1, "Carp", icon, 3, 1, 0), one);
        await Toast("fish-fail", () => c.ShowFishingFail(1, "Carp", icon, 33, 1), life);
        foreach (string tag in new[] { "", "halloween", "zakum", "rabbitmoon", "other" }) await Toast("stamp-" + tag, () => c.ShowStamp("A stamp", 0, tag), [30, 60]);
        await Toast("box", () => c.ShowBoxOpen("Coupon", icon), [2, 10, 20, 40, 57, 75, 90, 120, 160, 172]);
        await Case(part, "toast-two", f => { if (f == 0) { c.ShowMoney(100, 5); c.ShowStamp("A stamp", 0, ""); } }, 60, 118, 122, 150, 200);
    }

    async Task All(string how, bool all)
    {
        await Lines(how, all);
        await Announcements(how, all);
        await Ticker(how, all);
        await Notes(how, all);
        await Rewards(how, all);
        await SideTalk(how, all);
        await ChapterPage(how, all);
        await Guides(how, all);
    }

    async Task Run()
    {
        hud.SystemText.TickMs = hud.TopLayer.TickMs = hud.CommunityPopup.TickMs = () => (uint)tick;
        hud.CommunityPopup.ServerTime = () => seconds;
        var ground = new CanvasLayer { Layer = 9 };
        AddChild(ground);
        ground.AddChild(new ColorRect { Color = Back, Size = new Vector2(8000, 5000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory, font = Settings.ReadableFont;
        (int text, int scale) = (Settings.TextSize, Settings.UiScale);
        void Scale(int percent) { Settings.UiScale = percent; UiScale.SetExtraScale(percent); }

        await All("", true);
        foreach (int percent in new[] { 150, 200 }) { Settings.TextSize = percent; await All("-text" + percent, false); }
        Settings.TextSize = text;
        Settings.ReadableFont = !font;
        await All("-font", false);
        Settings.ReadableFont = font;
        Scale(150);
        await Frames(10);
        await All("-scale150", false);
        Scale(scale);
        foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(2400, 1080), new Vector2I(3840, 2160) })
        {
            GetWindow().Size = size;
            await Frames(10);
            if (GetWindow().Size != size) Fail($"the window is {GetWindow().Size}, not {size}");
            await All($"-window{size.X}x{size.Y}", false);
        }
        Settings.OriginalInventory = original;
    }
}
