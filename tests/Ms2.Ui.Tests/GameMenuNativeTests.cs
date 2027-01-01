using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The engine's game menu beside the movie: the same places, the same answers to the same mouse.</summary>
public partial class GameMenuTests
{
    /// <summary>One form of the menu on a stage of 1280x720, with all it sends out in the order it sends it.</summary>
    sealed class MenuForm
    {
        public UiHost H;
        public GameMenuController C;
        public GameMenuHost Own;
        public readonly List<string> Said = new();
        public Player P => H.Player;

        public MenuForm(bool own, bool labels = false, bool rings = true)
        {
            C = new GameMenuController { Table = GameMenuTable.Load(Packs(), FeatureOn), OwnPetInfo = () => (true, 0) };
            var strings = TestStrings();
            var model = NewModel();
            if (labels) model.MenuButtonLabels = () => true;
            Player p;
            if (own) { Own = new GameMenuHost(C, rings); p = Own.Player; }
            else (_, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => strings.TryGetValue(k, out var t) ? t : k;
            H = new UiHost(p, C, model);
            var to = p.External;
            p.External = (name, args) =>
            {
                Said.Add(name == "Tooltip"
                    ? args.Length < 4 ? "tooltip away" : $"tooltip {Tip(args[2])} {Place(args[3])}"
                    : string.Join(" ", args.Select(Convert.ToString)));
                return to(name, args);
            };
            Assert.That(H.Load(), Is.True);
            Run(30);
            Said.Clear();
        }

        string Tip(object data)
        {
            string text = Convert.ToString(H.Get(data, "text"));
            if (text.StartsWith('$')) text = P.Translate(text);
            return text.Replace("\n", "/") + " " + string.Join(",", new[] { "tooltip", "offsetX", "offsetY", "onDelay", "offDelay", "tooltipAlign" }.Select(f => H.Get(data, f) is IConvertible v ? Convert.ToString(v) : "-"));
        }

        string Place(object r) => string.Join(",", new[] { "x", "y", "width", "height" }.Select(f => H.Get(r, f) is IConvertible n ? Convert.ToDouble(n).ToString("0.#") : "-"));

        public void Run(int frames)
        {
            for (int i = 0; i < frames; i++) { P.Tick(); Own?.Advance(1 / 60.0); }
        }

        /// <summary>What was sent since the last question.</summary>
        /// <remarks>The movie also takes a tooltip away that does not show; that is left out.</remarks>
        public string Heard()
        {
            var said = new List<string>();
            foreach (var s in Said)
            {
                bool away = s == "tooltip away";
                if (away && !tip) continue;
                if (s.StartsWith("tooltip")) tip = !away;
                said.Add(s);
            }
            Said.Clear();
            return string.Join(" | ", said);
        }
        bool tip;

        public AsDisplayObject Object(string name) => H.Invoke(H.Child("m_menus"), "getChildByName", name) as AsDisplayObject;
        public RectD Area(string name) => ((AsDisplayObject)H.Child("m_hitArea", H.Child("m_button", Object(name)))).GetBounds(null);
        public (double X, double Y) Middle(string name) => Area(name) is var a ? (a.X + a.W / 2, a.Y + a.H / 2) : default;
        /// <summary>The middle of a row of the open list of a group, the lowest first.</summary>
        public (double X, double Y) Row(string group, int row) => Area(group) is var a ? (a.X + a.W / 2, a.Y - 6 - 51 * row - 25) : default;
        /// <summary>The movie of this version has the red circle.</summary>
        public bool Rings => H.Invoke(H.Child("m_button", Object("charactergroup")), "getChildByName", "m_notifyRedCircle") is AsDisplayObject;
        public string Pos(string group, string row) => H.Invoke(H.Child("m_menus"), "getChildObjectPos", group, row) is AsObject o ? Place(o) : "none";
    }

    static Dictionary<string, string> TestStrings()
    {
        var strs = new Dictionary<string, string>();
        using var xr = System.Xml.XmlReader.Create(new MemoryStream(Packs().Read("Xml", $"string/{GameStrings.Folder(Packs(), "en")}/korflash.xml")));
        while (xr.Read())
            if (xr.NodeType == System.Xml.XmlNodeType.Element && xr.Name == "key" && xr.GetAttribute("id") is { } id && xr.GetAttribute("value") is { } v)
                strs[id] = v.Replace("\\n", "\n");
        return strs;
    }

