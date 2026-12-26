using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

// each condition of the phone's palette by itself: what a tap, a late answer or a change from outside must not do
public partial class UgcCubePaletteDialogTests
{
    static void Take(PhoneRig r, int row) { r.C.OnCallback("onItemChange", new object[] { row }); r.Answer(); }

    static UgcCube Priced(PhoneRig r, int skip = 0) =>
        r.C.Holder.Cubes.Skip(1).Where(x => x.Buyable && !x.IsLocked && x.SalePrice > 1 && x.PriceCount == 1 && x.OwnedCount == 0).Skip(skip).First();

    static string[] Words(PhoneArea a) => a.Parts.Concat(a.List?.Parts ?? new()).SelectMany(p => p.Texts).Select(t => t.Text).ToArray();

    /// <summary>Goes through the types until the list has such a piece, and takes it.</summary>
    static UgcCube TakeOneOf(PhoneRig r, Func<UgcCube, bool> which)
    {
        foreach (var t in r.C.Types.ToList())
        {
            if ((t.Id, t.Box) != (r.C.Filter.Category, r.C.Filter.Box)) r.C.OnCallback("onCubeTypeChange", new object[] { (uint)t.Id, (uint)t.Box });
            r.Answer();
            if (r.C.Holder.Cubes.FirstOrDefault(which) is not { } c) continue;
            Take(r, c.Index - 1);
            return r.C.Holder.Selected;
        }
        Assert.Fail("no such piece");
        return null;
    }

    /// <summary>Another order, in which the row has another piece.</summary>
    static void Turn(PhoneRig r, int row)
    {
        int was = r.C.Holder.Cubes[row].ItemId;
        foreach (var sort in r.C.Sorts.ToList())
        {
            r.C.OnCallback("onSortCategoryChange", new object[] { (uint)sort.Id });
            for (int i = 0; i < 20 && r.C.FocusActive; i++) { r.R.Now += 50; r.C.Tick(); }
            if (r.C.Holder.Cubes[row].ItemId != was) return;
        }
        Assert.Fail("no other order");
    }

    static int DesignId() => Enumerable.Range(50000000, 1000000).First(id => Data().Item3.Items.Get(id) is { HasCubeTextureMesh: true } d && d.InstallAsset is { Length: > 0 });

    static void Store(PhoneRig r, int id, long uid, UgcLook look = null, int amount = 1) => r.R.Ctx.Stock.Apply(new FurnishingStorage(3, 1, id, uid, 1, 0,
        new EquipItem { Id = id, Uid = uid, Rarity = 1, Amount = amount, HasUgc = look != null, Ugc = look }, 0));

