using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A held mouse button and the tooltips, played on the movie and on the native window: what shows while the mouse goes
/// between two parts with the button down.</summary>
static class HeldTooltips
{
    /// <summary>After each step of each walk: the tooltip that shows (its part's width) and how often one was asked for.</summary>
    /// <param name="pass">Lets so many frames pass.</param>
    /// <param name="walks">Each from one part to another, both as places in the window.</param>
    public static List<string> Walk(UiHost h, AsDisplayObject window, Action<int> pass, params (string Name, (double X, double Y) From, (double X, double Y) To)[] walks)
    {
        var p = h.Player;
        string shown = "none", asked = "";
        var ext = p.External;
        p.External = (what, args) =>
        {
            if (what == "Tooltip")
            {
                shown = "none";
                if (args[0] is "createTooltip") { shown = $"{Rt.ToNumber(h.Get(args.OfType<AsObject>().Last(), "width")):0} wide"; asked += "+"; }
            }
            return ext(what, args);
        };
        var steps = new List<string>();
        void To((double X, double Y) at) { var (x, y) = window.LocalToGlobal(at.X, at.Y); p.MouseMove(x, y); p.MouseMove(x + 1, y); }
        foreach (var (name, from, to) in walks)
        {
            void Say(string what) { pass(15); steps.Add($"{name}, {what}: {shown} {asked}"); asked = ""; }
            p.MouseMove(1, 1); pass(5); asked = "";
            To(from); Say("on it");
            p.MouseButton(true); Say("pressed");
            To(to); Say("moved to the other");
            To(from); Say("back");
            To(to); Say("on the other again");
            p.MouseButton(false); Say("let go");
            p.MouseMove(1, 1); pass(5);
        }
        p.External = ext;
        return steps;
    }
}
