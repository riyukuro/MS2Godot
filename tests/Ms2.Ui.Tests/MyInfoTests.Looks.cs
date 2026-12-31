using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class MyInfoTests
{
    /// <summary>The window in one of its two forms, over a controller of its own.</summary>
    sealed class Form
    {
        public CharacterWindowHost N;
        public UiHost H;
        MyInfoController c;
        Player p;
        long now = 160;

        public static Form Open(bool native, string set)
        {
            var f = new Form();
            Ms2.Net.Packets.MyCharacter me;
            if (native) { (f.N, f.H, f.c, me) = LoadNative(c => Many(c)); f.p = f.N.Player; }
            else { (f.H, f.c, me, _) = Load(c => Many(c)); f.p = f.H.Player; }
            f.c.WatchRecord(me, () => f.now);
            f.Pass(30);
            if (set == "stats") f.Click(CharacterSpot.Detail);
            if (set == "titles") f.ClickAt(CharacterWindow.TitleX + 80, CharacterWindow.TitleY + 15);
            return f;
        }

        /// <summary>Points to spend, and more titles than the list shows.</summary>
        static void Many(MyInfoController c)
        {
            c.StatPoints.Apply(new Ms2.Net.Packets.AttributePointMessage.Stats(20, new[] { ((byte)0, 3), ((byte)1, 2) }));
            var record = c.Record;
            c.Record = () => { var r = record(); r.Titles.Clear(); for (uint t = 10000001; t <= 10000012; t++) r.Titles.Add(t); return r; };
        }

        public void Move(double x, double y) { var (sx, sy) = ((AsDisplayObject)H.Entity).LocalToGlobal(x, y); p.MouseMove(sx, sy); }
        /// <summary>The server says how many points there are.</summary>
        public void Points(int all) => c.StatPoints.Apply(new Ms2.Net.Packets.AttributePointMessage.Stats(all, new[] { ((byte)0, 3), ((byte)1, 2) }));
        public void Button(bool down) => p.MouseButton(down);
        public void Pass(int ticks) { for (int i = 0; i < ticks; i++) { p.Tick(); N?.Advance(1 / 60.0); c.Process(now += 16); } }
        public void Click(CharacterSpot spot) { var b = new CharacterWindow().Box(spot); ClickAt(b.X + b.Width / 2, b.Y + b.Height / 2); }
        public void ClickAt(double x, double y) { Move(x, y); Pass(3); Button(true); Pass(3); Button(false); Pass(40); Move(330, 45); Pass(10); }
    }

    static readonly CharacterSpot[] Looking =
    {
        CharacterSpot.Close, CharacterSpot.Screenshot, CharacterSpot.Picture, CharacterSpot.Motto, CharacterSpot.Symbol, CharacterSpot.Closet, CharacterSpot.Detail, CharacterSpot.Reset,
        CharacterSpot.Title, CharacterSpot.TitleRow, CharacterSpot.TitleUp, CharacterSpot.TitleDown, CharacterSpot.TitleThumb, CharacterSpot.Tab, CharacterSpot.StatPlus, CharacterSpot.StatThumb,
    };

    static Dictionary<CharacterHit, (double X, double Y, double Width, double Height)> LookingAt(string set)
    {
        var w = Form.Open(true, set).N.Window;
        var places = new Dictionary<CharacterHit, (double X, double Y, double Width, double Height)>();
        for (double y = 5; y < CharacterWindow.Height; y += 3)
            for (double x = 5; x < w.Width; x += 3)
                if (w.HitTest(x, y) is var h && Looking.Contains(h.Part) && h.Index < 3)
                    places[h] = !places.TryGetValue(h, out var b) ? (x, y, 0, 0) : (Math.Min(b.X, x), b.Y, Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), y - b.Y);
        return places.Where(p => set switch { "stats" => p.Key.Part == CharacterSpot.StatThumb, "titles" => p.Key.Part is CharacterSpot.Title or CharacterSpot.TitleRow or CharacterSpot.TitleUp or CharacterSpot.TitleDown or CharacterSpot.TitleThumb, _ => true }).ToDictionary(p => p.Key, p => p.Value);
    }

    /// <summary>Every kind of button looks as the movie's does while the mouse comes, presses, leaves with the button held, comes back and
    /// clicks.</summary>
    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse([Values("", "stats", "titles")] string set)
    {
        Packs();
        var apart = new List<string>();
        int count = 0;
        foreach (var (hit, b) in LookingAt(set))
        {
            count++;
            var (movie, own) = (Form.Open(false, set), Form.Open(true, set));
            var box = (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6);
            double x = Math.Floor(b.X + b.Width / 2), y = Math.Floor(b.Y + b.Height / 2);
            bool list = hit.Part is >= CharacterSpot.TitleRow and <= CharacterSpot.TitleThumb;
            var theirs = PartLooks.Walk(new(movie.Move, movie.Button, movie.Pass, () => PartLooks.OfMovie(movie.H, box, list ? 12 : 40, list ? movie.H.Player.Stage : null)), x, y, 330, 45);
            var ours = PartLooks.Walk(new(own.Move, own.Button, own.Pass, () => own.N.Window.StateOf(hit)), x, y, 330, 45);
            if (hit.Part == CharacterSpot.TitleRow) foreach (var l in new[] { theirs, ours }) l.RemoveRange(5, l.Count - 5);     // the click closes the list
            string t = PartLooks.Line(theirs), o = PartLooks.Line(ours);
            if (t != o) apart.Add($"{hit}:\n  movie  {t}\n  native {o}");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That(count, Is.GreaterThanOrEqualTo(set switch { "stats" => 1, "titles" => 3, _ => 12 }), "parts looked at");
    }

    /// <summary>With the button held from one part, what the mouse comes over lights up as in the movie.</summary>
    [Test, GameData]
    public void TheWindowAnswersWhileTheButtonIsHeld([Values(CharacterSpot.Reset, CharacterSpot.StatThumb)] CharacterSpot from)
    {
        Packs();
        string set = from == CharacterSpot.StatThumb ? "stats" : "";
        var first = LookingAt(set).First(p => p.Key.Part == from);
        var apart = new List<string>();
        foreach (var (hit, b) in LookingAt("").Where(p => p.Key.Part != from))
        {
            string Of(bool native)
            {
                var f = Form.Open(native, set);
                double off = set == "stats" && hit.Part == CharacterSpot.Close ? CharacterWindow.Widening : 0;
                string Look(CharacterHit h, (double X, double Y, double Width, double Height) a) => native ? f.N.Window.StateOf(h) : PartLooks.OfMovie(f.H, (a.X - 3, a.Y - 3, a.Width + 6, a.Height + 6), 40);
                f.Move(first.Value.X + first.Value.Width / 2, first.Value.Y + first.Value.Height / 2); f.Pass(20);
                f.Button(true); f.Pass(20);
                f.Move(b.X + b.Width / 2 + off, b.Y + b.Height / 2); f.Pass(20);
                string held = Look(hit, (b.X + off, b.Y, b.Width, b.Height)), rest = Look(first.Key, first.Value);
                f.Button(false); f.Pass(20);
                if (from == CharacterSpot.StatThumb) rest = "dragged away";
                return $"held {held}, the first {rest}, let go {Look(hit, (b.X + off, b.Y, b.Width, b.Height))}";
            }
            string t = Of(false), o = Of(true);
            if (t != o) apart.Add($"{hit}:\n  movie  {t}\n  native {o}");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
    }

    /// <summary>The mouse cursor along the title bar and the parts on it.</summary>
    [Test, GameData]
    public void TheTitleBarHasTheMoviesCursor()
    {
        Packs();
        string Of(bool native)
        {
            var f = Form.Open(native, "");
            var pointer = new MoviePointer(f.H.Player);
            var said = new System.Text.StringBuilder();
            for (double x = 5; x < CharacterWindow.NarrowWidth; x += 12) { f.Move(x, 20); f.Pass(1); said.Append(pointer.Type); }
            return said.ToString();
        }
        string movie = Of(false);
        Assert.That(Of(true), Is.EqualTo(movie));
        Assert.That(movie, Does.Contain("2"), "the four arrows");
    }

    [Test, GameData]
    public void AHeldButtonExplainsItselfAsInTheMovie()
    {
        Packs();
        var (movie, own) = (Form.Open(false, ""), Form.Open(true, ""));
        // the trophies stand where their text ends, which without fonts is another place in the two
        var parts = new (string Name, double X, double Y)[]
        {
            ("job", 632, 118), ("level", 632, 149), ("close", 664, 26), ("tab", 126, 243), ("portrait", 71, 192), ("item level", 556, 291), ("attack", 556, 346),
            ("defence", 556, 401), ("point", 540, 456), ("points left", 556, 687), ("closet", 424, 243), ("reset", 0, 0), ("nothing", 330, 45),
            ("plus", CharacterWindow.PointX + CharacterWindow.PlusX + 10, CharacterWindow.PointY + CharacterWindow.PointStep + 11),
        };
        var reset = own.N.Window.Box(CharacterSpot.Reset);
        parts[11] = ("reset", reset.X + reset.Width / 2, reset.Y + reset.Height / 2);
        var walks = parts.SelectMany((p, i) => new[] { 1, 4 }.Select(n => parts[(i + n) % parts.Length]).Select(q => ($"{p.Name} to {q.Name}", (p.X, p.Y), (q.X, q.Y)))).ToArray();
        List<string> Of(Form f) => HeldTooltips.Walk(f.H, (AsDisplayObject)f.H.Entity, f.Pass, true, walks);
        var (theirs, ours) = (Of(movie), Of(own));
        // on this way back the mouse crosses the trophies of only one of the two
        foreach (var l in new[] { theirs, ours }) l.RemoveAll(s => s.StartsWith("close to tab, back"));
        string apart = string.Concat(ours.Zip(theirs).Where(s => s.First != s.Second).Select(s => $"\n{s.Second}in the movie, natively {s.First[(s.First.LastIndexOf(':') + 2)..]}"));
        Assert.That(apart, Is.Empty, apart);
        Assert.That(theirs, Has.Some.Contains("job to level, pressed: 100 wide").And.Some.Contains("pressed: none"));
    }

    /// <summary>The server's points come while the mouse rests on a part: its tooltip stays, and does not come a second time.</summary>
    [Test, GameData]
    public void TheServersPointsLeaveTheTooltip()
    {
        Packs();
        (string Name, double X, double Y)[] places = { ("point", 500, 456), ("plus", CharacterWindow.PointX + CharacterWindow.PlusX + 10, CharacterWindow.PointY + CharacterWindow.PointStep + 11), ("points left", 556, 687), ("item level", 556, 291), ("job", 632, 118), ("closet", 424, 243), ("slot", 60, 400) };
        string Of(bool native)
        {
            var f = Form.Open(native, "");
            var ext = f.H.Player.External;
            int shown = 0;
            f.H.Player.External = (what, args) => { if (what == "Tooltip" && args[0] is "createTooltip") shown++; return ext(what, args); };
            return string.Join("\n", places.Select(p =>
            {
                f.Move(330, 45); f.Pass(10); shown = 0;
                f.Move(p.X, p.Y); f.Pass(20);
                int first = shown;
                f.Points(18); f.Pass(60);
                int again = shown - first;
                f.Points(5); f.Pass(60);
                return $"{p.Name}: {first}, again {again}, all spent {shown - first - again}";
            }));
        }
        string movie = Of(false);
        Assert.That(Of(true), Is.EqualTo(movie));
        Assert.That(movie, Does.Contain("point: 1, again 0").And.Contain("job: 1, again 0"));
    }
}
