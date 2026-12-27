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
}
