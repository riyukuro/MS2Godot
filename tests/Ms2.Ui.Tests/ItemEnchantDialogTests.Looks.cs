using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Ms2.Net.Packets;
using Ms2.Ui.Items;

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
        r.Select(5, r.Info(5, resultCount: 1));     // the pieces it takes show below
        for (int i = 0; i < 200; i++) r.Host.Player.Tick();
        Walk((AsDisplayObject)r.Host.Entity);
        Assert.That(movie.Where(p => p.Item1 > EnchantWindow.BagX - 5).Order(), Is.EqualTo(new[] { false, true }
            .SelectMany(catalysts => Enumerable.Range(0, EnchantWindow.ShownSlots).Select(i => EnchantWindow.PicturePlace(catalysts, i))).Order()));
    }

    /// <summary>The panel's tooltips keep clear of as much as in the movie. How far down the slot stands is up to the measured lines over it.</summary>
    [Test, GameData]
    public void TheChosenItemsTooltipsStandAsInTheMovie()
    {
        var slots = new List<(double, double)>();     // the ones in the list, as the native window places them
        string Of(bool native)
        {
            var r = new Rig(before: x => { for (int i = 5; i < 9; i++) x.Add(i, 3); }, native: native);
            var p = r.Host.Player;
            void Pass(int n) { for (int i = 0; i < n; i++) { p.Tick(); r.N?.Advance(1 / 60.0); } }
            int first = ItemTags.ByName("Onix"), second = ItemTags.ByName("ChaosOnix");
            r.Select(5, r.Info(5, ing: new[] { new EnchantIngredient(0, first, 40), new EnchantIngredient(0, second, 2) }));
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
            var over = new List<(double X, double Y)> { (270, 150), (30, 60) };
            if (r.N?.Window is { } w)
                for (int i = -1; i < w.Rows.Ingredients; i++)
                {
                    var (x, y) = w.PlaceOf(i < 0 ? new(EnchantPart.Equip) : new(EnchantPart.Ingredient, i));
                    slots.Add((x + 30, y + 30));
                }
            foreach (var at in slots) { over.Add(at); over.Add((30, 60)); }
            foreach (var (x, y) in over) { var (gx, gy) = e.LocalToGlobal(x, y); p.MouseMove(gx, gy); Pass(5); }
            return string.Join(" | ", said);
        }
        string own = Of(true), movie = Of(false);
        Assert.That(slots, Has.Count.EqualTo(3));
        Assert.That(movie.Split('|'), Has.Length.EqualTo(1 + slots.Count));
        Assert.That(own, Is.EqualTo(movie));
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
