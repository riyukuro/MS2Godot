using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class ItemEnchantDialogTests
{
    /// <summary>The items' pictures stand where the movie has them.</summary>
    [Test, GameData]
    public void TheBagsPicturesStandWhereTheMoviesDo()
    {
        var r = new Rig(before: x => { for (int i = 5; i < 25; i++) x.Add(i, 3); });
        var (ex, ey) = ((AsDisplayObject)r.Host.Entity).LocalToGlobal(0, 0);
        var movie = new List<(double, double)>();
        void Walk(AsDisplayObject d)
        {
            if (!d.IsVisible) return;
            if (d.name == "m_iconLayer") { var (x, y) = d.LocalToGlobal(0, 0); movie.Add((x - ex, y - ey)); }
            else if (d is AsContainer c) foreach (var k in c.Children) Walk(k);
        }
        Walk((AsDisplayObject)r.Host.Entity);
        Assert.That(movie.Where(p => p.Item1 > EnchantWindow.BagX - 5).Order(), Is.EqualTo(Enumerable.Range(0, EnchantWindow.ShownSlots).Select(i => EnchantWindow.PicturePlace(false, i)).Order()));
    }

    /// <summary>The panel's tooltips keep clear of as much as in the movie. How far down the slot stands is up to the measured lines over it.</summary>
    [Test, GameData]
    public void TheChosenItemsTooltipsStandAsInTheMovie()
    {
        string Of(bool native)
        {
            var r = new Rig(before: x => { for (int i = 5; i < 9; i++) x.Add(i, 3); }, native: native);
            var p = r.Host.Player;
            void Pass(int n) { for (int i = 0; i < n; i++) { p.Tick(); r.N?.Advance(1 / 60.0); } }
            r.Select(5, r.Info(5));
            Pass(200);
            var ext = p.External;
            var said = new List<string>();
            p.External = (what, args) =>
            {
                if (what == "Tooltip" && args[0] is "createTooltip" && args.OfType<AsObject>().Last() is { } at)
                    said.Add(string.Join(",", new[] { "x", "width", "height" }.Select(k => Rt.ToNumber(r.Host.Get(at, k)).ToString("0.##"))));
                return ext(what, args);
            };
            var e = (AsDisplayObject)r.Host.Entity;
            foreach (var (x, y) in new[] { (270.0, 150.0), (30, 60), (270, 300), (30, 60) }) { var (gx, gy) = e.LocalToGlobal(x, y); p.MouseMove(gx, gy); Pass(5); }
            return string.Join(" | ", said);
        }
        string movie = Of(false);
        Assert.That(movie.Split('|'), Has.Length.EqualTo(2));
        Assert.That(Of(true), Is.EqualTo(movie));
    }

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
