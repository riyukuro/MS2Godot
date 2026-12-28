using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The item lock beside the bag. A choice in the bag is told to it by its controller ("server picks 3"); the server lists it at
/// once and locks when it is told to.</summary>
public sealed class LockBehaviour : PlacedBehaviour
{
    const long First = 8001;
    const int Many = 24;
    LockStock stock;
    ItemBook start;
    ItemLockDialogController C => Field<ItemLockDialogController>("itemLock");
    public override MovieDialog Dialog => Field<MovieDialog>("itemLockMovie");
    public override IEnumerable<object> Askers => new object[] { C, stock.Book };
    public override ICollection<string> Done => new[] { "Send", "InventoryWindowPos", "BagChanged", "ItemRefresh", "Answered" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "InventoryButtons", "InventoryReset", "InventorySlotRefresh", "Changed" };
    protected override Type Spots => typeof(LockSpot);

    public override async Task Prepare()
    {
        await base.Prepare();
        Call("OfflineInventory");
        start = Field<ItemBook>("offlineBook");
        Fresh();        // the first opening brings the bag with it, and its sound
        Open();
        await Driver.Seconds(2);
        CloseAtOnce();
        await Driver.Seconds(1);
    }

    // the items stay as they are: what was listed goes with the server that listed it
    public override void Fresh() => stock = new LockStock(start, Tables, First, Many, static _ => { });
    public override void Open() => Call("ShowItemLock", stock.Window());
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State() { yield return ("listed", string.Join(' ', stock.Listed.Where(u => u != 0))); }

    public override void Server(string what)
    {
        if (what.Split(' ') is ["picks", var n]) C.Pick(First + int.Parse(n));
        else if (what == "locks")
        {
            var done = stock.Listed.Where(u => u != 0).Select(u => (u, (EquipItem)null)).ToArray();
            Array.Clear(stock.Listed);
            stock.Book.Apply(new ItemLockMessage.Applied(done));
        }
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over slot 0; over submit; over close; out; click submit; click slot 0; right slot 0; reopen",
        "server picks 0; server picks 1; server picks 2; over slot 0; over slot 1; out; right slot 1; right slot 0; server picks 5; click slot 0; out",
        "server picks 0; double slot 0; server picks 0; server picks 0; server picks 3; drag slot 0 -> outside; out; click tab 1; click tab 0",
        "click tab 1; server picks 20; server picks 21; over slot 0; server picks 1; right slot 0; over submit; out; server locks; click tab 0",
        "server picks 0; server picks 1; press submit; out; release; press tab 1; out; release; server locks; over submit; out; key Escape",
        "pull title by 60,40; pull title by -900,0; server picks 4; press close; out; release; click close; reopen",
    };

    public override string Wander(Random r) => r.Next(10) switch
    {
        0 or 1 or 2 => "server picks " + r.Next(Many),
        3 => "click tab " + r.Next(2),
        4 or 5 => "right slot " + r.Next(6),
        6 => "over " + Pick(r, "slot " + r.Next(6), "submit", "tab 1", "close"),
        7 => "click slot " + r.Next(6),
        8 => "out",
        _ => Pick(r, "server locks", "reopen", "press submit", "release"),
    };
}
