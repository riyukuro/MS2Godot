using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>Maps to appraise and a server that answers when it is told to.</summary>
sealed class TreasureStock
{
    public const long First = 7101, Price = 12500;
    public readonly List<Item> Maps = [];
    public readonly List<object> Sounds = [];
    public ItemTreasureMapDialogController Window;
    readonly Ms2.Ui.GameTables tables;
    readonly int[] ids;
    readonly Action<object> sent;

    public TreasureStock(Ms2.Ui.GameTables tables, int many, Action<object> sent)
    {
        (this.tables, this.sent) = (tables, sent);
        ids = Enumerable.Range(30001000, 400).Where(i => tables.Items.Get(i)?.FunctionName == ItemTreasureMapDialogController.Function && !string.IsNullOrEmpty(tables.ItemName(i))).ToArray();
        for (int i = 0; ids.Length > 0 && i < many; i++) Add();
    }

    /// <summary>One more map in the bag.</summary>
    public void Add()
    {
        int i = Maps.Count;
        var item = Item.Create(tables.Items, ids[i % ids.Length], 1 + i % 4);
        item.Uid = First + i;
        Maps.Add(item);
    }

    /// <summary>What a map becomes.</summary>
    public int Prize => Enumerable.Range(11300002, 4000).First(i => tables.Items.Get(i) != null && !string.IsNullOrEmpty(tables.ItemName(i)));

    /// <summary>Where the talk's lower part begins, and its speaker.</summary>
    const int Line = 760, Speaker = 480;

    public ItemTreasureMapDialogController Make(string argument = "")
    {
        var c = Window = new ItemTreasureMapDialogController
        {
            LowerCutGlobalY = static () => Line, IllustGlobalX = static () => Speaker,
            CategoryItems = _ => Maps, FindByUid = uid => Maps.FirstOrDefault(m => m.Uid == uid),
            RequestUse = (item, arg) => { sent(new TreasureUse(item.Uid, arg)); return true; },
            Send = r => sent(r), Mesos = static () => 1_000_000, PlaySound = Sounds.Add, CommonNotice = id => sent(new TreasureNotice(id)),
        };
        c.SetFree(argument);
        return c;
    }

    public void Cost(long uid, long amount = Price) => Window.OnItemScript(new ItemScriptTreasureMap.Cost(uid, amount));
    public void Result(long uid, bool ok = true)
    {
        if (ok) Maps.RemoveAll(m => m.Uid == uid);
        Window.OnItemScript(new ItemScriptTreasureMap.Result(ok, ok ? Prize : 0, ok ? 4 : 0));
    }
}
sealed record TreasureUse(long Uid, string Argument);
sealed record TreasureNotice(int Id);

/// <summary>The appraise of a treasure map: the server is the check itself.</summary>
sealed class TreasureCase : TableCase
{
    /// <summary>As many as the list shows at once, and more for the scroll bar: the client's never works, ours does.</summary>
    const int Many = 35, More = 43;
    public override string MovieField => "treasureMapMovie";
    public override string ControllerField => "treasureMap";
    public override Type Page => typeof(PhoneTreasureMapWindow);
    ItemTreasureMapDialogController C => (ItemTreasureMapDialogController)D.Controller;
    TreasureStock stock;

    /// <summary>The light goes round the slot all the time.</summary>
    public override Rect2? Light => new Rect2((float)ItemTreasureMapWindow.SlotX - 6, (float)ItemTreasureMapWindow.SlotY - 6, 98, 98);
    // Escape goes to the talk, which takes the window with it
    public override bool EscapeCloses => false;

    public override void Prepare()
    {
        stock = new TreasureStock(Model.Tables, Many, D.Sent.Add);
        D.Check(stock.Maps.Count == Many, "the data has treasure maps");
    }

