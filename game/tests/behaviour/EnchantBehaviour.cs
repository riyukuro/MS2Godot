using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The enchant window over 22 pieces of gear and 18 catalysts; the server's answers come as steps.</summary>
public sealed class EnchantBehaviour : BehaviourWindow
{
    static readonly int[] Kinds = { 150, 130, 114, 153, 115, 113, 117, 116, 155, 122, 151, 131 }, Stats = { 1, 26, 27, 28 };
    static readonly string[] Tags = { "Onix", "ChaosOnix", "CrystalPiece" };

    ItemEnchantDialogController Enchant => Field<ItemEnchantDialogController>("itemEnchant");
    EnchantWindow Win => Enchant?.Native as EnchantWindow;
    GameTables Tables => Field<UiModel>("hudModel").Tables;
    readonly Dictionary<long, Item> bag = new();
    ItemEnchantBook book;
    int[] gear;
    (int Id, int Tag)[] ingredients;

    public override MovieDialog Dialog => Field<MovieDialog>("itemEnchantMovie");
    public override IEnumerable<object> Askers => new object[] { Enchant, book };
    /// <summary>What ties the window to its book: noted elsewhere, by what the window does then.</summary>
    public override ICollection<string> Ignored => new[] { "Unloaded", "Closed", "Gone", "CloseRequested", "SlotReset", "Changed", "Result", "Reward", "Applied" };
    /// <summary>The lines of the panel stand where the item's costs leave them.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        if (Field<Task>("enchantArtStarted") == null) Call("PrepareEnchantArt");
        if (Field<Task>("enchantArtStarted") is { } art) await art;
        gear = Kinds.SelectMany(kind => Enumerable.Range(kind * 100000, 5000).Where(id => Tables.Items.Get(id) is { }
            && Item.Create(Tables.Items, id, 1) is { } item && Tables.ItemOptions.InEnchantLimit(item) && !string.IsNullOrEmpty(Tables.ItemName(id))).Take(2)).ToArray();
        ingredients = Tags.Select(t => (EnchantWindowDriver.FirstTagged(Tables, t), (int)ItemTags.ByName(t))).Where(i => i.Item1 > 0).ToArray();
    }

    void Lay(long uid, int id, int level, int rank)
    {
        var item = Item.Create(Tables.Items, id, 1);
        (item.Uid, item.EnchantLevel, item.Rarity) = (uid, level, rank);
        item.Record = Worn(item, level);
        bag[uid] = item;
    }

    static EquipItem Worn(Item item, int level)
    {
        var worn = new EquipItem { Id = item.ItemId, Uid = item.Uid, Rarity = item.Rarity };
        (worn.Enchant.Level, worn.Enchant.Version) = (level, 1);
        foreach (int stat in Stats) worn.Options.Stat[0][stat] = 200;
        return worn;
    }

    public override void Fresh()
    {
        bag.Clear();
        for (int i = 0; i < 22; i++) Lay(1 + i, gear[i % gear.Length], i % 15, 1 + i % 6);
        for (int i = 0; i < 18; i++) Lay(1001 + i, gear[0], 0, 1);
        book = new ItemEnchantBook { Find = u => bag.GetValueOrDefault(u), CanEnchantItem = _ => true, IsGms2 = Tables.Locale == "NA" };
        // (no sign from the server: a wait ends with the script's answer only, however long a step takes)
        book.SetModeByName("");
    }

    public override void Open() =>
        Call("ShowItemEnchant", book, (Func<int, IEnumerable<Item>>)(cat => cat == 0 ? bag.Values.ToArray() : Array.Empty<Item>()), (Func<int, int>)(_ => 12),
            (Func<long>)(() => 0), (Action)(() => { }), null, book.IsGms2, null, null);

    public override void CloseAtOnce() { if (Dialog != null) Enchant.CloseAtOnce(); }

    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    static Rect2 Slot(bool catalysts, int i)
    {
        var (x, y) = EnchantWindow.SlotPlace(catalysts, i);
        return Box(x, y, EnchantWindow.SlotSize, EnchantWindow.SlotSize);
    }

    public override Rect2 Area => Box(0, 0, EnchantWindow.Width, EnchantWindow.Height);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            for (int i = 0; i < EnchantWindow.ShownSlots; i++) yield return new("item", i, Slot(false, i));
            for (int i = 0; i < EnchantWindow.ShownSlots; i++) yield return new("catalyst", i, Slot(true, i));
            yield return new("items bar", -1, Box(EnchantWindow.ScrollX, EnchantWindow.ItemsY - 1, EnchantWindow.ScrollWidth, 250));
            yield return new("catalysts bar", -1, Box(EnchantWindow.ScrollX, EnchantWindow.CatalystsY - 1, EnchantWindow.ScrollWidth, 250));
            yield return new(Win?.ButtonOn == false ? "resting button" : "button", -1, Box(EnchantWindow.ButtonX, EnchantWindow.ButtonY, EnchantWindow.ButtonWidth, EnchantWindow.ButtonHeight));
            yield return new("chosen", -1, Box(EnchantWindow.ChosenX, EnchantWindow.ChosenY, 60, 60));
            var canvas = Canvas<EnchantCanvas>();
            for (int i = 0; canvas != null && i < Win.Rows.OptionCount; i++) if (canvas.OptionName(i) is { } name) yield return new(name.Long ? "long value name" : "value name", i, name.Box.Grow(2));
            yield return new("panel", -1, Box(EnchantWindow.PanelX, EnchantWindow.PanelY, EnchantWindow.PanelWidth, EnchantWindow.PanelHeight));
        }
    }

    /// <summary>The movie's mark behind the catalysts' title, which stands where the text ends.</summary>
    Vector2 InfoMark()
    {
        var window = Dialog?.Host.Entity as AsDisplayObject;
        IEnumerable<AsDisplayObject> All(AsDisplayObject o) => o is AsContainer c ? c.Children.ToArray().SelectMany(k => All(k).Prepend(k)) : Array.Empty<AsDisplayObject>();
        if (window != null)
            foreach (var o in All(window).Where(o => o.IsVisible && o.Class.Name.ToString().EndsWith("export_btn_info", StringComparison.Ordinal)))
            {
                var (sx, sy) = o.LocalToGlobal(11, 11);
                var (x, y) = window.GlobalToLocal(sx, sy);
                if (x > EnchantWindow.BagX && Math.Abs(y - EnchantWindow.BagInfoY - 11) < 8) return At(x, y);
            }
        return At(742.6, EnchantWindow.BagInfoY + 11);
    }

    public override Vector2 Place(string kind, int i)
    {
        var rows = Win?.Rows ?? EnchantRows.Of(null, 0);
        double stackX = EnchantWindow.ListX + EnchantWindow.StackX, stackY = EnchantWindow.ListY + rows.Stack;
        bool low = kind.StartsWith("catalysts ");
        double top = (low ? EnchantWindow.CatalystsY : EnchantWindow.ItemsY) - 1, barX = EnchantWindow.ScrollX + EnchantWindow.ScrollWidth / 2;
        var scroll = low ? Win?.CatalystScroll : Win?.ItemScroll;
        switch (kind)
        {
            case "item" or "catalyst": return Slot(kind == "catalyst", i).GetCenter();
            case "button": return At(EnchantWindow.ButtonX + EnchantWindow.ButtonWidth / 2, EnchantWindow.ButtonY + EnchantWindow.ButtonHeight / 2);
            case "chosen": return At(EnchantWindow.ChosenX + 30, EnchantWindow.ChosenY + 30);
            case "outcome": return At(EnchantWindow.ChosenX + 30, EnchantWindow.EmptyY + 30);
            case "equip": return At(EnchantWindow.ListX + rows.EquipX + 30, EnchantWindow.ListY + rows.Slots + 30);
            case "ingredient": return At(EnchantWindow.ListX + rows.IngredientX(i) + 30, EnchantWindow.ListY + rows.Slots + 30);
            case "fewer": return At(stackX + EnchantWindow.StackDownX + 14, stackY + EnchantWindow.StackButtonY + 14);
            case "more": return At(stackX + EnchantWindow.StackUpX + 14, stackY + EnchantWindow.StackButtonY + 14);
            case "stack info": return At(stackX + (Win?.StackInfoX ?? 25.1) + 11, stackY + 11);
            case "bag info": return Win is { } w ? At(w.BagInfoX + 11, EnchantWindow.BagInfoY + 11) : InfoMark();
            case "panel": return At(EnchantWindow.PanelX + 20, EnchantWindow.PanelY + 20);
            case "gap": return At(EnchantWindow.BagX + 61.5, EnchantWindow.ItemsY + 30);
            case "items up" or "catalysts up": return At(barX, top + 12);
            case "items down" or "catalysts down": return At(barX, top + 250 - 12);
            case "items thumb" or "catalysts thumb": return At(barX, (scroll?.ThumbY ?? top + EnchantWindow.ArrowHeight) + 10);
            case "items track" or "catalysts track": return At(barX, top + EnchantWindow.ArrowHeight + EnchantWindow.TrackHeight * (i < 0 ? 85 : i) / 100);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (book == null) yield break;
        yield return ("chosen", book.SelectedUid.ToString());
        yield return ("stack", book.FailStackCount + " " + string.Join(',', book.FailStackUids));
    }

    /// <summary>info OPTIONS COPIES PROTECT; stack; success; failure; charge N. An info is of the item asked for, all else of the one that is chosen; without one nothing comes.</summary>
    public override void Server(string what)
    {
        string[] a = what.Split(' ');
        int Num(int i) => i < a.Length ? int.Parse(a[i]) : 0;
        if (a[0] is not ("info" or "stack" or "success" or "failure" or "charge")) { base.Server(what); return; }
        // the first info answers the click on an item: the item is the chosen one from then on
        if (bag.GetValueOrDefault(a[0] == "info" && book.AskedFor != 0 ? book.AskedFor : book.SelectedUid) is not { } item) return;
        switch (a[0])
        {
            case "info":
                var stats = Stats.Take(Num(1)).ToArray();
                book.Apply(new ItemEnchantMessage.Info((short)book.ExpMode, item.Uid, ingredients.Select((g, n) => new EnchantIngredient(g.Id, g.Tag, 4 + 5 * n)).ToList(), 0,
                    stats.ToDictionary(s => s, s => 40 + s), new EnchantRates(book.ExpMode == 2 ? 100 : 30, Num(2), 0, 0, 0), (byte)Num(3), 0, (byte)(Num(2) > 0 ? 1 : 0), gear[0], 1, Num(2))
                { OptionRates = stats.ToDictionary(s => s, _ => .1f) });
                break;
            case "stack":
                book.Apply(new ItemEnchantMessage.FailStackInfo(Num(1), book.FailStackCount, book.FailStackUids, new EnchantRates(30, 0, 0, Num(1), 0)));
                break;
            case "success":
                book.Apply(new ItemEnchantMessage.Success(item.Uid, Worn(item, item.EnchantLevel + 1), new Dictionary<int, int> { [1] = 60, [26] = 60, [27] = 60 })
                { OptionRates = new Dictionary<int, float> { [1] = .1f, [26] = .1f, [27] = .1f } });
                break;
            case "failure":
                book.Apply(new ItemEnchantMessage.Failure(item.Uid, Worn(item, item.EnchantLevel), 0, 0, 0, 1));
                break;
            case "charge":
                item.Record.Enchant.Charge = Num(1);
                book.Apply(new ItemEnchantMessage.ChargeChanged(item.Uid, Num(1)));
                break;
        }
    }

    public override string[] Script => new[]
    {
        "over item 0; over item 5; over gap; over catalyst 1; over bag info; over button; over panel; over chosen; out",
        "click item 2; server info 3 0 0; over chosen; over equip; over ingredient 0; over ingredient 1; over button; out",
        "click item 2; server info 3 0 0; click button; server success; over outcome; out; click item 3; server info 2 0 0; out",
        "click item 1; server info 3 0 1; click button; server failure; over outcome; out",
        "click item 5; server info 1 2 0; over stack info; over fewer; over more; click more; click more; click more; click fewer; click fewer; click fewer; out",
        "click item 5; server info 1 2 0; click catalyst 0; click catalyst 1; click catalyst 2; click catalyst 0; server stack 1; click button; server success; out",
        "click catalyst 0; click item 0; click item 0; double item 1; right item 2; right catalyst 1; right chosen; shift-click item 4; out",
        "wheel item 5 1; wheel item 5 3; over item 5; click item 5; wheel item 5 -1; wheel item 5 -5; wheel catalyst 5 1; wheel panel 1; out",
        "click items down; click items down; click items down; click items up; press items down; release; pull items thumb by 0,60; click items track 5; click catalysts track 95; pull catalysts thumb by 0,-80; out",
        "press item 0; over item 1; release; press button; over panel; over button; release; click item 2; server info 3 0 0; press button; over panel; over button; release; out",
        "drag item 0 -> chosen; server info 3 0 0; drag item 4 -> chosen; server info 1 2 0; drag catalyst 0 -> equip; drag chosen -> item 3; drag item 1 -> outside; out",
        "click item 2; click button; server info 3 0 0; click item 3; click button; server info 3 0 1; click button; click button; click item 4; server failure; click item 4; out",
        "click item 2; server info 3 0 0; click button; reopen; click item 2; server info 3 0 0; key Enter; key Escape; reopen",
    };

    public override string Wander(Random r)
    {
        string i = r.Next(16).ToString();
        return r.Next(16) switch
        {
            0 or 1 or 2 => "click item " + i,
            3 or 4 => "server info " + Pick(r, "3 0 0", "1 2 0", "3 0 1", "2 3 0"),
            5 or 6 => "click catalyst " + i,
            7 => "click button",
            8 => "server " + Pick(r, "success", "failure", "stack 1"),
            9 => "click " + Pick(r, "fewer", "more"),
            10 => "wheel " + Pick(r, "item 5", "catalyst 5") + " " + Pick(r, "1", "-1", "3", "-4"),
            11 => "over " + Pick(r, "item " + i, "chosen", "equip", "ingredient 0", "button", "stack info", "bag info"),
            12 => Pick(r, "right item ", "double item ", "shift-click item ") + i,
            13 => Pick(r, "press button", "press item 1", "release", "out"),
            14 => "drag item " + i + " -> " + Pick(r, "chosen", "outside", "catalyst 1"),
            _ => Pick(r, "reopen", "out"),
        };
    }
}
