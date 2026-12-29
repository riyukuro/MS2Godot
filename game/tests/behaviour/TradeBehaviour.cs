using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The trade window with a partner that nobody plays: what it does comes as the server's answers.</summary>
public sealed class TradeBehaviour : BehaviourWindow
{
    static readonly int[] Ids = { 20000004, 11400003, 30000001, 11300009, 15300005 };

    TradeDialogController Trade => Field<TradeDialogController>("trade");
    TradeWindow Win => Trade?.Native as TradeWindow;
    TradeBook book;

    public override MovieDialog Dialog => Field<MovieDialog>("tradeMovie");
    public override IEnumerable<object> Askers => new object[] { Trade, book };
    public override ICollection<string> Ignored => new[] { "Unloaded", "ItemEvent" };
    /// <summary>What rests or was changed is a part of its own.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        // the game's first trade opens another dialog beside it, once
        Open();
        await Driver.Seconds(1);
        CloseAtOnce();
        await Driver.Frames(10);
    }

    Item Offered(long uid, int id, uint count, int rank)
    {
        var item = Item.Create(Field<UiModel>("hudModel").Tables.Items.Get(id) ?? new ItemData { Id = id, SlotMax = 1000 }, rank);
        (item.Uid, item.Count) = (uid, count);
        return item;
    }

    public override void Fresh() { }

    /// <summary>Each open is a trade of its own, with four things of the player's and two of the partner's laid.</summary>
    public override void Open()
    {
        book = new TradeBook();
        Set("offlineTrades", book);
        book.Begin(77, "Wanderer", "");
        Call("OpenTrade");
        Trade.OwnedMeso = () => 500_000;
        Trade.SummaryEnabled = () => false;
        Trade.OnStatus(StatusEvent.Meso);
        for (int i = 0; i < 4; i++) Trade.SetTradeSlotItem(true, i, Offered(11 + i, Ids[i], i == 0 ? 120u : 1, 1 + i));
        for (int i = 0; i < 2; i++) Trade.SetTradeSlotItem(false, i, Offered(21 + i, Ids[4 - i], 1, 5 - i));
        Trade.SetSideMeso(1, 12_345);
        Trade.SetSideMeso(0, 250_000);
        put = false;
    }

    Vector2? ours, movies;
    bool put;
    static readonly System.Reflection.PropertyInfo opening = typeof(UiController).GetProperty("Opening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>The native window opens in the middle by what it shows, the movie by its whole size (NativeWindowPlaceTests has that). When its
    /// opening motion is over the movie is put where the native one opened, so that every place, edge and tooltip after it is compared as it is.</summary>
    public override bool Ready
    {
        get
        {
            if (put || Dialog == null) return true;
            if ((bool)opening.GetValue(Trade)) return false;
            put = true;
            var entity = (Ms2.Avm2.Flash.AsDisplayObject)Dialog.Host.Entity;
            var at = new Vector2((float)entity.x, (float)entity.y);
            if (Drawn) { ours ??= at; return true; }
            movies ??= at;
            if (ours is { } o && at.DistanceTo(movies.Value) < 1) (entity.x, entity.y) = (o.X, o.Y);
            return true;
        }
    }

    public override void CloseAtOnce()
    {
        // the bag that opened beside it, or the next play finds it open
        Field<InventoryController>("inventory")?.CloseAtOnce();
        if (Dialog != null) Trade.CloseAtOnce();
    }

    static Rect2 Box((double X, double Y, double W, double H) b) => new((float)b.X, (float)b.Y, (float)b.W, (float)b.H);
    static readonly Dictionary<string, TradeSpot> Buttons = new()
    {
        ["close"] = TradeSpot.Close, ["meso"] = TradeSpot.Meso, ["lock"] = TradeSpot.Lock, ["confirm"] = TradeSpot.Confirm, ["cancel"] = TradeSpot.Cancel,
    };

    static Rect2 Slot(int slot) { var (x, y) = TradeWindow.RowPlace(slot); return new((float)x, (float)y, 260, 68); }

    public override Rect2 Area => new(0, 0, (float)TradeWindow.Width, (float)TradeWindow.Height);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            foreach (var (name, spot) in Buttons)
            {
                // the two rest by their own rules between a click and the server's answer
                bool rests = Win is { } w && (spot == TradeSpot.Lock ? !w.CanLock && !w.Latched(true) : spot == TradeSpot.Confirm && w.ConfirmOut);
                yield return new(rests ? "resting " + name : name, -1, Box(TradeWindow.Box(spot)).Grow(spot == TradeSpot.Meso ? 0 : 3), Lit: spot == TradeSpot.Meso);
            }
            yield return new("title", -1, new(0, 0, (float)TradeWindow.Width, (float)TradeWindow.BarHeight), Runs: true);   // a light runs along it
            for (int i = 0; i < 5; i++) { yield return new(Win?.ChangedSlot(i) == true ? "changed theirs" : "theirs", i, Slot(i)); yield return new("mine", i, Slot(5 + i)); }
            yield return new(Win?.ChangedMeso == true ? "changed meso" : "their meso", -1, new(17, (float)TradeWindow.MesoY, 260, 30));
            yield return new("their lock", -1, new(16, 666, 262, 42));
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        if (Buttons.TryGetValue(kind, out var spot)) return Box(TradeWindow.Box(spot)).GetCenter();
        switch (kind)
        {
            case "bar": return new(250, 20);
            case "theirs": return Slot(i).Position + new Vector2(34, 34);
            case "mine": return Slot(5 + i).Position + new Vector2(34, 34);
            case "their name": return Slot(i).Position + new Vector2(160, 34);
            case "my name": return Slot(5 + i).Position + new Vector2(160, 34);
            case "their meso": return new(140, (float)TradeWindow.MesoY + 15);
            case "their lock": return new(147, 687);
            case "picture": return new(i == 1 ? 336 : 67, (float)TradeWindow.ProfileY + 50);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (Trade is not { } c || Dialog == null) yield break;
        yield return ("locked", $"{c.MineLatched} {c.PartnerLatched}");
        yield return ("keys held back", ((bool)Call("AnyChatInputActive")).ToString());
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "lock mine": Trade.SetLatch(true, true); break;
            case "open mine": Trade.SetLatch(true, false); break;
            case "lock theirs": Trade.SetLatch(false, true); break;
            case "open theirs": Trade.SetLatch(false, false); break;
            case "other item": Trade.SetTradeSlotItem(false, 1, Offered(29, 11300009, 1, 6)); break;
            case "item more": Trade.SetTradeSlotItem(false, 2, Offered(30, 20000004, 7, 1)); break;
            case "mine gone": Trade.ClearTradeSlot(true, 0); break;
            case "meso": Trade.SetSideMeso(0, 200_000); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over mine 0; over theirs 0; over my name 1; over their name 1; over mine 4; over meso; over their meso; over lock; over their lock; over confirm; over cancel; over picture 0; over picture 1; over close; out",
        "click meso; type 4321; click bar; over meso; click meso; type 99999999; click bar; click meso; key Backspace; click mine 0; out",
        "click meso; type 4321; key Enter; click bar; out",
        "click meso; type 12; key Escape; click meso; type 5; click lock; server lock mine; out; click meso; type abc; click their meso; server open mine; out",
        "right mine 0; server mine gone; right theirs 0; right mine 4; double mine 1; click mine 1; shift-click mine 1; shift-click theirs 0; out",
        "drag mine 1 -> outside; drag mine 1 -> mine 2; drag mine 2 -> theirs 3; drag theirs 0 -> mine 4; out",
        "click lock; server lock mine; over lock; click mine 0; right mine 1; click meso; server other item; server meso; out; click lock; server open mine; out",
        "server lock theirs; over their lock; click confirm; click lock; server lock mine; over confirm; click confirm; click confirm; out",
        "server lock mine; server lock theirs; click confirm; server open theirs; server item more; over confirm; click confirm; out",
        "press lock; over cancel; over lock; release; server lock mine; server open mine; press meso; over mine 3; release; press mine 0; over mine 1; release; out",
        "click cancel; reopen; click close; reopen; key Escape; reopen; pull bar by 60,40; pull bar by -1200,0; out",
        "double lock; click cancel; click cancel; out",
    };

    public override string Wander(Random r)
    {
        string i = r.Next(5).ToString();
        return r.Next(14) switch
        {
            0 or 1 => "click " + Pick(r, "meso", "lock", "confirm"),
            2 => "type " + r.Next(1, 90000),
            3 => "key " + Pick(r, "Enter", "Backspace", "Escape"),
            4 or 5 => "over " + Pick(r, "mine " + i, "theirs " + i, "meso", "lock", "confirm", "cancel", "their lock"),
            6 => "right mine " + i,
            7 => "drag mine " + i + " -> " + Pick(r, "outside", "mine 4", "theirs 4"),
            8 or 9 => "server " + Pick(r, "lock mine", "open mine", "lock theirs", "open theirs"),
            10 => "server " + Pick(r, "other item", "item more", "mine gone", "meso"),
            11 => "shift-click " + Pick(r, "mine ", "theirs ") + i,
            12 => Pick(r, "press lock", "press meso", "release", "out"),
            _ => Pick(r, "reopen", "out", "click cancel"),
        };
    }
}