    /// <summary>What one form does through a day of the menu, a line for each step.</summary>
    static List<string> Day(bool own)
    {
        var f = new MenuForm(own);
        var o = new List<string>();
        void Note(string what) => o.Add($"{what}: {f.Heard()}");
        void To(string what, (double X, double Y) at, int frames = 20) { f.P.MouseMove(at.X, at.Y); f.Run(frames); Note(what); }
        void Down(string what) { f.P.MouseButton(true); f.Run(3); Note(what); }
        void Up(string what) { f.P.MouseButton(false); f.Run(3); Note(what); }
        var e = (AsDisplayObject)f.H.Entity;
        o.Add($"stands at {Math.Round(e.Matrix.Tx)},{Math.Round(e.Matrix.Ty)}");
        var top = f.C.Table.TopItems().Select(i => (f.C.Table.Find(i.Id)?.Name, Group: i.Children.Count > 0)).Where(i => i.Name != null && f.Object(i.Name) != null).ToList();
        foreach (var (name, _) in top)
        {
            var a = f.Area(name);
            o.Add($"{name} at {a.X:0.0},{a.Y:0.0} {a.W:0.0}x{a.H:0.0}");
        }
        (double X, double Y) out_ = (40, 40);
        (double X, double Y) In(double x, double y) => (e.Matrix.Tx + x, e.Matrix.Ty + y);
        foreach (var (name, _) in top.Take(8))
        {
            To("over " + name, f.Middle(name)); Down("down " + name); Up("up " + name);
            To("away", out_);
        }
        o.Add("closed " + f.Pos("charactergroup", "inven"));
        To("group", f.Middle("charactergroup"));
        foreach (var row in new[] { "characterinfo", "skillbook", "inven", "nothing" }) o.Add($"{row} at {f.Pos("charactergroup", row)}");
        To("row 1", f.Row("charactergroup", 1)); Down("down"); Up("up");
        o.Add("then " + f.Pos("charactergroup", "inven"));
        To("away", out_);
        To("group", f.Middle("charactergroup"));
        To("gap", (f.Area("charactergroup") is var g ? g.X + g.W / 2 : 0, g.Y - 1.5));
        o.Add("gap " + (f.Pos("charactergroup", "inven") != "none"));
        To("row 0", f.Row("charactergroup", 0)); Down("down"); To("off it", out_); Up("up outside");
        To("other group", f.Middle("contentsgroup"));
        o.Add($"open {f.Pos("charactergroup", "inven") != "none"}, worldmap at {f.Pos("contentsgroup", "worldmap")}");
        To("away", out_);
        // a press let go on another part is no press of either; the part's tooltip comes under the held button in the movie, after it in ours
        string Lists() => string.Concat(f.C.Table.TopItems().Select(i => (Group: f.C.Table.Find(i.Id)?.Name, Row: i.Children.Select(c => f.C.Table.Find(c.Id)?.Name).FirstOrDefault(n => n != null)))
            .Where(i => i.Row != null && f.Pos(i.Group, i.Row) != "none").Select(i => " " + i.Group));
        void Drag(string what, (double X, double Y) from, (double X, double Y) to)
        {
            To("over " + what, from); Down("down " + what);
            f.P.MouseMove(to.X, to.Y); f.Run(20);
            string held = Lists();
            f.P.MouseButton(false); f.Run(3);
            string shown = string.Join(",", f.Said.Where(s => s.StartsWith("tooltip ") && s != "tooltip away").Distinct());
            f.Said.RemoveAll(s => s.StartsWith("tooltip"));
            Note($"{what} let go on another, which shows {shown}, lists held{held} then{Lists()}");
            To("away", out_);
        }
        To("group", f.Middle("charactergroup"));
        Drag("row 1", f.Row("charactergroup", 1), f.Row("charactergroup", 0));
        Drag(top[0].Name, f.Middle(top[0].Name), f.Middle(top[1].Name));
        Drag("camera", In(38, 169), In(64, 169));
        // a pick shuts the list until the mouse left the button
        To("group", f.Middle("charactergroup")); Down("down"); Up("up");
        var still = f.Middle("charactergroup");
        To("a step on the button, lists" + Lists(), (still.X + 3, still.Y)); o.Add("then" + Lists());
        To("away", out_); To("group again", still); o.Add("then" + Lists()); To("away", out_);
        // or came over another entry
        To("group", still); Down("down"); Up("up"); o.Add("then" + Lists());
        To("another entry", f.Middle(top.First(t => !t.Group).Name)); o.Add("then" + Lists()); To("group again", still); o.Add("then" + Lists()); To("away", out_);
        // the pet goes while the mouse rests on its icon (ours takes the tooltip away at once, the movie with the next move), and while the button is held on it
        IGameMenuView view = own ? f.Own : new GameMenuMovie(f.H);
        view.SetPetInfo(true, 1, 0); f.Run(5);
        To("pet", In(20, 145)); view.SetPetInfo(false, 1, 0); f.Run(20); To("no pet, away", out_);
        view.SetPetInfo(true, 1, 0); f.Run(5);
        To("pet", In(20, 145)); Down("down"); view.SetPetInfo(false, 1, 0); f.Run(20); Up("no pet, up"); To("group", still); o.Add("then" + Lists()); To("away", out_);
        view.SetPetInfo(true, 1, 0); f.Run(5);
        bool Lies() => f.Pos("charactergroup", "inven") != "none";
        foreach (var (what, act) in new (string, Action)[]
        {
            ("wheel", () => f.P.Wheel(1)), ("wheel beside", () => f.P.WheelStage(1)), ("letter", () => { f.P.Key(65, 65, true); f.P.Key(65, 0, false); }),
            ("escape", () => { f.P.Key(27, 0, true); f.P.Key(27, 0, false); }), ("press beside", () => { f.P.MouseMove(300, 300); f.P.MouseButton(true); f.P.MouseButton(false); }),
            ("another window over it", () => f.P.MouseMove(f.Middle("charactergroup").X, f.Middle("charactergroup").Y, covered: true)),
        })
        {
            To("group", f.Middle("charactergroup"));
            bool lay = Lies();
            act(); f.Run(20);
            Note($"{what}, open {lay} then {Lies()}");
            To("away", out_);
        }
        foreach (var (part, x, y) in new[] { ("camera", 38.0, 169.0), ("directory", 64, 169), ("portrait", 88, 100), ("petInfo", 20, 145), ("petAttack", -3, 150) })
        {
            To("over " + part, In(x, y)); Down("down " + part); Up("up " + part); To("away", out_);
        }
        return o;
    }

