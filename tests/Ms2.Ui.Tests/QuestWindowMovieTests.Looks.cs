using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class QuestWindowMovieTests
{
    /// <summary>The box a part's looks are looked for in.</summary>
    static (double X, double Y, double Width, double Height) LookBox(QuestWindow w, QuestHit h) => h.Part switch
    {
        QuestSpot.Tab => (QuestWindow.TabX + h.Index * QuestWindow.TabStep, QuestWindow.TabY, QuestWindow.TabWidth, QuestWindow.TabHeight),
        QuestSpot.SubTab => (QuestWindow.SubX, QuestWindow.SubY + h.Index * QuestWindow.SubStep, QuestWindow.SubWidth, QuestWindow.SubStep),
        QuestSpot.Row => (QuestWindow.ListX, QuestWindow.ListY + (h.Index - w.List.First) * QuestWindow.RowHeight, QuestWindow.RowWidth, QuestWindow.RowHeight),
        QuestSpot.Check => (QuestWindow.ListX + QuestWindow.CheckX, QuestWindow.ListY + (h.Index - w.List.First) * QuestWindow.RowHeight + QuestWindow.CheckY, QuestWindow.CheckSize, QuestWindow.CheckSize),
        QuestSpot.Filter => (QuestWindow.FilterX, QuestWindow.FilterY, QuestWindow.FilterSize, QuestWindow.FilterSize),
        QuestSpot.SettingBox => (QuestWindow.BoxX, QuestWindow.BoxY + h.Index * QuestWindow.BoxStep, QuestWindow.BoxWidth, QuestWindow.BoxHeight),
        QuestSpot.Action => (w.ActionX(h.Index), QuestWindow.ActionY, QuestWindow.ActionWidth, QuestWindow.ActionHeight),
        QuestSpot.ListUp => (QuestWindow.ListBarX, QuestWindow.ListBarY, QuestWindow.ListBarWidth, QuestWindow.ListArrow),
        QuestSpot.ListThumb => (QuestWindow.ListBarX, w.List.ThumbY, QuestWindow.ListBarWidth, QuestWindow.ListThumb),
        QuestSpot.ListDown => (QuestWindow.ListBarX, QuestWindow.ListBarY + QuestWindow.ListArrow + QuestWindow.ListTrack, QuestWindow.ListBarWidth, QuestWindow.ListArrow),
        _ => QuestWindow.Box(h.Part),
    };

    /// <summary>The buttons, tabs, rows and boxes of the journal look the same in the movie and natively with the mouse on them, a button
    /// held on them, beside them and back, and after a click: what a click switched is dark until the mouse comes again.</summary>
    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse()
    {
        Journal movie = null, own = null;
        QuestWindow w = null;
        (double Story, double[] Goals) heights = default;
        void Open()
        {
            (movie, own) = (Journal.Open(false, false), Journal.Open(true, false));
            w = own.Native.Window;
            w.TextHeight = (story, text) => (story ? heights.Story : heights.Goals.ElementAtOrDefault(w.Goals.ToList().FindIndex(g => g.Text == text))) - 5;
        }
        void Both(Action<Journal> what) { what(movie); heights = movie.Heights(); what(own); }
        var apart = new List<string>();
        int same = 0;
        void All(string when, Action<Journal> start, Func<string, bool> which)
        {
            Open();
            Both(start);
            foreach (string what in Places(w).Select(p => p.What).Where(which).ToList())
            {
                Open();
                Both(start);
                var (_, x, y) = Places(w).Single(p => p.What == what);
                var hit = w.HitTest(x, y);
                var box = LookBox(w, hit);
                var theirs = PartLooks.Walk(new(movie.Move, d => movie.P.MouseButton(d), movie.Pass, () => PartLooks.OfMovie(movie.H, box)), x, y, RestX, RestY);
                heights = movie.Heights();
                var ours = PartLooks.Walk(new(own.Move, d => own.P.MouseButton(d), own.Pass, () => hit.Part == QuestSpot.SettingOk && !w.SettingsOpen ? "none" : w.LookOf(hit)), x, y, RestX, RestY);
                string a = PartLooks.Line(theirs), b = PartLooks.Line(ours);
                if (theirs.All(l => l.Look == "none")) apart.Add($"{when} {what}: the movie's part was not found");
                else if (a == b) same++;
                else apart.Add($"{when} {what}:\n  movie  {a}\n  native {b}");
            }
        }
        Action<Journal> List(int tab, int sub) => j => { j.Click(TabX(tab), 80); j.Click(75, SubY(sub)); j.Wheel(RowX, 300, 40); };
        All("in progress", List(0, 1), p => p is not "Close" && !p.StartsWith("Search") && p is not ("Body" or "DragBar" or "ListThumb" or "ListTrack"));
        All("world", List(2, 0), p => p.StartsWith("Row"));
        All("options", j => j.Click(1018, 74), p => p.StartsWith("SettingBox") || p == "SettingOk");
        Assert.That(apart, Is.Empty, $"{same} the same\n" + string.Join("\n", apart));
    }

    /// <summary>What a list that a held arrow scrolls does under the mouse: the rows that come under it stay dark until it moves, the
    /// thumb lights up when the held mouse goes over it.</summary>
    [Test, GameData]
    public void WhatComesUnderTheMouseWhileAnArrowIsHeldLooksAsInTheMovie()
    {
        int rows = Journal.Open(true, false).Native.Window.List.Rows;
        (List<string> Looks, List<int> Steps) Seen(bool native, double x, double y, Func<QuestWindow, QuestHit> which)
        {
            var j = Journal.Open(native, false);
            var w = native ? j.Native.Window : new QuestWindow();
            var seen = new List<string>();
            var steps = new List<int>();
            int First() => native ? w.List.First : (int)Rt.ToNumber(j.H.Get(j.H.Child("m_questList"), "scrollPosition"));
            void See(string step)
            {
                int first = First();
                if (!native) { w.List.SetRows(rows, QuestWindow.ShownRows); w.List.MoveTo(first); }
                string look = native ? w.LookOf(which(w)) : PartLooks.OfMovie(j.H, LookBox(w, which(w)));
                if (seen.Count == 0 || seen[^1] != step + " " + look) seen.Add(step + " " + look);
            }
            j.Move(549, 595);
            j.P.MouseButton(true);
            j.Pass(4);
            j.Move(x, y);
            for (int i = 0, last = First(); i < 120; i++)
            {
                j.Pass(1);
                See("held");
                if (First() != last) { last = First(); steps.Add(i); }
            }
            j.P.MouseButton(false);
            j.Pass(20);                     // what lies under the mouse then the movie lights with its next move, the window at once
            j.Move(x + 2, y);
            j.Pass(20);
            See("moved");
            j.Move(RestX, RestY);
            j.Pass(20);
            See("beside");
            return (seen, steps);
        }
        double thumb = QuestWindow.ListBarY + QuestWindow.ListArrow + QuestWindow.ListTrack / 2;     // half the track, and at the top
        Assert.Multiple(() =>
        {
            foreach (var (what, x, y, which) in new (string, double, double, Func<QuestWindow, QuestHit>)[]
            {
                ("thumb comes", 549, thumb + 6, w => new(QuestSpot.ListThumb)),
                ("thumb met", 549, thumb - 60, w => new(QuestSpot.ListThumb)),
                ("row", RowX, QuestWindow.ListY + 3.5 * QuestWindow.RowHeight, w => new(QuestSpot.Row, w.List.First + 3)),
            })
            {
                var (movie, own) = (Seen(false, x, y, which), Seen(true, x, y, which));
                Assert.That(string.Join(", ", own.Looks), Is.EqualTo(string.Join(", ", movie.Looks)), what);
                Assert.That(movie.Steps, Has.Count.GreaterThan(4), what);
                Assert.That(own.Steps, Is.EqualTo(movie.Steps).Within(2), what + ": the frames of the list's steps");
            }
        });
    }

    /// <summary>With the list's thumb held, what the mouse comes over lights up as in the movie.</summary>
    [Test, GameData]
    public void TheWindowAnswersWhileTheListsThumbIsHeld()
    {
        var plan = Journal.Open(true, false).Native.Window;
        int rows = plan.List.Rows;
        var lines = new List<string>[] { [], [] };
        foreach (bool native in new[] { false, true })
            foreach (var (what, which) in new (string, Func<QuestWindow, QuestHit>)[]
            {
                ("row", w => new(QuestSpot.Row, w.List.First + 3)), ("tab", _ => new(QuestSpot.Tab, 2)), ("list tab", _ => new(QuestSpot.SubTab, 2)),
                ("filter", _ => new(QuestSpot.Filter)), ("up", _ => new(QuestSpot.ListUp)), ("close", _ => new(QuestSpot.Close)),
            })
            {
                var j = Journal.Open(native, false);
                var w = native ? j.Native.Window : new QuestWindow();
                string Look()
                {
                    if (!native) { w.List.SetRows(rows, QuestWindow.ShownRows); w.List.MoveTo((int)Rt.ToNumber(j.H.Get(j.H.Child("m_questList"), "scrollPosition"))); }
                    return native ? w.LookOf(which(w)) : PartLooks.OfMovie(j.H, LookBox(w, which(w)));
                }
                j.Move(549, plan.List.ThumbY + 20);
                j.P.MouseButton(true);
                j.Pass(4);
                if (native) Assert.That(w.List.Dragging, Is.True, "held");
                var b = LookBox(plan, which(plan));
                j.Move(Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
                j.Pass(20);
                string held = Look();
                j.P.MouseButton(false);
                j.Pass(20);
                lines[native ? 1 : 0].Add($"{what}: held {held}, let go {Look()}");
            }
        TestContext.Out.WriteLine(string.Join("\n", lines[0]) + "\n--\n" + string.Join("\n", lines[1]));
        Assert.That(string.Join("\n", lines[1]), Is.EqualTo(string.Join("\n", lines[0])));
    }

    /// <summary>A chapter, tab or list tab that was clicked stays lit with the mouse away; what else is pressed puts the light out or not
    /// as in the movie.</summary>
    [Test, GameData]
    public void WhatWasClickedStaysLitUntilTheMoviesPress()
    {
        var plan = Journal.Open(true, false).Native.Window;
        (string What, Func<QuestWindow, QuestHit> Hit)[] kept = { ("chapter", _ => new(QuestSpot.Row, 0)), ("tab", _ => new(QuestSpot.Tab, 2)), ("list tab", _ => new(QuestSpot.SubTab, 1)) };
        (string What, double X, double Y)[] pressed =
        {
            ("title bar", 500, 22), ("paper", 800, 200), ("below the list", 300, 630), ("no button", 700, 588), ("beside the tabs", 560, 80), ("filter", 549, 113),
            ("list thumb", 549, 200), ("settings", 1018, 74), ("list tab 2", 75, SubY(2)), ("tab 1", TabX(1), 80), ("chapter's box", 400, QuestWindow.ListY + 2.5 * QuestWindow.RowHeight), ("row", 400, QuestWindow.ListY + 1.5 * QuestWindow.RowHeight), ("detail track", 995, 400),
        };
        var lines = new List<string>[] { [], [] };
        foreach (bool native in new[] { false, true })
            foreach (var (what, hit) in kept)
                foreach (var (on, x, y) in pressed)
                {
                    var j = Journal.Open(native, false);
                    var w = native ? j.Native.Window : plan;
                    var b = LookBox(plan, hit(plan));
                    string Look() => native ? w.LookOf(hit(w)) : PartLooks.OfMovie(j.H, b);
                    j.Click(Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
                    j.Move(x, y); j.Pass(20);
                    string away = Look();
                    j.P.MouseButton(true); j.Pass(20);
                    string held = Look();
                    j.P.MouseButton(false); j.Pass(20);
                    lines[native ? 1 : 0].Add($"{what}, {on}: away {away}, held {held}, let go {Look()}");
                }
        Assert.That(string.Join("\n", lines[1]), Is.EqualTo(string.Join("\n", lines[0])), string.Join("\n", lines[1].Zip(lines[0]).Where(l => l.First != l.Second).Select(l => $"  movie  {l.Second}\n  native {l.First}")));
        Assert.That(lines[0], Has.Some.Contains("held up").Or.Some.Contains("held selected_up"));
    }
}