    [Test, GameData]
    public void OnAPhoneATappedPieceIsMarkedBeforeTheAnswer()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Tap(r.W.Goods, "piece 3");
        Assert.That((r.Find(r.W.Goods, "piece 3").Chosen, r.Find(r.W.Goods, "piece 0").Chosen), Is.EqualTo((true, false)));
    }

    /// <summary>The list and the details are another piece's while the finger is down: its lifting does nothing.</summary>
    [Test, GameData]
    public void OnAPhoneAFingerLiftedFromAnotherPieceDoesNothing()
    {
        var r = new PhoneRig();
        int previews = 0;
        (r.C.PreviewHudOn, r.C.OpenPreview) = (() => true, _ => previews++);
        r.W.OpenList(true);
        (double, double) Middle(PhoneArea a, string name)
        {
            var p = r.Find(a, name);
            var b = a.Parts.Contains(p) ? p.Box : p.Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset);
            return (b.X + b.W / 2.0, b.Y + b.H / 2.0);
        }
        var (x, y) = Middle(r.W.Goods, "piece 3");
        int was = r.C.Holder.Cubes[3].ItemId;
        r.W.MouseDown(x, y);
        Turn(r, 3);
        r.Answer();
        Assert.That(r.C.Holder.Cubes[3].ItemId, Is.Not.EqualTo(was));
        int row = r.C.ShownRow;
        r.Lift((x, y));
        Assert.That((r.R.Sent.Count, r.C.ShownRow), Is.EqualTo((0, row)));

        (x, y) = Middle(r.W.Details, "preview");
        r.W.MouseDown(x, y);
        Take(r, 4);
        Assert.That(Middle(r.W.Details, "preview"), Is.EqualTo((x, y)));
        r.Lift((x, y));
        Assert.That(previews, Is.Zero, "another piece's button");
        r.Wait();
        r.W.MouseDown(x, y);
        r.Lift((x, y));
        Assert.That(previews, Is.EqualTo(1));
    }

    [Test, GameData]
    public void OnAPhoneThePreviewsButtonIsThereOnlyForItsOwnRow()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Wait();
        Assert.That(r.Find(r.W.Details, "preview"), Is.Null, "the preview is off");
        r = new PhoneRig();
        r.C.PreviewHudOn = () => true;
        r.W.OpenList(true);
        Take(r, 3);
        Assert.That(r.Find(r.W.Details, "preview"), Is.Not.Null);
        Assert.That(r.Find(r.W.Details, "design"), Is.Null, "nothing to draw on it");
        var before = r.C.Preview;
        Turn(r, 3);
        r.W.MarkAll();
        r.W.Settle();
        Assert.That(r.C.Preview?.Cube, Is.SameAs(before?.Cube));
        Assert.That(r.C.Holder.Cubes[3].ItemId, Is.Not.EqualTo(before?.Cube.ItemId));
        Assert.That(r.Find(r.W.Details, "preview"), Is.Null, "its row is another piece's now");
    }

    /// <summary>The list gives way to the drawing window, and only when that came.</summary>
    [Test, GameData]
    public void OnAPhoneADesignClosesTheListForItsWindow([Values] bool comes)
    {
        var r = new PhoneRig();
        bool drawing = false;
        int asked = 0;
        (r.C.EditDialogOpen, r.C.OpenEditDialog) = (() => drawing, _ => { asked++; drawing = comes; });
        Store(r, DesignId(), 0x55);
        TakeOneOf(r, UgcCubePaletteDialogController.IsDesign);
        r.W.OpenList(true);
        r.Wait();
        r.Tap(r.W.Details, "design");
        Assert.That((asked, r.W.Open), Is.EqualTo((1, !comes)));
    }

    /// <summary>Only an own drawn piece can be destroyed, and the button destroys the one that the details show.</summary>
    [Test, GameData]
    public void OnAPhoneOnlyTheShownDrawnPieceIsDestroyed()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Wait();
        Assert.That(r.Find(r.W.Details, "destroy"), Is.Null, "not an own one");
        int id = DesignId();
        foreach (long uid in new[] { 0x55L, 0x56L }) Store(r, id, uid, new UgcLook { Uid = uid + 0x1000, ItemName = "a" + uid });
        TakeOneOf(r, c => c.InstanceId == 0x55);
        var (a, b) = (r.C.Holder.FindByInstanceId(0x55), r.C.Holder.FindByInstanceId(0x56));
        Assert.That((a, b), Is.Not.EqualTo(((UgcCube)null, (UgcCube)null)));
        Take(r, a.Index - 1);
        Assert.That(r.C.Preview?.Cube.InstanceId, Is.EqualTo(0x55L));
        Assert.That(r.Find(r.W.Details, "destroy"), Is.Not.Null);
        r.C.Holder.SelectByInstanceId(0x56);
        r.Tap(r.W.Details, "destroy");
        Assert.That(r.R.Boxes, Is.Empty, "the details show another one than the chosen");
        r.C.Holder.SelectByInstanceId(0x55);
        r.Tap(r.W.Details, "destroy");
        Assert.That(r.R.Boxes, Has.Count.EqualTo(1));
    }

    /// <summary>A price above the player's money is red, and white again when the money came.</summary>
    [Test, GameData]
    public void OnAPhoneThePriceSaysWhetherTheMoneyIsThere()
    {
        var r = new PhoneRig();
        var cube = Priced(r);
        var player = r.R.Host.Model.Player;
        player.Mesos = cube.SalePrice - 1;
        Take(r, cube.Index - 1);
        r.W.OpenList(true);
        r.Wait();
        bool Red() => r.Find(r.W.Details, "price").Texts.Any(t => t.Color == PhoneKit.Bad);
        Assert.That(Red(), Is.True);
        player.Mesos = cube.SalePrice;
        for (int i = 0; i < 6; i++) r.Frame(0.1);
        Assert.That(Red(), Is.False);
    }

    [Test, GameData]
    public void OnAPhoneTheOldPriceStandsOnlyInASale([Values] bool sale)
    {
        var r = new PhoneRig(before: x => x.Ctx.SalePrice = row => sale ? row.Price / 2 : row.Price);
        var cube = Priced(r);
        Take(r, cube.Index - 1);
        r.W.OpenList(true);
        r.Wait();
        Assert.That(r.Find(r.W.Details, "price"), Is.Not.Null);
        Assert.That(r.Find(r.W.Details, "price before") != null, Is.EqualTo(sale));
    }

    /// <summary>While own ones are left the strip counts them; when all are placed the next one costs something, and it says what.</summary>
    [Test, GameData]
    public void OnAPhoneTheStripNamesThePriceWhenNoOwnOneIsLeft([Values] bool left)
    {
        var r = new PhoneRig();
        var cube = Priced(r);
        int id = cube.ItemId, row = cube.Index - 1;
        r.R.Ctx.Stock.Apply(new FurnishingInventory(1, id, 0x66, 1, false, null, 1));
        if (left) Store(r, id, 0x55, amount: 2);
        Take(r, row);
        var counts = r.C.PreviewOf(r.C.Holder.Selected, 0);
        Assert.That((r.C.Holder.Selected.ItemId, counts.Placed > 0, counts.Have - counts.Placed > 0), Is.EqualTo((id, true, left)));
        var hand = r.Find(r.W.Strip, "hand");
        Assert.That((hand.Texts[^1].Color == PhoneKit.Gold, hand.Icons.Count > 0), Is.EqualTo((left, !left)), hand.Texts[^1].Text);
    }

    /// <summary>With the red merets on they pay for what costs merets.</summary>
    [Test, GameData]
    public void OnAPhoneRedMeretsPayForAMeretPiece([Values] bool red)
    {
        var r = new PhoneRig(before: x => x.Ctx.RedMerat = () => red);
        var cube = TakeOneOf(r, c => c.Buyable && !c.IsLocked && c.PriceCount == 3 && c.SalePrice > 0);
        r.R.Host.Model.Player.RedMerat = cube.SalePrice;
        r.W.OpenList(true);
        r.Wait();
        Assert.That(r.Find(r.W.Details, "price").Texts.Any(t => t.Color == PhoneKit.Bad), Is.EqualTo(!red));
    }

    [Test, GameData]
    public void OnAPhoneTheStripGivesWay()
    {
        var r = new PhoneRig();
        r.W.Away = true;
        Assert.That(r.W.Strip.Hidden, Is.True);
        r.W.Away = false;
        Assert.That(r.W.Strip.Hidden, Is.False);
    }

    /// <summary>What is chosen already stays as it is under a second tap: neither the first category nor the first piece comes back.</summary>
    [Test, GameData]
    public void OnAPhoneTheChosenTypeAndCategoryAreNoChoice()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        int second = r.C.SubCategories[1].Id;
        r.Tap(r.W.Categories, "category " + second);
        r.Answer();
        Assert.That(r.C.Holder.Cubes, Has.Count.GreaterThan(2));
        Take(r, 2);
        foreach (var (area, name) in new[] { (r.W.Categories, "category " + second), (r.W.Types, "type " + r.C.Filter.Category) })
        {
            r.Tap(area, name);
            r.Wait();
            Assert.That((r.C.Filter.Tag, r.C.ShownRow, r.R.Sent.Count), Is.EqualTo((second, 2, 0)), name);
        }
    }

    /// <summary>The closed list opens again at the piece that came into the hand meanwhile.</summary>
    [Test, GameData]
    public void OnAPhoneTheListOpensAtThePieceInTheHand()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Wait();
        r.W.OpenList(false);
        int row = r.C.Holder.Cubes.Count - 1;
        Take(r, row);
        r.W.OpenList(true);
        var list = r.W.Goods.List;
        var card = r.Find(r.W.Goods, "piece " + row);
        Assert.That(card, Is.Not.Null);
        Assert.That(card.Box.Y >= list.Scroll.Offset && card.Box.Bottom <= list.Scroll.Offset + list.View.H, Is.True, $"{card.Box} at {list.Scroll.Offset} of {list.View}");
        // scrolled away and closed: the next opening has it in sight again
        list.Scroll.Jump(0);
        r.W.OpenList(false);
        r.W.OpenList(true);
        r.W.Settle();
        Assert.That(list.Scroll.Offset, Is.GreaterThan(0));
    }

    /// <summary>An open menu names choices of the row as it was: it goes with the list, and with a change of the row.</summary>
    [Test, GameData]
    public void OnAPhoneAMenuGoesWithWhatItChooses()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Tap(r.W.Filters, "order");
        Assert.That(r.W.Popup.Hidden, Is.False);
        r.C.OnCallback("onCubeTypeChange", new object[] { (uint)r.C.Types[1].Id, (uint)r.C.Types[1].Box });
        Assert.That(r.W.Popup.Hidden, Is.True, "the row changed");
        r.C.OnCallback("onCubeTypeChange", new object[] { (uint)r.C.Types[0].Id, (uint)r.C.Types[0].Box });
        r.Tap(r.W.Filters, "order");
        Assert.That(r.W.Popup.Hidden, Is.False);
        r.W.OpenList(false);
        Assert.That(r.W.Popup.Hidden, Is.True, "the list closed");
    }

    /// <summary>The Enter key searches as in the movie: it opens the closed list with the field, and the second one takes the text over.</summary>
    [Test, GameData]
    public void OnAPhoneTheKeyOfTheSearchOpensTheList()
    {
        var r = new PhoneRig();
        r.C.EnterKey();
        Assert.That((r.W.Open, r.W.Searching), Is.EqualTo((true, true)));
        string word = r.C.Holder.Cubes[4].Name;
        r.Shown.Search.text = word;
        r.W.SearchTyped(word);
        r.C.EnterKey();
        Assert.That((r.W.Open, r.W.Searching, r.C.Filter.Text), Is.EqualTo((true, false, word)));
        r.Wait();
        r.C.EnterKey();
        r.C.EnterKey();
        Assert.That(r.C.FocusActive, Is.True, "the second Enter reads the list again, also with the same text");
        r.C.EnterKey();
        r.W.OpenList(false);
        Assert.That((r.W.Open, r.W.Searching), Is.EqualTo((false, false)), "closed, it holds no keyboard");
    }

    /// <summary>A text set from outside is shown; letters that are being written are not taken away by a list that is read again.</summary>
    [Test, GameData]
    public void OnAPhoneTheSearchFieldFollowsTheFilter()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.C.SetSearchText("b");
        r.Wait();
        Assert.That(r.W.SearchText, Is.EqualTo("b"));
        r.W.SearchFocusChanged(true);
        r.W.SearchTyped("bc");
        r.C.Refresh(7);
        r.C.Tick();
        Assert.That((r.W.SearchText, r.C.Filter.Text), Is.EqualTo(("bc", "b")));
    }

    [Test, GameData]
    public void OnAPhoneNothingFoundIsSaidWhenItIsKnown()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.C.SetSearchText("\u0001");
        r.Wait();
        Assert.That((r.C.Holder.Cubes.Count, r.C.FocusActive), Is.EqualTo((0, false)));
        Assert.That(Words(r.W.Goods), Is.Not.Empty);
        r.C.SetSearchText("");
        r.W.MarkAll();
        r.W.Settle();
        Assert.That((r.C.Holder.Cubes.Count, r.C.FocusActive, Words(r.W.Goods).Length), Is.EqualTo((0, true, 0)), "the list is still to be read");
    }

    /// <summary>The strip's pieces go through the filters that show, but not through the search; the one in the hand is not among them.</summary>
    [Test, GameData]
    public void OnAPhoneThePiecesPlacedLastFollowTheFilters()
    {
        var r = new PhoneRig();
        var ids = new List<int>();
        foreach (int row in new[] { 5, 6, 7 })
        {
            Take(r, row);
            ids.Add(r.C.Holder.Selected.ItemId);
            r.C.Install();
        }
        r.Tap(r.W.Strip, "recent 0");
        r.Answer();
        Assert.That(r.C.Holder.Selected.ItemId, Is.EqualTo(ids[1]));
        Assert.That(new[] { r.Find(r.W.Strip, "recent 0")?.Key, r.Find(r.W.Strip, "recent 1")?.Key, r.Find(r.W.Strip, "recent 2")?.Key },
            Is.EqualTo(new[] { ids[2].ToString(), ids[0].ToString(), null }));
        r.C.SetSearchText("\u0001");
        Assert.That(r.C.Recent().Select(c => c.ItemId), Is.EqualTo(Enumerable.Reverse(ids)), "a search is the list's");
        r.C.SetSearchText("");
        r.C.OnCallback("onOwnershipCube", new object[] { true });
        Assert.That(r.C.Recent(), Is.Empty, "nobody owns one");
    }

    /// <summary>With nothing in the hand the piece that was placed is offered at once.</summary>
    [Test, GameData]
    public void OnAPhoneAPlacedPieceIsOfferedWithNothingInTheHand()
    {
        var r = new PhoneRig();
        Take(r, 5);
        string id = r.C.Holder.Selected.ItemId.ToString();
        r.C.Holder.SelectByInstanceId(-1);
        r.W.Tick(0.016);
        Assert.That((r.C.Holder.Selected, r.Find(r.W.Strip, "recent 0")), Is.EqualTo(((UgcCube)null, (PhonePart)null)));
        r.C.Install();
        Assert.That(r.Find(r.W.Strip, "recent 0")?.Key, Is.EqualTo(id));
    }

    /// <summary>One placed before is taken out of the recent box also when a search hides it there, with one request; a dead player takes none.</summary>
    [Test, GameData]
    public void OnAPhoneAPiecePlacedBeforeIsFoundBehindASearch()
    {
        var r = new PhoneRig();
        var ids = new List<int>();
        foreach (int row in new[] { 5, 6, 7 })
        {
            Take(r, row);
            ids.Add(r.C.Holder.Selected.ItemId);
            r.C.Install();
        }
        var box = r.C.Types.First(t => t.Box == CubePalette.RecentBox);
        r.C.OnCallback("onCubeTypeChange", new object[] { (uint)box.Id, (uint)box.Box });
        r.Answer();
        string text = r.C.Holder.FindByItemId(ids[2]).Name;
        r.C.SetSearchText(text);
        r.Answer();
        Assert.That(r.C.Holder.FindByItemId(ids[0]), Is.Null);
        bool dead = true;
        r.C.Dead = () => dead;
        r.C.PickRecent(ids[0]);
        Assert.That((r.C.Filter.Text, r.R.Sent.Count), Is.EqualTo((text, 0)), "dead");
        dead = false;
        r.C.PickRecent(ids[0]);
        r.C.Tick();
        Assert.That((r.C.Filter.Text, r.R.Sent.Count), Is.EqualTo(("", 1)));
        r.Answer();
        Assert.That((r.C.Filter.Box, r.C.Holder.Selected.ItemId), Is.EqualTo((CubePalette.RecentBox, ids[0])));
    }

    /// <summary>The guide's arrow points at the type's cell where it is on the screen, and at nothing for a type that a helper has not
    /// or while the list is closed: its words would lie on the name of the piece in the strip.</summary>
    [Test, GameData]
    public void OnAPhoneTheGuidesArrowPointsAtTheType()
    {
        var r = new PhoneRig();
        int type = r.C.Types[2].Id;
        Assert.That(r.C.GetCubeTypeRowPosition(type), Is.Null, "the list is closed");
        r.W.OpenList(true);
        var at = r.W.TypeAt(type).Value;
        r.W.MouseDown(at.X, at.Y);
        r.Lift(at);
        Assert.That(r.C.Filter.Category, Is.EqualTo(type));

        var guest = new PhoneRig(guest: true);
        var own = r.C.Types.Select(t => t.Id).Except(guest.C.Types.Select(t => t.Id)).ToList();
        Assert.That(own, Is.Not.Empty);
        r.W.OpenList(true);
        guest.W.OpenList(true);
        foreach (int t in own)
        {
            Assert.That((r.C.GetCubeTypeRowPosition(t) != null, guest.C.GetCubeTypeRowPosition(t)), Is.EqualTo((true, ((double, double)?)null)), "type " + t);
        }
    }

    /// <summary>A tap on the strip leaves the window over it in front; one in the open list brings that in front.</summary>
    [Test, GameData]
    public void OnAPhoneTheStripComesInFrontOfNothing()
    {
        var r = new PhoneRig();
        var model = r.R.Host.Model;
        void Down()
        {
            model.TopLayer = "another";
            r.R.P.Call(r.R.Host.Entity, "dispatchEvent", new object[] { r.R.P.RT.GetClass("flash.events.MouseEvent").Construct("mouseDown", true, false) });
            r.R.P.Tick();
        }
        Down();
        Assert.That(model.TopLayer, Is.EqualTo("another"));
        r.W.OpenList(true);
        Down();
        Assert.That(model.TopLayer, Is.EqualTo(r.R.Host.Id));
    }

    /// <summary>The window made for a turned screen has the controller before the old one is let go.</summary>
    [Test, GameData]
    public void OnAPhoneTheOldWindowTakesNothingFromTheNewOne()
    {
        var r = new PhoneRig();
        var next = new PhoneFurnitureHost(r.C, new PhoneFurnitureWindow(new PhoneKit(new PhoneMetrics(FurnitureScreens[1], PhoneFurnitureWindow.LayoutWidth), new PhonePartsTests.Letters()), r.C), 1280, 720);
        r.Shown.Release();
        Assert.That(r.C.Native, Is.SameAs(next));
        Assert.That((r.C.BackInside, r.C.TypePlace), Is.Not.EqualTo(((Func<bool>)null, (Func<int, (double, double)?>)null)));
        next.Release();
        Assert.That(r.C.Native, Is.Null);
    }
}