    /// <summary>The sounds of a press on each part, the locked entries among them.</summary>
    static List<string> Sounds(bool own)
    {
        var f = new MenuForm(own);
        var got = new List<string>();
        var o = new List<string>();
        IGameMenuView v = own ? f.Own : new GameMenuMovie(f.H);
        var e = (AsDisplayObject)f.H.Entity;
        void Press(string what, (double X, double Y) at, (double X, double Y)? by = null)
        {
            if (by is { } b) { f.P.MouseMove(b.X, b.Y); f.Run(20); }
            f.P.MouseMove(at.X, at.Y); f.Run(20);
            got.Clear();
            f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); f.Run(3);
            o.Add($"{what}: {string.Join(",", got)}");
            f.P.MouseMove(40, 40); f.Run(20);
        }
        UiSound.Requested = (name, _) => { if (name != "button_over") got.Add(name); };   // parallel-ok: the one test that calls this is [NonParallelizable]
        try
        {
            const string group = "charactergroup";
            string plain = f.C.Table.TopItems().Where(i => i.Children.Count == 0).Select(i => f.C.Table.Find(i.Id)?.Name).First(n => n != null && f.Object(n) != null);
            foreach (bool on in new[] { true, false })
            {
                v.Button(plain).SetMenuEnable(plain, on); v.Button(group).SetMenuEnable("inven", on); v.Button(group).SetMenuEnable("characterinfo", on); f.Run(5);
                Press($"plain {on}", f.Middle(plain));
                for (int row = 0; row < 3; row++) Press($"row {row} {on}", f.Row(group, row), f.Middle(group));
                v.Button(group).SetMenuEnable(group, on); f.Run(5);
                Press($"group {on}", f.Middle(group));
            }
            foreach (var (part, x, y) in new[] { ("camera", 38.0, 169.0), ("directory", 64, 169), ("portrait", 88, 100), ("petInfo", 20, 145) }) Press(part, (e.Matrix.Tx + x, e.Matrix.Ty + y));
        }
        finally { UiSound.Requested = null; }   // parallel-ok: the one test that calls this is [NonParallelizable]
        return o;
    }

    [Test, GameData, NonParallelizable]   // sets UiSound.Requested, which every fixture's movie loads and button states reach
    public void OurMenuSoundsAsTheMovie()
    {
        var movie = Sounds(false);
        Assert.That(string.Join("\n", movie), Does.Contain("button_click"));
        Assert.That(string.Join("\n", Sounds(true)), Is.EqualTo(string.Join("\n", movie)));
    }

    [Test, GameData]
    public void OurMenuStandsAndAnswersAsTheMovies()
    {
        var movie = Day(false);
        var own = Day(true);
        for (int i = 0; i < Math.Max(movie.Count, own.Count); i++)
        {
            string m = i < movie.Count ? movie[i] : "-", n = i < own.Count ? own[i] : "-";
            TestContext.WriteLine(m == n ? "  = " + m : $"  M {m}\n  O {n}");
        }
        Assert.That(movie.Count(l => l.EndsWith(": ")), Is.LessThan(movie.Count / 2));
        Assert.That(movie.Count(l => l.Contains(", open True then")), Is.EqualTo(6));
        Assert.That(own, Is.EqualTo(movie));
    }

    /// <summary>Where the guide's arrows at the game menu point, for all of them in the tables, with the entry's list open and closed.</summary>
    static List<string> Arrows(bool own)
    {
        var f = new MenuForm(own);
        var pane = new GuideEventController
        {
            Strings = Ms2.Ui.Guide.GuideStrings.Load(Packs(), "en"),
            DialogOfName = n => string.Equals(n, "GameMenuDialog", StringComparison.OrdinalIgnoreCase) ? new Ms2.Ui.Guide.GuideControllerDialog(f.C) : null,
            GameMenuChildPos = (element, clip) => GameMenuController.MenuChildPos(f.C.Table, element, clip),
        };
        var (_, p) = src.Open(pane.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1280, 720);
        Assert.That(new UiHost(p, pane, NewModel()).Load(), Is.True);
        var o = new List<string>();
        foreach (var e in Ms2.Ui.Guide.GuideTable.Load(Packs()).Events)
            foreach (var list in e.Elements("openAction"))
            foreach (var action in list.Elements("action"))
            {
                Ms2.Ui.Guide.UiArrowDialogAction a;
                try { a = Ms2.Ui.Guide.GuideAction.Create(action) as Ms2.Ui.Guide.UiArrowDialogAction; }
                catch (Ms2.Ui.Guide.GuideLoadException) { continue; }
                if (a == null || !string.Equals(a.DialogName, "GameMenuDialog", StringComparison.OrdinalIgnoreCase)) continue;
                pane.AddArrow(new Ms2.Ui.Guide.GuideDialogArrow(a.EntityId, a.Offset, a.Direction, a.Align, a.TextId, a.DialogId, a.DialogName, a.ChildIndex, a.ChildName, a.FocusDialogNames, a.CustomPosType, a.CustomPosValue));
                string At() => pane.ArrowPosition(a.EntityId) is var (x, y) ? $"{x:0.#},{y:0.#}" : "none";
                string group = a.ChildName.Select(n => f.C.Table.FindByName(n)).Where(d => d != null).Select(d => f.C.Table.Find(f.C.Table.FindTopId(d.Id))?.Name).FirstOrDefault(n => n != null && f.Object(n) != null);
                string closed = At(), open = "-";
                if (group != null)
                {
                    var at = f.Middle(group);
                    f.P.MouseMove(at.X, at.Y); f.Run(20);
                    open = At();
                    f.P.MouseMove(40, 40); f.Run(20);
                }
                o.Add($"{a.EntityId} {string.Join(".", a.ChildName)} in {group}: {closed}, open {open}");
                pane.ReleaseArrow(a.EntityId);
            }
        return o;
    }

