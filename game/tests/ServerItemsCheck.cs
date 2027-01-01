using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/server_items.tscn; args after `--`: --server-data=FOLDER, --items ID,ID, --window-ui=classic|native,
/// --bag-ui=classic|native, --size WxH, --shot-dir DIR): items of a server's own data in the bag, in their tooltips and in the npc
/// shop of a HudScene without a session. The items are those of the example pack (docs/server-data.md) unless --items names others.
/// Quits with 0 when every item is known, with a name and (where its row names one) a picture that can be read, and both windows show them; else 1.
/// </summary>
public partial class ServerItemsCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(1280, 720);
        if (Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ServerItemsDriver { Name = "ServerItemsDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    public static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();
}

public partial class ServerItemsDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();
    string shotDir;
    HudScene hud;
    Vector2 mouse;
    int shot;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("server items FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    void Set(string name, object value) => typeof(HudScene).GetField(name, Private)!.SetValue(hud, value);
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);

    async Task Shot(string name)
    {
        await Frames(3);
        if (shotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image?.SavePng(Path.Combine(shotDir, $"{++shot:00}-{name}.png"));
    }

    void Move(Vector2 p)
    {
        GetViewport().WarpMouse(p);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = p - mouse });
        mouse = p;
    }

    /// <summary>A point of a window (its own coordinates) on the screen.</summary>
    Vector2 At(string movie, double x, double y)
    {
        var m = Field<MovieDialog>(movie);
        var e = (AsDisplayObject)m.Host.Entity;
        return m.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x), (float)(e.y + y));
    }

    public override void _Ready()
    {
        shotDir = ServerItemsCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("server items: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        int[] ids = (ServerItemsCheck.Arg("--items") ?? "20000027,20099901").Split(',').Select(int.Parse).ToArray();
        for (int i = 0; i < 1200 && (hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Frames(1);
        await Seconds(2);
        var tables = Field<UiModel>("hudModel").Tables;
        var assets = Field<UiAssets>("assets");
        var known = new List<int>();
        foreach (int id in ids)
        {
            var d = tables.Items.Listed(id) ? tables.Items.Get(id) : null;
            string name = tables.ItemName(id);
            GD.Print($"server items: {id} \"{name}\" picture {d?.SlotIcon}");
            Check(d != null, $"no item {id}");
            if (d == null) continue;
            known.Add(id);
            Check(name.Length > 0, $"item {id} has no name");
            Check(string.IsNullOrEmpty(d.SlotIcon) || assets.ImageFile(d.SlotIcon) != null, $"item {id}: its picture cannot be read");
        }

        var book = new ItemBook { TabOf = _ => 0, BaseSlots = Ms2Godot.Net.BagSlotTable.Load(assets.Packs) };
        book.Apply(new ItemMessage.LoadTab(0, known.Select((id, i) => new EquipItem { Id = id, Uid = 1001 + i, InventorySlot = (short)i, Amount = 3 + i, Rarity = 1 }).ToList()));
        Set("offlineBook", book);
        Set("offlineInventory", new InventoryView(book));
        Call("OpenInventory");
        await Seconds(1.5);
        Check(Field<MovieDialog>("inventoryMovie") != null, "the bag is open");
        Move(new Vector2(5, 5));
        await Seconds(0.5);
        await Shot("bag");
        for (int i = 0; i < known.Count; i++)
        {
            Move(At("inventoryMovie", BagWindow.SlotX + i * BagWindow.SlotStep + 30, BagWindow.SlotY + 30));
            await Seconds(1.2);
            await Shot($"bag-{known[i]}");
        }
        Move(new Vector2(5, 5));

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var products = known.Select((id, i) => new ShopProduct
        {
            Serial = i + 1, ItemId = id, Rarity = 1, Price = 100 * (i + 1), OriginalPrice = 100 * (i + 1), Count = 1, Categories = "ETC",
        }).ToArray();
        Call("ShowShop", new ShopInfo
        {
            NpcId = 11000004, ShopId = 106, ResetTime = now + 3600, ProductCount = (ushort)products.Length, TabShopId = 3, HideReset = true, Icon = "equip",
        }, products);
        await Seconds(1.5);
        Check(Field<MovieDialog>("shopMovie") != null, "the shop is open");
        if (Field<ShopController>("shop").Native is ShopWindow w) Check(w.Rows.Count == known.Count, $"the shop shows {w.Rows.Count} of {known.Count} items");
        await Shot("shop");
        var (cellX, cellY) = ShopLayout.Of((ShopForm)0).Cell;
        for (int i = 0; i < known.Count; i++)
        {
            Move(At("shopMovie", cellX + i * ShopLayout.CellStep + ShopLayout.CellWidth / 2, cellY + 85));
            await Seconds(1.2);
            await Shot($"shop-{known[i]}");
        }
    }
}
