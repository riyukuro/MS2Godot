using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Clicks on a window's buttons, played on the movie and on the native window: which button takes no click for a while after one.</summary>
static class ButtonRest
{
    /// <summary>What each click of a button asked for: one at once, one a half second later and one after another second.</summary>
    /// <param name="places">The buttons, each with a point on it and the call its click makes.</param>
    public static List<string> Walk(Player p, Action<int> pass, IEnumerable<(string Name, Func<(double X, double Y)> At, string Callback)> places)
    {
        var said = new List<string>();
        var asked = new List<string>();
        p.External = (_, args) => { asked.AddRange(args.Take(2).OfType<string>()); return null; };
        foreach (var (name, at, callback) in places)
        {
            var counts = new List<int>();
            void Click()
            {
                asked.Clear();
                p.MouseButton(true); pass(2);
                p.MouseButton(false); pass(2);
                counts.Add(asked.Count(a => a.Equals(callback, StringComparison.OrdinalIgnoreCase)));
            }
            var (x, y) = at();
            p.MouseMove(x, y); pass(2);
            p.MouseMove(x + 1, y); pass(2);
            Click(); pass(26);
            Click(); pass(56);
            Click(); pass(90);
            p.MouseMove(1, 1); pass(2);
            said.Add($"{name}: {string.Join(" ", counts)}");
        }
        return said;
    }
}