    [Test, GameData]
    public void TheGuidesArrowsPointAtTheSamePlacesOfOurMenu()
    {
        var (movie, own) = (Arrows(false), Arrows(true));
        for (int i = 0; i < movie.Count; i++) TestContext.WriteLine(movie[i] == own[i] ? "  = " + movie[i] : $"  M {movie[i]}\n  O {own[i]}");
        Assert.That(movie.Count(l => l.Contains(": none, open ") && !l.EndsWith("none")), Is.GreaterThan(3), "arrows at rows of a list");
        Assert.That(own, Is.EqualTo(movie));
    }

    /// <summary>What one form shows of its entries, its open list and its small buttons.</summary>
    static string Looks(MenuForm f)
    {
        var o = new List<string>();
        var stage = f.H.Get(f.H.Entity, "stage") as AsContainer;
        foreach (var i in f.C.Table.TopItems())
        {
            if (f.C.Table.Find(i.Id)?.Name is not { } name || f.Object(name) == null) continue;
            if (f.Own is { } own)
            {
                var e = own.Menu.Find(name);
                o.Add($"{name} {own.Menu.StateOf(e)}{Marks(e.Up, e.Circle, e.ShowsNew, e.ShowsCount ? e.Count : 0, e.Popup)}");
                if (own.Menu.Open == e)
                    foreach (var r in e.Rows) o.Add($"  {r.Name} {own.Menu.StateOf(r)}{Marks(r.Up, r.Circle, r.ShowsNew, r.ShowsCount ? r.Count : 0, r.Popup)}");
            }
            else
            {
                o.Add($"{name} {Of(f.H.Child("m_button", f.Object(name)), "m_eventPopup")}");
                if (i.Children.Count == 0) continue;
                var rows = new List<(double Y, string Line)>();
                foreach (var c in i.Children)
                    if (f.C.Table.Find(c.Id)?.Name is { } row && f.Pos(name, row) != "none" && Below(stage, row, f.Object(name)) is { } clip)
                        rows.Add((clip.GetBounds(null).Y, $"  {row} {Of(clip, "m_event")}"));
                rows.Sort((a, b) => b.Y.CompareTo(a.Y));
                o.AddRange(rows.Select(r => r.Line));
            }
        }
        foreach (var (name, part) in new[] { ("m_quest", GameMenuPart.Quest), ("m_petInfo", GameMenuPart.PetInfo), ("m_petAttack", GameMenuPart.PetAttack), ("m_camera", GameMenuPart.Camera), ("m_directory", GameMenuPart.Upload) })
        {
            if (f.H.Child(name) is not AsDisplayObject { visible: true } clip) continue;
            o.Add(name + " " + (f.Own != null ? f.Own.Menu.StateOf(part) : Rt.ToString(f.H.Get(clip, "currentLabel"))));
        }
        return string.Join("\n", o);

        static string Marks(bool up, bool circle, bool isNew, int count, string popup) =>
            (up ? " up" : "") + (circle ? " circle" : "") + (isNew ? " new" : "") + (count > 0 ? " " + count : "") + (popup.Length > 0 ? " '" + popup + "'" : "");

        string Of(object clip, string popup)
        {
            bool Shows(string n) => f.H.Invoke(clip, "getChildByName", n) is AsDisplayObject { visible: true };
            string TextIn(string n) => Shows(n) ? AllText((AsDisplayObject)f.H.Invoke(clip, "getChildByName", n)) : "";
            int.TryParse(TextIn("m_notifyCount"), out int count);
            return Rt.ToString(f.H.Get(clip, "currentLabel")) + Marks(Shows("m_notifyUp"), Shows("m_notifyRedCircle"), Shows("m_notifyNew"), count, TextIn(popup));
        }

        static string AllText(AsDisplayObject d) => d is AsTextField t ? t.text : d is AsContainer c ? string.Concat(c.Children.Select(AllText)) : "";

        static AsDisplayObject Below(AsContainer from, string name, AsDisplayObject except)
        {
            foreach (var c in from.Children)
            {
                if (c.InstanceName == name && c != except) return c;
                if (c is AsContainer into && Below(into, name, except) is { } hit) return hit;
            }
            return null;
        }
    }

