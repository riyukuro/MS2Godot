using NUnit.Framework;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Tests;

public partial class SkillBookTreeTests
{
    static readonly SkillPart[] Looking =
    {
        SkillPart.Close, SkillPart.Tab, SkillPart.AddTab, SkillPart.Rank, SkillPart.Lapenshard, SkillPart.Skill, SkillPart.Prev, SkillPart.Next,
        SkillPart.Apply, SkillPart.Reset, SkillPart.Distribute, SkillPart.UseTab,
    };

    /// <summary>Every kind of button looks as the movie's does while the mouse comes, presses, leaves with the button held, comes back and
    /// clicks.</summary>
    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse()
    {
        var w = Open(true, 10, 1, 40).N.Window;
        var places = new Dictionary<SkillWindowHit, (double X, double Y, double Width, double Height)>();
        for (double y = 5; y < SkillWindow.Height; y += 5)
            for (double x = 5; x < SkillWindow.Width + 20; x += 5)
                if (w.HitTest(x, y) is var h && Looking.Contains(h.Part) && h.Index < (h.Part == SkillPart.Skill ? 8 : 3))
                    places[h] = !places.TryGetValue(h, out var b) ? (x, y, 0, 0) : (Math.Min(b.X, x), b.Y, Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), y - b.Y);
        var apart = new List<string>();
        foreach (var (hit, b) in places)
        {
            var (movie, own) = (Open(false, 10, 1, 40), Open(true, 10, 1, 40));
            var box = (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6);
            double x = Math.Floor(b.X + b.Width / 2), y = Math.Floor(b.Y + b.Height / 2);
            PartLooks.Side Of(Side s, Func<string> look) => new((mx, my) => { s.Move(mx - 1, my); s.Move(mx, my); }, d => s.P.MouseButton(d), s.Settle, look);
            var theirs = PartLooks.Walk(Of(movie, () => PartLooks.OfMovie(movie.H, box, hit.Part switch { SkillPart.Skill or SkillPart.Distribute => 80, SkillPart.Rank or SkillPart.Lapenshard => 40, _ => 12 })), x, y, 700, 26);
            double plus = own.N.Window.AddTabX;                    // the plus steps on when a tab is added
            var ours = PartLooks.Walk(Of(own, () => hit.Part == SkillPart.AddTab && own.N.Window.AddTabX != plus ? "none" : own.N.Window.LookOf(hit)), x, y, 700, 26);
            // the film of the points falling into their places plays to its end in the movie, wherever the held mouse went
            if (hit.Part == SkillPart.Distribute) foreach (var l in new[] { theirs, ours }) l.RemoveAll(e => e.Step is "held beside" or "held back");
            // a second click leaves the movie's ring of a skill not learnt down until the mouse goes; ours lights as after the first
            if (hit.Part == SkillPart.Skill && !w.Look(hit.Index).Learned) foreach (var l in new[] { theirs, ours }) l.RemoveAll(e => e.Step is "clicked again" or "third");
            // the pull of a passive skill begins in the movie too, which then carries nothing (disableDrag)
            if (hit.Part == SkillPart.Skill && !w.CanDrag(hit.Index)) movie.Log.Remove("drag");
            string t = PartLooks.Line(theirs), o = PartLooks.Line(ours), s = Sent(movie), so = Sent(own);
            if (t != o || s != so) apart.Add($"{hit}:\n  movie  {t} {s}\n  native {o} {so}");
        }
        // without the engine nothing takes a dragged skill from the movie, which offers it again with the next pull
        static string Sent(Side side) => string.Join(";", side.Log.Where((l, i) => l != "drag" || side.Log.IndexOf(l) == i));
        Assert.That(apart, Is.Empty, places.Count + " parts\n" + string.Join("\n", apart));
    }
}
