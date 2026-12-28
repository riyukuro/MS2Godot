using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class ItemEnchantDialogTests
{
    /// <summary>An item in the bag takes the mouse where the movie's does: from before its picture, over the gap to the next and over the bar's edge.</summary>
    [TestCase(6), TestCase(30), GameData]
    public void TheBagsItemsTakeTheMouseWhereTheMoviesDo(int items)
    {
        (string Name, double X, double Y, double Dx, double Dy, int Steps)[] lines =
        {
            ("first row", EnchantWindow.BagX - 20, EnchantWindow.ItemsY + 30, .5, 0, 560), ("first column", EnchantWindow.BagX + 30, 75, 0, .5, 560),
            ("last column", EnchantWindow.BagX + 219, 75, 0, .5, 560), ("across", EnchantWindow.BagX - 20, 75, .5, .5, 540),
        };
        string Of(bool native)
        {
            var r = new Rig(before: x => { for (int i = 5; i < 5 + items; i++) x.Add(i, 3); }, native: native);
            var p = r.Host.Player;
            string shown = "none";
            var ext = p.External;
            p.External = (what, args) =>
            {
                if (what == "Tooltip")
                    shown = args[0] is "createTooltip" ? string.Join(",", new[] { "x", "y" }.Select(k => Math.Floor(Rt.ToNumber(r.Host.Get(args.OfType<AsObject>().Last(), k)) / EnchantWindow.SlotStep))) : "none";
                return ext(what, args);
            };
            var said = new System.Text.StringBuilder();
            foreach (var l in lines)
            {
                string last = null;
                for (int i = 0; i < l.Steps; i++)
                {
                    var (x, y) = ((AsDisplayObject)r.Host.Entity).LocalToGlobal(l.X + i * l.Dx, l.Y + i * l.Dy);
                    p.MouseMove(x, y);
                    for (int k = 0; k < 2; k++) { p.Tick(); r.N?.Advance(1 / 60.0); }
                    if (shown != last) said.Append($"{l.Name} from {l.X + i * l.Dx:0.#},{l.Y + i * l.Dy:0.#}: {shown}\n");
                    last = shown;
                }
            }
            return said.ToString();
        }
        string movie = Of(false);
        Assert.That(movie.Split('\n'), Has.Length.GreaterThan(10));
        Assert.That(Of(true), Is.EqualTo(movie));
    }
}