    /// <summary>What one form shows after each of the controller's calls, with its list open and closed.</summary>
    static List<string> Shown(MenuForm f)
    {
        bool own = f.Own != null;
        var o = new List<string>();
        IGameMenuView v = own ? f.Own : new GameMenuMovie(f.H);
        void See(string what, int frames = 15) { f.Run(frames); o.Add($"## {what}\n{Looks(f)}"); }
        void To((double X, double Y) at) => f.P.MouseMove(at.X, at.Y);
        const string group = "charactergroup";
        var g = v.Button(group);
        string plain = f.C.Table.TopItems().Where(i => i.Children.Count == 0).Select(i => f.C.Table.Find(i.Id)?.Name).First(n => n != null && f.Object(n) != null);
        var p = v.Button(plain);
        See("at rest");
        To(f.Middle(group)); See("open");
        To(f.Row(group, 1)); See("on a row");
        f.P.MouseButton(true); See("pressed"); To((40, 40)); See("dragged off"); f.P.MouseButton(false); See("let go");
        To(f.Middle(group)); See("open again"); f.P.MouseButton(true); See("group pressed"); f.P.MouseButton(false); See("group let go"); To((40, 40)); See("away");
        foreach (var name in new[] { "inven", "skillbook", group })
        {
            foreach (var (what, act) in new (string, Action)[]
            {
                ("count 3", () => g.SetNotifyCount(name, 3)), ("new", () => g.SetNotifyNew(name, true)), ("up", () => g.SetNotifyUp(name, true)),
                ("circle", () => g.SetNotifyRedCircle(name, true)), ("popup", () => g.SetEventPopup(name, "Hey " + name)),
            })
            {
                if (name == group && what != "popup") continue;
                act(); See($"{name} {what}");
                To(f.Middle(group)); See("  open"); To((40, 40)); f.Run(5);
            }
        }
        g.SetNotifyRedCircle("inven", false); g.SetNotifyRedCircle("skillbook", false);
        // of the tag and the number the Korean movie shows the one set last
        g.SetNotifyNew("inven", false); g.SetNotifyNew("inven", true); See("no circle");
        To(f.Middle(group)); f.Run(15); To(f.Row(group, 2)); See("row 2");
        f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("row 2 picked"); To((40, 40)); See("away");
        g.SetNotifyNew("inven", false); g.SetNotifyNew("skillbook", false); g.SetNotifyNew("skillbook", true); See("inven not new"); g.SetNotifyNew("skillbook", false); See("none new");
        g.SetEventPopup("inven", ""); See("no popup");
        // a press on the group is its first row's: which of the new rows stay new
        var under = f.C.Table.TopItems().First(i => f.C.Table.Find(i.Id)?.Name == group).Children.Select(c => f.C.Table.Find(c.Id)?.Name).Where(n => n != null).ToList();
        foreach (string row in under) g.SetNotifyNew(row, true);
        See("all new"); To(f.Middle(group)); See("  open"); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("  group picked"); To((40, 40)); See("  away");
        To(f.Middle(group)); See("  open again"); To((40, 40)); f.Run(5);
        g.SetNotifyNew("skillbook", false); See("  another not new"); g.SetNotifyNew("skillbook", true); See("  and new again");
        To(f.Middle(group)); f.Run(15); To(f.Row(group, 1)); f.Run(15); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("  row 1 picked"); To((40, 40)); See("  away");
        g.SetNotifyNew("inven", true); g.SetNotifyNew("inven", true); See("  the same again"); g.SetNotifyNew("skillbook", true); g.SetNotifyNew("skillbook", false); See("  one of them not new");
        foreach (string row in under) g.SetNotifyNew(row, false);
        g.SetNotifyNew("inven", true); To(f.Middle(group)); f.Run(15); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("  group picked with another row new"); To((40, 40)); See("  away");
        foreach (string row in under) g.SetNotifyNew(row, false);
        foreach (var (what, act) in new (string, Action)[]
        {
            ("count 12", () => p.SetNotifyCount(plain, 12)), ("new", () => p.SetNotifyNew(plain, true)), ("up", () => p.SetNotifyUp(plain, true)), ("popup", () => p.SetEventPopup(plain, "Hey")),
            ("circle", () => p.SetNotifyRedCircle(plain, true)), ("no circle", () => p.SetNotifyRedCircle(plain, false)), ("no count", () => p.SetNotifyCount(plain, 0)), ("no popup", () => p.SetEventPopup(plain, "")),
            ("focused", () => p.SetFocused(true)), ("focused off", () => p.SetMenuEnable(plain, false)), ("off", () => p.SetFocused(false)), ("on", () => p.SetMenuEnable(plain, true)),
        })
        {
            act(); See($"plain {what}");
            To(f.Middle(plain)); See("  over"); f.P.MouseButton(true); See("  down"); f.P.MouseButton(false); See("  up"); To((40, 40)); See("  away");
        }
        foreach (var name in new[] { "inven", "characterinfo", group })
        {
            g.SetMenuEnable(name, false); See($"{name} off");
            To(f.Middle(group)); See("  open");
            // the lowest row is lit from the opening on; the movie takes that light away when the mouse comes to it straight from the button, ours keeps it
            To(f.Row(group, 1)); f.Run(3); To(f.Row(group, 0)); See("  row 0"); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("  pressed"); To((40, 40)); See("  away");
            // the group's own button, while its first row is off
            To(f.Middle(group)); f.Run(15); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); See("  group pressed"); To((40, 40)); See("  away again");
            o.Add($"on {g.Enabled}, open {g.Expanded}, sent {f.Heard()}");
        }
        foreach (var (any, epic) in new[] { (true, false), (true, true), (false, true) }) { v.SetQuest(any, epic); See($"quest {any} {epic}"); }
        foreach (var (shown, type, auto) in new[] { (true, 0, 1), (true, 1, 0), (true, 1, 1), (true, 1, 2), (false, 1, 1) }) { v.SetPetInfo(shown, type, auto); See($"pet {shown} {type} {auto}"); }
        var root = (AsDisplayObject)f.H.Entity;
        v.SetPetInfo(true, 1, 0);
        foreach (int state in new[] { 1, 0, 2 })
        {
            v.SetPetAttack(state); See("pet attack " + state);
            f.Heard();
            To((root.Matrix.Tx - 3, root.Matrix.Ty + 150)); f.Run(20); o.Add("  over it: " + f.Heard()); To((40, 40)); f.Run(5);
        }
        return o;
    }

    [Test, GameData]
    public void OurMenuShowsWhatTheMovieShows()
    {
        var form = new MenuForm(false);
        bool rings = form.Rings;
        var movie = Shown(form);
        var own = Shown(new MenuForm(true, rings: rings));
        for (int i = 0; i < movie.Count; i++)
        {
            if (movie[i] == own[i]) { TestContext.WriteLine("  = " + movie[i].Split('\n')[0]); continue; }
            var (m, n) = (movie[i].Split('\n'), own[i].Split('\n'));
            TestContext.WriteLine($"  M {i} {m[0]}: {string.Join(" / ", m.Except(n))}\n  O {i} {n[0]}: {string.Join(" / ", n.Except(m))}");
        }
        Assert.That(string.Join("", movie), Does.Contain("selected_disabled").And.Contain(rings ? " circle" : " new").And.Contain(" new").And.Contain("m_petAttack selected_up"));
        Assert.That(own, Is.EqualTo(movie));
    }

    /// <summary>What the menu keeps the mouse from: a point it takes is lost to the field and to what lies below.</summary>
    [Test, GameData]
    public void OurMenuTakesThePointsTheMovieTakes()
    {
        var movie = new MenuForm(false);
        var own = new MenuForm(true);
        var (theirs, ours) = (new HashSet<(int X, int Y)>(), new HashSet<(int X, int Y)>());
        for (int y = 400; y < 720; y += 2)
            for (int x = 700; x < 1280; x += 2)
            {
                if (movie.P.HitTestShapes(x + .5, y + .5) || movie.P.MouseTarget(x + .5, y + .5) is { Parent: not null }) theirs.Add((x, y));
                if (own.P.HitTestShapes(x + .5, y + .5)) ours.Add((x, y));
            }
        string Say(IEnumerable<(int X, int Y)> points) => string.Join(" ", points.Take(40));
        Assert.That(theirs, Has.Count.GreaterThan(1000));
        var more = ours.Where(p => !theirs.Contains(p)).ToList();
        Assert.That(more, Is.Empty, "ours alone: " + Say(more));
        // the movie's pictures stand up to four units over the area that answers the mouse; ours takes the answering area
        const int over = 4;
        var less = theirs.Where(p => !ours.Any(o => Math.Abs(o.X - p.X) <= over && Math.Abs(o.Y - p.Y) <= over)).ToList();
        Assert.That(less, Is.Empty, "the movie's alone: " + Say(less));
    }

    /// <summary>The touch controls' sizes: every small button as large as a finger and none on another, the open list larger and in the
    /// room it is given; each still answers once, and with the controls gone all stands as before.</summary>
    [Test, GameData]
    public void OurMenuTakesAFingersSizesAndGivesThemBack()
    {
        var f = new MenuForm(true);
        var small = new[] { GameMenuPart.Camera, GameMenuPart.Upload, GameMenuPart.PetInfo, GameMenuPart.PetAttack, GameMenuPart.Quest };
        var menu = f.Own.Menu;
        IGameMenuView view = f.Own;
        view.SetPetInfo(true, 1, 0); view.SetQuest(true, true);
        f.Run(5);
        string Stand() => string.Join(" ", small.Select(p => menu.PlaceOf(p).ToString()).Append(menu.ListBox(menu.Find("charactergroup")).ToString()));
        void Click((double X, double Y) at)
        {
            f.P.MouseMove(at.X, at.Y); f.Run(3); f.P.MouseButton(true); f.Run(3); f.P.MouseButton(false); f.Run(3);
        }
        string home = Stand();
        const double finger = 48;
        Assert.That(f.Own.SetFinger(finger, 1.3), Is.True);
        Assert.That(f.Own.SetFinger(finger, 1.3), Is.False, "the same again is no change");
        var group = f.Object("charactergroup");
        f.Own.PlaceList(group, (300, -80, 1.4));
        f.Own.CarriersMoved();
        f.Run(2);
        var at = small.Select(p => (Part: p, Box: menu.PlaceOf(p))).ToList();
        foreach (var (part, box) in at)
        {
            Assert.That(Math.Min(box.W, box.H), Is.GreaterThanOrEqualTo(finger - 0.01), part.ToString());
            foreach (var (other, b) in at)
                if (other != part)
                    Assert.That(box.X + box.W <= b.X + 0.01 || b.X + b.W <= box.X + 0.01 || box.Y + box.H <= b.Y + 0.01 || b.Y + b.H <= box.Y + 0.01, Is.True, $"{part} on {other}");
        }
        var e = (AsDisplayObject)f.H.Entity;
        f.Said.Clear();
        foreach (var (part, box) in at)
        {
            Click((e.Matrix.Tx + box.X + box.W / 2, e.Matrix.Ty + box.Y + box.H / 2));
            string said = string.Join(" | ", f.Said.Where(s => !s.StartsWith("tooltip") && !s.Contains("OnTopMostLayer")));
            f.Said.Clear();
            Assert.That(said.Split(" | "), Has.Length.EqualTo(1), $"{part}: {said}");
            Assert.That(said, Is.Not.Empty, part.ToString());
        }
        f.P.MouseMove(f.Middle("charactergroup").X, f.Middle("charactergroup").Y); f.Run(30);
        var open = menu.Find("charactergroup");
        Assert.That(menu.Open, Is.SameAs(open));
        var list = menu.ListBox(open).Box;
        Assert.That((list.X + list.W / 2, list.Y + list.H, list.W), Is.EqualTo((300.0, -80.0, GameMenuWindow.ListWidth * 1.4)).Within(0.01));
        f.Said.Clear();
        double row = GameMenuWindow.ListRow * 1.4;
        Click((e.Matrix.Tx + 300, e.Matrix.Ty - 80 - GameMenuWindow.ListRim * 1.4 - row * 1.5));
        Assert.That(f.Said.Where(s => s == open.Rows[1].Name).ToList(), Has.Count.EqualTo(1), string.Join(" | ", f.Said));
        Assert.That(menu.Open, Is.Null);
        f.Own.PlaceList(group, null);
        Assert.That(f.Own.SetFinger(0), Is.True);
        f.Own.CarriersMoved();
        Assert.That(Stand(), Is.EqualTo(home));
    }

    /// <summary>A refresh that lists what is there already, as each level up brings one: the entries stay the same objects at their
    /// places, and look as if they were made new.</summary>
    [Test, GameData]
    public void OurMenuKeepsTheSameEntriesAtARefresh()
    {
        var f = new MenuForm(true);
        var menu = f.Own.Menu;
        string Look() => string.Join("\n", menu.Entries.SelectMany(e => new[] { e }.Concat(e.Rows ?? [])).Select(e =>
            $"{e.Name} {e.Face} {e.Caption} {e.Enabled} {e.Selected} {e.Count} {e.New} {e.Up} {e.Circle} {e.Popup} {menu.StateOf(e)}")) + $"\n{menu.Open?.Name} {menu.HoverPart} {menu.Pressing}";
        f.C.RefreshMenu();
        string fresh = Look();
        var entries = menu.Entries.ToList();
        var objects = entries.Select(e => f.Object(e.Name)).ToList();
        int builds = f.C.Builds;
        var group = menu.Find("charactergroup");
        f.P.MouseMove(f.Middle("charactergroup").X, f.Middle("charactergroup").Y); f.Run(30);
        f.P.MouseButton(true); f.Run(1);
        foreach (var e in entries)
        {
            foreach (var r in e.Rows ?? []) Spoil(r.Name);
            Spoil(e.Name);
            void Spoil(string name)
            {
                menu.SetCount(e, name, 3); menu.SetNew(e, name, true); menu.SetUp(e, name, true); menu.SetCircle(e, name, true);
                menu.SetEnabled(e, name, false); menu.SetPopup(e, name, "a"); menu.SetCaption(name, "b");
            }
            menu.SetFace(e, "c"); menu.SetSelected(e, true);
        }
        Assert.That(menu.Open, Is.SameAs(group));
        Assert.That(Look(), Is.Not.EqualTo(fresh));
        f.C.RefreshMenu();
        Assert.That(Look(), Is.EqualTo(fresh));
        Assert.That(menu.Entries, Is.EqualTo(entries));
        Assert.That(entries.Select(e => f.Object(e.Name)), Is.EqualTo(objects));
        Assert.That(f.C.Builds, Is.EqualTo(builds), "nothing stands at its first place again");
        f.P.MouseButton(false); f.Run(1);

        // an entry kept off, and the next field's refresh without what was kept
        f.C.SetMenuEnable(0x16, false);
        f.C.RefreshMenu();
        string home = f.C.Table.Find(0x16).Name;
        bool On() => menu.Entries.SelectMany(e => new[] { e }.Concat(e.Rows ?? [])).First(e => e.Name == home).Enabled;
        Assert.That(On(), Is.False);
        f.C.OnFieldUnloaded();
        f.C.RefreshMenu();
        Assert.That(On(), Is.True);
        Assert.That(Look(), Is.EqualTo(fresh));
        Assert.That(menu.Entries, Is.EqualTo(entries));

        // another entry is a new menu, with the tag on what came
        f.C.Table.SetServerEntries(["A"]);
        f.C.RefreshMenu();
        Assert.That(f.C.Builds, Is.EqualTo(builds + 1));
        Assert.That(menu.Find("contentsgroup").Rows.Any(r => r.Name == "serverwindow0"), Is.True);
        Assert.That(menu.Find("contentsgroup").New, Is.True);
        Assert.That(menu.Find("charactergroup").New, Is.False);
    }

    /// <summary>That refresh makes the words of the rows with a key and little else (making the entries new: 57 KB and more).</summary>
    [Test, GameData]
    public void OurMenusRefreshAllocatesLittle()
    {
        var f = new MenuForm(true);
        f.C.RefreshMenu();
        long bytes = Alloc.Least(() => f.C.RefreshMenu());
        TestContext.Out.WriteLine($"{bytes} bytes");
        Assert.That(bytes, Is.LessThan(12_000));
    }

    /// <summary>All the entries a server can bring, on a low stage: the list gets smaller, and its first row can be seen and pressed.</summary>
    [Test, GameData]
    public void OurMenusListStaysOnALowStage()
    {
        var f = new MenuForm(true);
        var menu = f.Own.Menu;
        var e = (AsDisplayObject)f.H.Entity;
        var own = menu.ListBox(menu.Find("contentsgroup"));
        Assert.That(own.Scale, Is.EqualTo(1), "the game's own rows have room");
        f.C.Table.SetServerEntries(["A", "B", "C", "D", "E", "F", "G", "H"]);
        f.C.RefreshMenu();
        f.Run(5);
        var group = menu.Find("contentsgroup");
        f.P.MouseMove(f.Middle("contentsgroup").X, f.Middle("contentsgroup").Y); f.Run(30);
        Assert.That(menu.Open, Is.SameAs(group));
        var (box, scale) = menu.ListBox(group);
        Assert.That(e.Matrix.Ty + box.Y, Is.GreaterThanOrEqualTo(-0.01), "its upper edge is on the stage");
        Assert.That((box.X + box.W / 2, box.Y + box.H), Is.EqualTo((own.Box.X + own.Box.W / 2, own.Box.Y + own.Box.H)).Within(0.01), "it stands over its button as before");
        Assert.That(scale, Is.GreaterThan(0.7));
        var first = menu.RowBox(group, group.Rows.Count - 1);
        Assert.That(group.Rows[^1].Name, Is.EqualTo("serverwindow0"));
        f.Said.Clear();
        f.P.MouseMove(e.Matrix.Tx + first.X + first.W / 2, e.Matrix.Ty + first.Y + first.H / 2); f.Run(2);
        f.P.MouseButton(true); f.Run(1); f.P.MouseButton(false); f.Run(1);
        Assert.That(f.Said.Where(s => s == "serverwindow0").ToList(), Has.Count.EqualTo(1), string.Join(" | ", f.Said));
    }

    /// <summary>The pet goes while the mouse rests on its icon.</summary>
    [Test, GameData]
    public void OurMenusIconTakesItsTooltipAlong()
    {
        var f = new MenuForm(true);
        var e = (AsDisplayObject)f.H.Entity;
        ((IGameMenuView)f.Own).SetPetInfo(true, 1, 0);
        f.P.MouseMove(e.Matrix.Tx + 20, e.Matrix.Ty + 145); f.Run(20);
        Assert.That(f.Heard(), Does.StartWith("tooltip "));
        ((IGameMenuView)f.Own).SetPetInfo(false, 1, 0); f.Run(1);
        Assert.That(f.Heard(), Is.EqualTo("tooltip away"));
    }

    /// <summary>A finger opened the list and the mouse never came near it: a press elsewhere closes it.</summary>
    [Test, GameData]
    public void OurMenusListClosesOnAPressBesideIt()
    {
        var f = new MenuForm(true);
        f.P.MouseMove(40, 40);
        f.Own.Menu.ShowList(f.Own.Menu.Find("charactergroup"));
        f.Run(30);
        Assert.That(f.Own.Menu.Open, Is.Not.Null);
        f.P.MouseButton(true);
        Assert.That(f.Own.Menu.Open, Is.Null, "at the press, not at the release");
        f.P.MouseButton(false);
        Assert.That(f.Own.Menu.Open, Is.Null);
    }

    /// <summary>The menu that goes lets go of its controller, but not of one the next menu has taken already.</summary>
    [Test, GameData]
    public void TheMenuThatGoesLeavesTheNextOneInPlace()
    {
        var f = new MenuForm(true);
        Assert.That(f.C.Native, Is.SameAs(f.Own));
        var next = new GameMenuHost(f.C, true);
        f.Own.Release();
        Assert.That(f.C.Native, Is.SameAs(next));
        next.Release();
        Assert.That(f.C.Native, Is.Null);
    }

    /// <summary>An icon with a timeline of its own (premium's holds a picture of every menu) stays with the first picture, which is the
    /// one ours draws; only clips inside an icon run.</summary>
    [Test, GameData]
    public void TheMoviesIconsStayWithTheirFirstPicture()
    {
        const string face = "export_common_menu_";
        var f = new MenuForm(false);
        var seen = new List<string>();
        void Walk(AsDisplayObject o)
        {
            if (o is AsMovieClip c && c.Class?.Name is string name && name.StartsWith(face) && c.totalFrames > 1)
            {
                Assert.That(c.currentLabel, Is.EqualTo(c.TL.Labels[0].Item2), $"{name} at {c.currentFrame}");
                seen.Add(name + c.currentFrame);
            }
            if (o is AsContainer all) foreach (var k in all.Children) Walk(k);
        }
        for (int i = 0; i < 5; i++) { f.Run(37); Walk((AsDisplayObject)f.H.Entity); }
        Assert.That(seen, Is.Not.Empty.And.All.EqualTo(face + "vip10"));
    }

    /// <summary>Nothing runs while nothing changes, and a call that changes nothing asks for no drawing.</summary>
    [Test, GameData]
    public void OurMenuRests()
    {
        var f = new MenuForm(true);
        IGameMenuView v = f.Own;
        v.SetPetInfo(true, 1, 0); v.SetQuest(true, false); v.Button("charactergroup").SetNotifyCount("inven", 2); v.Button("charactergroup").SetEventPopup("inven", "Hey");
        f.Run(60);
        int drawings = 0;
        f.Own.Menu.Changed += () => drawings++;
        Assert.That(f.Own.Running, Is.False);
        var b = v.Button("charactergroup");
        void Same() { v.SetPetInfo(true, 1, 0); v.SetQuest(true, false); b.SetNotifyCount("inven", 2); b.SetEventPopup("inven", "Hey"); f.Own.CarriersMoved(); f.Own.Advance(1 / 60.0); }
        for (int i = 0; i < 100; i++) Same();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 1000; i++) Same(); }), Is.Zero);
        Assert.That(drawings, Is.Zero);
    }

    [TestCase("Menu", 13, 13)]
    [TestCase("Community", 11, 11)]
    [TestCase("Himmelsfestung betreten", 9, 7)]
    [TestCase("Donaudampfschifffahrtsgesellschaft", 9, 6)]
    public void ANameTooLongForTheSharedSizeIsSmallerAlone(string caption, double shared, double alone)
    {
        static double Width(double size, string word) => size * word.Length / 2;
        Assert.That(GameMenuCaptions.Fit(caption, 13, 52, Width), Is.EqualTo(shared), "with the others");
        Assert.That(GameMenuCaptions.Fit(caption, shared, 52, Width, GameMenuCaptions.LeastAlone), Is.EqualTo(alone), "alone");
    }
}
