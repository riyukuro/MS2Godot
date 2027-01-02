using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui;

/// <summary>Ours: whether the game itself asks the player something, for everything that a server draws (<see cref="GameAsks"/>).</summary>
public partial class HudScene
{
    bool noScreen;
    int gameAsksDrawn;

    void EnterGameAsks()
    {
        noScreen = DisplayServer.GetName() == "headless";
        GameAsks.Game.Open = GameAsksNow;
        GameAsks.Game.Went = WindowWent;
    }

    void LeaveGameAsks()
    {
        if (GameAsks.Game.Open == GameAsksNow) GameAsks.Game.Open = null;
        if (GameAsks.Game.Went == WindowWent) GameAsks.Game.Went = null;
    }

    readonly OwnWindows ownWindows = new();
    bool WindowWent() => ownWindows.Went(MovieDialog.Live);

    void TickGameAsks()
    {
        int drawn = Engine.GetFramesDrawn();
        GameAsks.Game.Frame(Time.GetTicksUsec() / 1e6, drawn != gameAsksDrawn || noScreen);
        gameAsksDrawn = drawn;
    }

    /// <summary>A message box, a trade, a shop, a market, a payment or a password is on the screen, or what the client itself says about the
    /// server (its data, the wait for its restart), which outlives the scene under it. Each window that asks for money, for things or for a
    /// secret stands here; one that is new to the game is added.</summary>
    bool GameAsksNow() => (!MessageBoxQueue.IsIdle && !AskedForServer(MessageBoxQueue.Current()))
        || ServerDataLayer.IsOpen || RestartBoxLayer.IsOpen || TradeOpen || ShopOpen || SystemShopDialogOpen || BlackMarketOpen || MarketBillOpen || CashShopOpen || VipGoodsShopOpen || PaybackOpen
        || GambleOpen || SmartRecommendBillingOpen || BillOpen || CubeBillOpen || RealEstateSellOpen || CommunityQueryOpen || HomePasswordOpen
        || meratMarket is { IsClosed: false } || meratRegister is { IsClosed: false };

    /// <summary>The box is the question of something a server drew, which the client asks before that press goes out. Whatever else of a
    /// server asks that way adds its own here.</summary>
    bool AskedForServer(MessageBoxData box) => serverWindow?.Asks(box) == true;
}
