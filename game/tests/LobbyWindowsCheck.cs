using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Create;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/lobby_windows.tscn, with --options-file and a user folder of its own; args as
/// <see cref="WindowDriver"/>, and --phone, --part list|notice|job|film|create, several with a comma): the windows before the game without a server, as
/// the desktop's, the phone's or the original ones: they open, take real presses, change their form while they are open, rest, and leave
/// nothing behind.</summary>
public partial class LobbyWindowsCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new LobbyWindowsDriver { Name = "LobbyWindowsDriver" }, "1280x720");
}

public partial class LobbyWindowsDriver : WindowDriver
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    static readonly bool phone = OS.GetCmdlineUserArgs().Contains("--phone");

    protected override string Title => "lobby windows";
    protected override bool Fingers => phone;
    protected override string Scene => "res://ui/charselect.tscn";

    static bool Wants(string part) => Arg("--part") is not { } parts || parts.Split(',').Contains(part);

    // ---- the scenes and their windows

    /// <summary>What the scenes ask of the game's flow, which is not here: how often each way on was taken.</summary>
    int toCreation, toList;
    void Asked(string movie, string method, object[] args) { if (method == Ui.Contracts.UICharacterListDialogContract.ToHost.OnCreatePC) toCreation++; }
    void Left() => toList++;
    public override void _EnterTree() { UiBridge.ToHost += Asked; CharacterCreateScene.Cancelled += Left; }
    public override void _ExitTree() { UiBridge.ToHost -= Asked; CharacterCreateScene.Cancelled -= Left; }

    Node Now => GetTree().CurrentScene;
    CharacterListScene List => Now as CharacterListScene;
    CharacterCreateScene Create => Now as CharacterCreateScene;
    T Of<T>(string field) where T : class => Now?.GetType().GetField(field, Private)?.GetValue(Now) as T;
    void Do(string method, params object[] args) => Now.GetType().GetMethod(method, Private | BindingFlags.Public)!.Invoke(Now, args);

    static bool Stands(MovieDialog m) => IsInstanceValid(m) && MovieDialog.IsViewShown(m);
    static PhonePageCanvas Canvas(MovieDialog m) => m?.View?.Native as PhonePageCanvas;
    static PhoneWindow Page(MovieDialog m) => Canvas(m)?.Page;

    protected override async Task Enter(Node before)
    {
        Check(await Until(() => Now is CharacterListScene && Now != before && Stands(Of<MovieDialog>("dialog")), 60), "the character list stands");
        await Seconds(1.5);
    }

    /// <summary>The window has the form that is chosen, and is drawn without a picture missing.</summary>
    void Form(string what, MovieDialog m)
    {
        bool own = m?.View?.Native != null;
        Check(own == !Settings.OriginalInventory && Canvas(m) != null == (own && phone), $"{what}: the window is the chosen one, not {m?.View?.Native?.GetType().Name ?? "the movie"}");
        if (Canvas(m) is { } c) foreach (var name in c.Set.Art.Missing) Check(false, $"{what}: no picture for {name}");
    }

    /// <summary>
    /// What the measure of the pages in columns asks and these do not have: they have a ground over the whole screen, areas over each
    /// other, and lists that stand in a panel's own edge. The picture of an item covers its cell and the sign on it, and the last row of
    /// the colors shows by half that there are more.
    /// </summary>
    protected override bool Accepted(string fault) => Other.IsMatch(fault);

    static readonly System.Text.RegularExpressions.Regex Other = new(string.Join('|',
        "/ (area|ground|picture): ",
        @"looks / item \d+: its (fill|picture gear) is drawn at ",
        @"looks / color \d+: (cut by its list|its picture fill is not drawn)",
        "create.*: (looks|options) / .* from its area's edge",
        "create.*: change / film: its fill is drawn at ",
        "create.*: panel / (head: gaps |guide .*: margins )",
        // the ring of the chosen gender's button over the list
        @"create.*: looks / list: something of it shows at \(\d+, 17\d\), outside ",
        // the words' outline
        @"film.*: caption / caption 0: "".*"" is drawn at ",
        "film.*: (window: nothing to measure|film / close: margins )"));

    /// <summary>What is asked of them in place of the columns: every press stands inside the safe screen and none over another.</summary>
    void Presses(string name, PhoneWindow page)
    {
        var m = page.Kit.M;
        var all = new List<(PhoneArea Area, PhonePart Part, PhoneRect Box)>();
        foreach (var a in page.Areas.Where(a => !a.Hidden))
            foreach (var p in a.Parts.Where(p => p.Clicks || p.Kind is PhoneKind.Button or PhoneKind.Tab))
            {
                var box = p.Box;
                if (a.List is { } l && l.Parts.Contains(p)) continue;
                Check(box.X >= m.SafeLeft && box.Right <= m.SafeRight && box.Y >= m.SafeTop && box.Bottom <= m.SafeBottom, $"{name}: {p.Name} stands inside the safe screen ({box})");
                Check(Math.Min(box.W, box.H) >= m.Tap, $"{name}: {p.Name} is large enough for a finger ({box.W} x {box.H}, {m.Tap})");
                foreach (var (_, q, other) in all) Check(box.X >= other.Right || other.X >= box.Right || box.Y >= other.Bottom || other.Y >= box.Bottom, $"{name}: {p.Name} and {q.Name} stand apart");
                all.Add((a, p, box));
            }
        Check(all.Count > 0, $"{name}: something can be pressed");
    }

    async Task See(string name, MovieDialog m)
    {
        if (Canvas(m) is { } c)
        {
            await Look(name, c.Page, c.Set);
            Presses(name, c.Page);
        }
        else { await Away(); await Seconds(0.3); await Shot(name); }
    }

    /// <summary>Presses a place by its name on the page, or by its box in the window.</summary>
    async Task Hit(MovieDialog m, string part, double x, double y, double wide, double high)
    {
        if (Page(m) is { } page) await Tap(page, page.Areas.First(a => !a.Hidden && a.Find(part) != null), part);
        else await Click(At(m, (x, y, wide, high)));
    }

    /// <summary>"Original windows" on and off again with the window open.</summary>
    async Task Changes(string what, string changed, Func<MovieDialog> window, Func<bool> filled = null)
    {
        bool was = Settings.OriginalInventory;
        foreach (bool original in new[] { !was, was })
        {
            Settings.OriginalInventory = original;
            Do(changed);
            await Seconds(original ? 3 : 0.8);       // the movie flies in
            Check(Stands(window()), $"{what}: it stands after the change");
            Form(what + " changed", window());
            Check(filled?.Invoke() != false, $"{what}: it is filled after the change");
            await See(what + (original ? "-original" : "-own"), window());
        }
    }

    /// <summary>The engine's window does nothing while nothing changes.</summary>
    async Task AtRest(MovieDialog m)
    {
        if (m.View.Native is not Node canvas) return;
        var window = typeof(NativeWindowCanvas).GetField("drawn", Private)?.GetValue(canvas as NativeWindowCanvas) as IDrawn;
        await Rests(canvas, () => Page(m)?.Dirty ?? window!.Dirty);
    }

    protected override async Task Walk()
    {
        if (phone) await Pictures();
        if (Wants("list")) await TheList();
        if (Wants("notice")) await TheNotice();
        if (Wants("job")) await TheJobs();
        if (Wants("film")) await TheFilm();
        if (Wants("create")) await TheCreation();
    }

    protected override async Task Looks()
    {
        await See("list", Of<MovieDialog>("dialog"));
    }

    // ---- the list

    async Task TheList()
    {
        MovieDialog Window() => Of<MovieDialog>("dialog");
        Form("list", Window());
        await See("list", Window());
        await Changes("list", "DrawingChanged", Window);
        await AtRest(Window());
    }

    // ---- the notice at the list

    async Task TheNotice()
    {
        MovieDialog Window() => Of<MovieDialog>("loginNotice");
        void Open() { Do("OpenLoginNotice", false); }
        void Close() => (Window()?.Host.Controller as LoginNoticeController)?.Close();
        await Cost(Open, Close);
        await LeavesNothing("notice", () => { if (Window() == null) Open(); return Window().Host.Controller; }, Close);
        Open();
        await Seconds(0.8);
        Form("notice", Window());
        await See("notice", Window());
        await Changes("notice", "DrawingChanged", Window);
        await AtRest(Window());
        await Hit(Window(), "close", LoginNoticeWindow.CloseX, LoginNoticeWindow.CloseY, LoginNoticeWindow.CloseSize, LoginNoticeWindow.CloseSize);
        Check(await Until(() => Window() == null), "notice: its cross closes it");
        Check(Now is CharacterListScene, "notice: the list is there after it");
        Open();
        await Seconds(0.8);
        await Press(Key.Escape);
        Check(await Until(() => Window() == null), "notice: Escape closes it");
        Open();
        await Seconds(0.8);
        int asked = toCreation;
        await Hit(Window(), "create", LoginNoticeWindow.CreateX, LoginNoticeWindow.CreateY, LoginNoticeWindow.CreateWidth, LoginNoticeWindow.CreateHeight);
        Check(await Until(() => toCreation == asked + 1 && Window() == null), "notice: its button leads to the creation");
    }

    // ---- the job page

    async Task ToJobs()
    {
        var before = Now;
        CharacterCreateScene.Enter(GetTree());
        Check(await Until(() => Now is CharacterCreateScene && Now != before && Stands(Of<MovieDialog>("selectDialog")), 30), "the job page stands");
        await Seconds(2);
    }

    async Task TheJobs()
    {
        await ToJobs();
        MovieDialog Window() => Of<MovieDialog>("selectDialog");
        CharacterCreateSelectController Jobs() => (CharacterCreateSelectController)Window().Host.Controller;
        Form("jobs", Window());
        await See("jobs", Window());
        // the same places, asked of a window of its own
        (double X, double Y, double W, double H) Place(JobChoiceSpot spot, int index = 0)
        {
            var w = new JobChoiceWindow(new JobChoiceView());
            w.View.Fill(Jobs().Jobs, 0);
            if (Jobs().Native is { } v) w.View.SetStage(v.Stage.Width, v.Stage.Height);
            var (x, y) = spot switch { JobChoiceSpot.Job => w.TabAt(index), JobChoiceSpot.Back => w.BackAt, _ => (w.Corner.X + JobChoiceWindow.CreateX, w.Corner.Y + JobChoiceWindow.CreateY) };
            return spot switch { JobChoiceSpot.Job => (x, y, JobChoiceWindow.TabWidth, JobChoiceWindow.TabHeight), JobChoiceSpot.Back => (x, y, 75, 75), _ => (x, y, JobChoiceWindow.CreateWidth, JobChoiceWindow.CreateHeight) };
        }
        Task Press1(string part, JobChoiceSpot spot, int index = 0) { var (x, y, w, h) = Place(spot, index); return Hit(Window(), part, x, y, w, h); }
        for (int i = 0; i < Jobs().Jobs.Count; i++)
        {
            var job = Jobs().Jobs[i];
            int before = Jobs().ShownJob;
            await Press1("job " + job.JobCode, JobChoiceSpot.Job, i);
            await Seconds(0.6);
            Check(Jobs().ShownJob == (job.Enabled ? job.JobCode : before), $"jobs: a press shows job {job.JobCode} ({Jobs().ShownJob})");
            if (i is 1 or 6 or 9) await See("job-" + job.JobCode, Window());
        }
        VideoPlayerNode Player() => Window().FindChildren("*", "", true, false).OfType<VideoPlayerNode>().FirstOrDefault();     // perf-ok: in a check
        Check(await Until(() => Player() is { HasFrame: true }, 10), $"jobs: the film plays ({Player()?.LastWarning})");
        await Away();
        await Seconds(0.6);
        await AtRest(Window());
        int shown = Jobs().ShownJob;
        await Changes("jobs", "OpenSelectAgain", Window);
        Check(Jobs().ShownJob == shown, "jobs: the same job is shown after the change");
        int left = toList;
        await Press1("back", JobChoiceSpot.Back);
        Check(await Until(() => toList == left + 1), "jobs: back leads to the list");
        await ToJobs();
        await Press(Key.Escape);
        Check(await Until(() => toList == left + 2), "jobs: Escape leads to the list");
        await ToJobs();
        await Press1("create", JobChoiceSpot.Create);
        Check(await Until(() => CharacterCreateScene.OnCreatePage, 30), "jobs: its button leads to the look page");
    }

    // ---- the film of the creation

    /// <summary>The creation page of the first job, from wherever the check is.</summary>
    async Task ToCreation()
    {
        if (CharacterCreateScene.OnCreatePage) return;
        var before = Now;
        CharacterCreateScene.Enter(GetTree());
        Check(await Until(() => Now is CharacterCreateScene && Now != before && Stands(Of<MovieDialog>("selectDialog")), 30), "the job page stands");
        await Seconds(2);
        CharacterCreateScene.PickJobScripted();
        Check(await Until(() => CharacterCreateScene.OnCreatePage, 30), "the look page stands");
        await Seconds(2);
    }

    async Task TheFilm()
    {
        await ToCreation();
        MovieDialog Window() => Of<MovieDialog>("guideMovieDialog");
        if (Window() != null) { CharacterCreateScene.EscapeGuideScripted(); await Until(() => Window() == null); }
        void Open() => CharacterCreateScene.ClickGuideScripted();
        void Close() => (Window()?.Host.Controller as GuideMovieDialogController)?.Close();
        await Cost(Open, Close, 4);
        await LeavesNothing("film", () => { Open(); return Window().Host.Controller; }, Close);
        Open();
        await Seconds(2);
        Form("film", Window());
        VideoPlayerNode Player() => Window().FindChildren("*", "", true, false).OfType<VideoPlayerNode>().FirstOrDefault();     // perf-ok: in a check
        Check(await Until(() => Player() is { HasFrame: true }, 10), $"film: it plays ({Player()?.LastWarning})");
        var words = new HashSet<string>();
        for (int i = 0; i < 80; i++) { await Seconds(0.1); if (Player()?.Subtitle is { Length: > 0 } s) words.Add(s); }
        GD.Print($"   film {Player()?.MovieName}: words {string.Join(", ", words.DefaultIfEmpty("none"))}");
        await Caption("own");
        await See("film", Window());
        bool own = Settings.OriginalInventory;
        Settings.OriginalInventory = !own;
        Do("OpenGuideAgain");
        await Seconds(3);
        await Caption("original");
        Settings.OriginalInventory = own;
        Do("OpenGuideAgain");
        await Changes("film", "OpenGuideAgain", Window);
        await Hit(Window(), "close", FilmClose().X, FilmClose().Y, GuideMovieWindow.CloseWidth, GuideMovieWindow.CloseHeight);
        Check(await Until(() => Window() == null), "film: its cross closes it");
        Open();
        await Seconds(1);
        await Press(Key.Escape);
        Check(await Until(() => Window() == null), "film: Escape closes it");
        Check(CharacterCreateScene.OnCreatePage, "film: the look page takes the input again");

        // a caption of the film stands on it, in the words of the text table
        async Task Caption(string form)
        {
            Check(await Until(() => Player() is { Subtitle.Length: > 0 }, 25), $"film: a caption comes ({form})");
            await Frames(3);
            var view = (Window()?.Host.Controller as GuideMovieDialogController)?.Native;
            Check(view == null || view.Caption == Player()?.Subtitle, $"film: the window has the caption of the film ({view?.Caption}, {Player()?.Subtitle})");
            GD.Print($"   film: caption {Player()?.Subtitle}");
            await Shot($"film-caption-{form}");
        }

        (double X, double Y) FilmClose()
        {
            if ((Window().Host.Controller as GuideMovieDialogController)?.Native is not { } v || Page(Window()) != null) return (GuideMovieWindow.CloseX, GuideMovieWindow.CloseY);
            var w = new GuideMovieWindow(new GuideMovieView());
            w.View.SetStage(v.Stage.Width, v.Stage.Height);
            return (w.Corner.X + GuideMovieWindow.CloseX, w.Corner.Y + GuideMovieWindow.CloseY);
        }
    }

    // ---- the look page

    /// <summary>The phone's own keyboard: only a tap on the name's field opens it, and the field stays above it.</summary>
    async Task NameKeyboard()
    {
        SystemKeyboard.Test(this, GetTree().Root.GetVisibleRect().Size.Y * 0.45f);
        await Seconds(0.6);
        var field = As3View.FocusedInputField(out var view);
        if (field == null) { Check(false, "create: the name's field has the cursor"); return; }
        Rect2 Place() => view.FieldScreenRect(field);
        Check(SystemKeyboard.Height <= 0, "create: no keyboard before a tap");
        await Finger(Place().GetCenter());
        Check(await Until(() => SystemKeyboard.Height > 0, 3), "create: a tap on the field opens the keyboard");
        await Seconds(0.8);
        await Shot("create-name-keyboard");
        var screen = GetTree().Root.GetVisibleRect().Size;
        double end = (GetTree().Root.GlobalCanvasTransform * Place()).End.Y;
        Check(end <= screen.Y - SystemKeyboard.Height, $"create: the field ends at {end}, the keyboard begins at {screen.Y - SystemKeyboard.Height}");
        SystemKeyboard.CloseByPlayer();
        await Seconds(0.6);
    }

    /// <summary>The movie's panel came in with its list; the engine's window draws from the controller.</summary>
    bool CreateFilled()
    {
        var c = (CharacterCreateController)Of<MovieDialog>("createDialog").Host.Controller;
        if (c.Native != null) return true;
        var h = c.Host;
        return h.Get(h.Entity, "m_content") is { } panel && Convert.ToDouble(h.Get(panel, "alpha")) > 0.99
            && h.Get(panel, "m_page") is { } page && h.Invoke(page, "getCurrentContent") != null;
    }

    /// <summary>A finger's own events: the keyboard listens to them, a box takes the mouse's.</summary>
    async Task Finger(Vector2 at)
    {
        var p = GetViewport().GetFinalTransform() * at;
        Input.ParseInputEvent(new InputEventScreenTouch { Position = p, Pressed = true });
        await Seconds(0.1);
        Input.ParseInputEvent(new InputEventScreenTouch { Position = p, Pressed = false });
        await Seconds(0.15);
        await Frames(6);
    }

    async Task TheCreation()
    {
        await ToCreation();
        if (Of<MovieDialog>("guideMovieDialog") != null) { CharacterCreateScene.EscapeGuideScripted(); await Seconds(0.8); }
        MovieDialog Window() => Of<MovieDialog>("createDialog");
        CharacterCreateController C() => (CharacterCreateController)Window().Host.Controller;
        CreateView V() => C().Native;
        Form("create", Window());
        await See("create", Window());
        if (V() == null) return;

        async Task Press1(string part, CreateSpot spot, int index = 0)
        {
            if (Page(Window()) is { } page)
            {
                var area = page.Areas.FirstOrDefault(a => !a.Hidden && a.Find(part) != null);
                Check(area != null, "create: the page has " + part);
                if (area != null) await Tap(page, area, part);
            }
            else if ((Window().View.Native as CreateCanvas)?.PointOf(spot, index) is { } at) await Click(at);
            else Check(false, $"create: the window has {spot} {index}");
            await Seconds(0.4);
        }
        VideoPlayerNode Player() => Window().FindChildren("*", "", true, false).OfType<VideoPlayerNode>().FirstOrDefault();     // perf-ok: in a check

        for (int sex = 0; sex < 2; sex++)
        {
            await Press1(sex == 0 ? "male" : "female", sex == 0 ? CreateSpot.Male : CreateSpot.Female);
            await Seconds(0.6);
            Check(V().Gender == sex && C().Look.Gender == sex, $"create: the press makes gender {sex}");
            for (int c = 0; c < CreateView.Categories; c++)
            {
                if (V().Category != c) await Press1("category " + c, CreateSpot.Category, c);
                Check(V().Category == c && C().Category == c, $"create: category {c} opens");
                int items = V().Items.Count, colors = V().Colors.Count;
                GD.Print($"   create: gender {sex} category {c}: {items} items, {colors} colours, tags {string.Join(' ', V().Items.Select(i => i.SaleTag).Distinct())}");
                Check(items <= 15 && colors <= 20 && V().Items.All(i => i.SaleTag == 0), $"create: category {c} fits its body");
                if (c == CreateView.Skin) Check(colors > 0, "create: the skin has colours");
                else   // one garment over both leaves the trousers' slot empty
                    Check(items > 0 && (V().Chosen >= 0 || c == 5 && V().Line(c).Id == 0 && V().Line(4).Id != 0), $"create: category {c} has a chosen item");
                if (items > 1)
                {
                    int next = V().Chosen == 1 ? 0 : 1, id = V().Items[next].Id;
                    await Press1("item " + next, CreateSpot.Item, next);
                    Check(V().Chosen == next && C().Look.Items.Values.Contains(id), $"create: a press puts item {next} of category {c} on");
                }
                if (V().Colors.Count > 1)
                {
                    int next = V().ChosenColor == 1 ? 0 : 1;
                    await Press1("color " + next, CreateSpot.Color, next);
                    Check(V().ChosenColor == next, $"create: a press takes colour {next} of category {c}");
                }
                if (sex == 1) await See("create-" + c, Window());
            }
        }

        // what can be changed at an item: the first with places, and the first with a slider
        foreach (var (what, wanted) in new (string, Func<CreateView, bool>)[] { ("places", v => v.Custom is { Positions.Count: > 0 }), ("sliders", v => v.Sliders > 0) })
        {
            bool found = false;
            for (int c = 0; c < CreateView.Skin && !found; c++)
            {
                if (V().Category != c) await Press1("category " + c, CreateSpot.Category, c);
                for (int i = 0; i < V().Items.Count && !found; i++)
                {
                    if (!V().Items[i].Editable) continue;
                    if (V().Chosen != i) await Press1("item " + i, CreateSpot.Item, i);
                    found = wanted(V());
                }
            }
            Check(found, $"create: an item with {what}");
            if (!found) continue;
            Check(await Until(() => Player() is { HasFrame: true }, 10), $"create: the film of the item plays ({Player()?.LastWarning})");
            await See("create-" + what, Window());
            if (what == "places")
            {
                int next = V().Custom.Picked == 1 ? 0 : 1;
                await Press1("place " + next, CreateSpot.Position, next);
                Check(V().Custom.Picked == next, "create: a press takes a place");
            }
            else
            {
                double before = V().ShareOf(0);
                V().Slide(0, before > 0.5 ? 0.1 : 0.9);
                await Seconds(0.3);
                Check(Math.Abs(V().ShareOf(0) - before) > 0.2, "create: the slider moves the size");
                await See("create-slid", Window());
            }
        }

        var worn = C().Look.Items.Values.ToList();
        int open = C().Category;
        await Changes("create", "OpenCreateAgain", Window, CreateFilled);
        Check(C().Category == open && worn.SequenceEqual(C().Look.Items.Values), "create: the same character and category after the change");
        await Away();
        await Press1("category 4", CreateSpot.Category, 4);     // no film there
        await Seconds(0.6);
        await AtRest(Window());

        await Press1("random", CreateSpot.Random);
        Check(!worn.SequenceEqual(C().Look.Items.Values), "create: another character by chance");
        await Press1("create", CreateSpot.Create);
        Check(await Until(() => MessageBoxLayer.Instance?.Shown == true, 5), "create: the button asks for the name");
        await Seconds(0.5);
        await Shot("create-name");
        if (phone) await NameKeyboard();
        await Press(Key.Escape);
        Check(await Until(() => MessageBoxLayer.Instance?.Shown != true, 5) && Window() != null && C().State == 1, "create: Escape closes the name box only");
        CharacterCreateScene.CreateFailed(6, "refused");
        await Seconds(0.4);
        Check(V().Free, "create: the page takes presses after a refusal");
        await Press(Key.Escape);        // the refusal's own box, when it has one
        await Seconds(0.4);
        if (CharacterCreateScene.OnCreatePage && phone) await Press(Key.Escape);        // the phone's back key
        else if (CharacterCreateScene.OnCreatePage) await Press1("back", CreateSpot.Back);
        Check(await Until(() => Now is CharacterCreateScene && Stands(Of<MovieDialog>("selectDialog")), 30), "create: back leads to the jobs");
    }
}
