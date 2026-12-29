using System.Text.RegularExpressions;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Tests;

/// <summary>How a part of a window looks (up, over, down, and each of them chosen) while the mouse comes, presses, leaves with the
/// button held, comes back, clicks and clicks again.</summary>
static partial class PartLooks
{
    [GeneratedRegex("^(selected_)?(up|over|down|release|disabled)$")] private static partial Regex StateName();

    /// <summary>What a mouse and a clock do to a window, in the window's own units.</summary>
    public sealed record Side(Action<double, double> Move, Action<bool> Button, Action<int> Pass, Func<string> Look);

    /// <summary>The state of the movie's part in a box: the widest thing with such a state that stands there and is at most
    /// <paramref name="room"/> larger on each side (a light round it counts). The film of a release ends in the light of the mouse.</summary>
    /// <param name="on">What the part stands on when it is not the window itself: an open list is the stage's.</param>
    public static string OfMovie(UiHost h, (double X, double Y, double Width, double Height) b, double room = 12, AsDisplayObject on = null)
    {
        var entity = (AsDisplayObject)h.Entity;
        var (best, wide) = ("none", 0.0);
        void Walk(AsDisplayObject d)
        {
            if (!d.IsVisible) return;
            if (d is AsMovieClip m && StateName().IsMatch(m.currentLabel ?? "") && h.Invoke(d, "getBounds", entity) is { } r)
            {
                double N(string name) => Rt.ToNumber(h.Get(r, name));
                double x = N("x"), w = N("width"), y = N("y") + N("height") / 2;
                if (x > b.X - room && x < b.X + b.Width / 2 && x + w < b.X + b.Width + room && y > b.Y && y < b.Y + b.Height && w > wide) (best, wide) = (m.currentLabel.Replace("release", "over"), w);
            }
            if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Walk(k);
        }
        Walk(on ?? entity);
        return best;
    }

    /// <summary>The looks of the part at a place, one for each step; the mouse rests at another place in between.</summary>
    public static List<(string Step, string Look)> Walk(Side s, double x, double y, double restX, double restY)
    {
        var looks = new List<(string, string)>();
        void Do(string step, Action act, int pass) { act(); s.Pass(pass); looks.Add((step, s.Look())); }
        Do("rest", () => s.Move(restX, restY), 20);
        Do("over", () => s.Move(x, y), 20);
        Do("held", () => s.Button(true), 5);
        Do("held beside", () => s.Move(restX, restY), 5);
        Do("held back", () => s.Move(x, y), 5);
        Do("clicked", () => s.Button(false), 30);
        Do("moved on it", () => s.Move(x + 2, y), 5);
        Do("held again", () => s.Button(true), 5);
        Do("clicked again", () => s.Button(false), 30);
        s.Move(x, y);                                              // two clicks at one pixel are a double click
        Do("third", () => { s.Button(true); s.Pass(5); s.Button(false); }, 30);
        Do("beside", () => s.Move(restX, restY), 5);
        Do("back", () => s.Move(x, y), 5);
        Do("out", () => s.Move(restX, restY), 5);
        return looks;
    }

    public static string Line(IEnumerable<(string Step, string Look)> looks) => string.Join(", ", looks.Select(l => l.Step + " " + l.Look));
}