    public override void Open()
    {
        stock = new TreasureStock(Model.Tables, Many, D.Sent.Add);
        if (!MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.EnterTalk();     // it only opens over a talk, which hides the field's interface
        D.Call("ShowTreasureMap", stock.Make());
    }

    public override void PutBack() { if (MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.LeaveTalk(); }

    /// <summary>The movie's null point is not the corner of its picture.</summary>
    public override Vector2 MovieCorner => new((float)-ItemTreasureMapWindow.OriginX, (float)-ItemTreasureMapWindow.OriginY);

    /// <summary>The mouse on a map, in either form of the window.</summary>
    Task OnMap(int row, bool press) => D.On(ItemTreasureMapWindow.ListX + row % ItemTreasureMapWindow.Columns * ItemTreasureMapWindow.Step + 30,
        ItemTreasureMapWindow.ListY + row / ItemTreasureMapWindow.Columns * ItemTreasureMapWindow.Step + 30, press);

    async Task Picked(int row)
    {
        if (ProgressWindowCheck.Phone) C.SelectRow(row); else await OnMap(row, true);
        stock.Cost(stock.Maps[row].Uid);
        await D.Seconds(0.3);
    }

    public override async Task Pictures()
    {
        await D.Look("empty");
        if (!ProgressWindowCheck.Phone)
        {
            await OnMap(6, false);
            await D.Seconds(0.1);
            await D.Look("over", aside: false);
        }
        await Picked(1);
        await D.Look("picked");
        if (!ProgressWindowCheck.Phone) await OnBoard();
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        C.OnSubmitClick();
        await D.Seconds(0.3);
        await D.Look("waits");
        stock.Result(TreasureStock.First + 1);
        foreach (int tenth in (int[])[2, 4, 6, 9])
        {
            await D.Seconds(0.2);
            await D.Look("flash" + tenth, measure: false);
        }
        await D.Seconds(1);
        await D.Look("result");
        C.OnSubmitClick();
        await D.Seconds(0.3);
        await D.Look("back");
        stock.Cost(stock.Maps[0].Uid, -1);      // no answer to a question: nothing shows
        await D.Seconds(0.3);
        await Picked(3);
        stock.Cost(stock.Maps[3].Uid, -1);
        await D.Seconds(0.3);
        await D.Look("cannot");
    }

    /// <summary>The picked map can be seen on the board, in either form of the window: its slot shows more than its ground.</summary>
    async Task OnBoard()
    {
        await D.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var seen = D.GetViewport().GetTexture().GetImage();
        double at = ItemTreasureMapWindow.SlotIn + ItemTreasureMapWindow.Tile / 2;
        var middle = (Vector2I)D.At(ItemTreasureMapWindow.SlotX + at, ItemTreasureMapWindow.SlotY + at);
        var (low, high) = (1f, 0f);
        for (int y = -14; y <= 14; y++)
            for (int x = -14; x <= 14; x++)
            {
                float light = seen.GetPixelv(middle + new Vector2I(x, y)).Luminance;
                (low, high) = (Math.Min(low, light), Math.Max(high, light));
            }
        D.Check(high - low > 0.2f, $"the picked map stands on the board ({low:0.00} to {high:0.00})");
    }

    async Task Appraises(Func<int, Task> pick, Func<int, Task> press)
    {
        D.Sent.Clear();
        await pick(2);
        D.Once<TreasureMapCostRequest>("two presses on a map ask its cost once");
        D.Sent.Clear();
        await press(1);
        D.Nothing("a press before the cost is there appraises nothing");
        stock.Cost(stock.Maps[2].Uid);
        await D.Seconds(0.3);
        await D.Look("cost", measure: false);
        D.Sent.Clear();
        await press(2);
        D.Once<TreasureUse>("two presses appraise once");
        D.Check(C.Native.Waits && !C.Native.Ready, "the window waits for the answer");
        await D.Look("asked", measure: false);
        int stamps = C.Native.Stamps;
        stock.Result(stock.Maps[2].Uid);
        await D.Seconds(0.3);
        D.Check(C.Native.Stamps == stamps + 1 && C.Native.Ready && !C.Native.Lit, "the item is there");
        await D.Look("became", measure: false);
        D.Sent.Clear();
        await press(1);
        await D.Seconds(0.3);
        D.Nothing("back from a map that is used up asks nothing");
        D.Check(C.State == 0 && C.Native.Shown == null, "back to the maps");
        await pick(1);
        stock.Cost(stock.Maps[2].Uid);
        await press(1);
        stock.Result(stock.Maps[2].Uid, ok: false);
        await D.Seconds(0.3);
        D.Check(C.State == 0 && C.Native.Shown == null && !C.Native.Ready && C.Native.Picked < 0, "a refused appraise goes back to the maps");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        await Rolls(window);
        await D.Over((int)TreasureMapSpot.Item, 1);
        await D.Seconds(0.6);
        await D.Look("tip", aside: false);
        await Appraises(times => D.Click(TreasureMapSpot.Item, 2, times), times => D.Click(TreasureMapSpot.Submit, 0, times));
    }

    /// <summary>More maps than the list shows are reached with the wheel.</summary>
    async Task Rolls(PlacedWindow window)
    {
        for (int i = Many; i < More; i++) stock.Add();
        C.RefreshTreasureMapBag(-1);
        await D.Over((int)TreasureMapSpot.Item, 1);
        for (int i = 0; i < More / ItemTreasureMapWindow.Columns; i++) await D.Roll(true);
        await D.Seconds(0.3);
        D.Check(window.PlaceOf(new((int)TreasureMapSpot.Item, More - 1)) != null, "the last map comes with the wheel");
        await D.Look("rolled", measure: false);
        stock.Maps.RemoveRange(Many, More - Many);
        C.RefreshTreasureMapBag(-1);
        await D.Seconds(0.2);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneTreasureMapWindow)page;
        await Appraises(times => D.Tap(w.Maps, "map 2", times), times => D.Tap(w.Board, "submit", times));
    }
}
