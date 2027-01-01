using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UISmartRecommendNotifyDialog (0x4e9e, uismartrecommendnotifydialog) and UISmartRecommendBillingDialog (0x4e9f,
/// uismartrecommendbillingdialog), opened by CGuideActionSmartRecommend (guideaction.cpp:1237).
/// </summary>
public partial class HudScene
{
    SmartRecommendNotifyDialogController smartRecommendNotify;
    MovieDialog smartRecommendNotifyMovie;
    SmartRecommendBillingDialogController smartRecommendBilling;
    MovieDialog smartRecommendBillingMovie;
    readonly SmartBillAsks smartBillAsks = new();
    bool smartRecommendWatched;
    Action unwatchSmartRecommend;

    bool SmartRecommendNotifyOpen => smartRecommendNotify != null && !smartRecommendNotify.IsClosed && smartRecommendNotifyMovie != null;
    bool SmartRecommendBillingOpen => smartRecommendBilling != null && !smartRecommendBilling.IsClosed && smartRecommendBillingMovie != null;

    void WatchSmartRecommend()
    {
        if (smartRecommendWatched) return;
        smartRecommendWatched = true;
        var live = Ms2Godot.Net.LiveSession.Instance;
        Action<int> onRequested = code => OpenSmartRecommendNotify(code);
        Action<SmartRecommendBillingReply> onReply = reply =>
        {
            if (smartRecommendBilling is { } open) open.OnPacket(reply);
            else if (smartBillAsks.Bought(reply) is { } bought) SmartRecommendBought(bought); // the bill was closed meanwhile
        };
        if (live != null)
        {
            live.SmartRecommendRequested += onRequested;
            live.SmartRecommendBillingReceived += onReply;
        }
        unwatchSmartRecommend = () =>
        {
            if (live != null)
            {
                live.SmartRecommendRequested -= onRequested;
                live.SmartRecommendBillingReceived -= onReply;
            }
            if (smartRecommendNotify != null && smartRecommendNotifyMovie != null) smartRecommendNotify.CloseAtOnce();
            if (smartRecommendNotifyMovie != null) { smartRecommendNotifyMovie.Host.Unload(); smartRecommendNotifyMovie.QueueFree(); smartRecommendNotifyMovie = null; }
            smartRecommendNotify = null;
            (offerWaits, offerBox) = (null, default);
            if (smartRecommendBilling != null && smartRecommendBillingMovie != null) smartRecommendBilling.CloseAtOnce();
            if (smartRecommendBillingMovie != null) { smartRecommendBillingMovie.Host.Unload(); smartRecommendBillingMovie.QueueFree(); smartRecommendBillingMovie = null; }
            smartRecommendBilling = null;
            smartBillAsks.Clear();
            smartRecommendWatched = false;
            unwatchSmartRecommend = null;
        };
    }

    public void OpenSmartRecommendNotify(int recommendCode)
    {
        var item = hudModel.Tables.SmartRecommend.Find(recommendCode);
        if (item == null) return;
        OpenSmartRecommendNotifyItem(item);
    }

    public void OpenSmartRecommendNotifyItem(SmartRecommendItem item)
    {
        if (item == null) return;
        if (GuideRefusesOpen("SmartRecommendNotifyDialog")) return;
        WatchSmartRecommend();
        if (SmartRecommendNotifyOpen) smartRecommendNotify.Close();
        if (smartRecommendNotifyMovie != null) { smartRecommendNotifyMovie.Host.Unload(); smartRecommendNotifyMovie.QueueFree(); smartRecommendNotifyMovie = null; }
        (offerWaits, offerBox) = (item, default);
        PlaceOffer();
    }

    void ShowOffer(SmartRecommendItem item)
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        uint delayMs = (uint)Math.Max(0, FeatureElements.Constants(assets.Packs).Int("SmartRecommendNotify_DurationTick", 10_000));
        var c = new SmartRecommendNotifyDialogController
        {
            OpenBilling = OpenSmartRecommendBilling,
            PlaySound = key => FieldAudio.Instance?.PlayUi(key),
            ServerTick = () => (uint)Math.Max(0, live?.ServerTick ?? 0),
            CloseDelayMs = () => delayMs,
        };
        c.SetItem(item);
        c.Unloaded += () =>
        {
            if (smartRecommendNotify != c || smartRecommendNotifyMovie is not { } m) return;
            m.Host.Unload();
            m.QueueFree();
            smartRecommendNotifyMovie = null;
            smartRecommendNotify = null;
            offerBox = default;
        };
        smartRecommendNotify = c;
        smartRecommendNotifyMovie = NewOfferView();
        uiRoot.AddChild(smartRecommendNotifyMovie);
    }

    public void OpenSmartRecommendBilling(SmartRecommendItem item)
    {
        if (item == null) return;
        if (GuideRefusesOpen("SmartRecommendBillingDialog")) return;
        WatchSmartRecommend();
        if (SmartRecommendBillingOpen) smartRecommendBilling.Close();
        if (smartRecommendBillingMovie != null) { smartRecommendBillingMovie.Host.Unload(); smartRecommendBillingMovie.QueueFree(); smartRecommendBillingMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new SmartRecommendBillingDialogController
        {
            Send = p => live?.SendSmartRecommendBilling(p),
            PlayerMesos = () => hudModel.Player.Mesos,
            HasRequiredItem = (id, rank, count) =>
                live?.Items != null && live.Items.All.Where(s => s.Id == id && s.Rarity == rank).Sum(s => (long)s.Amount) >= count,
            SystemNoticeId = id => SystemNoticeText(hudModel.Tables.Common(id) ?? ""),
            OnPurchaseAccepted = SmartRecommendBought,
            Asks = smartBillAsks,
        };
        c.SetItem(item);
        c.Unloaded += () =>
        {
            if (smartRecommendBilling != c || smartRecommendBillingMovie is not { } m) return;
            m.Host.Unload();
            m.QueueFree();
            smartRecommendBillingMovie = null;
            smartRecommendBilling = null;
        };
        smartRecommendBilling = c;
        smartRecommendBillingMovie = NewSmartBillView();
        uiRoot.AddChild(smartRecommendBillingMovie);
    }

    /// <summary>UISmartRecommendBillingDialog::vfunc_79 (@0x14134cbd0, uismartrecommendbillingdialog.cpp:152-157): the notice of the item, and
    /// the offer goes, also while it waits for a place. An offer of something else that came meanwhile stays.</summary>
    void SmartRecommendBought(SmartRecommendItem item)
    {
        EnsureRewardNotify().ShowItemReward(item.ItemId, item.ItemRank);
        if (offerWaits?.Code == item.Code) offerWaits = null;
        if (SmartRecommendNotifyOpen && smartRecommendNotify.Item?.Code == item.Code) smartRecommendNotify.Close();
    }

    void SmartRecommendTick()
    {
        if (smartRecommendBilling is { } bill) bill.Tick(); else smartBillAsks.Expire();
        PlaceOffer();
        if (SmartRecommendNotifyOpen) smartRecommendNotify.Tick();
    }
}
