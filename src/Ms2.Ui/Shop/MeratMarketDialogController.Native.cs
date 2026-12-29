using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Shop;

/// <summary>The Meret Market in the window drawn by the engine: the same rows, answers and packets as the movie gets. What is shown goes
/// through <see cref="Show"/>, to the movie or to the window's own <see cref="MeratMarketView"/>.</summary>
public sealed partial class MeratMarketDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the market.</summary>
    public MeratMarketView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Make = members => Host.Obj(members);
            value.HasLuck = () => !Gms2;
            value.Narrows = category => Categories.SortFlags(CurrentListId(), category);
            value.OfferTip = row => GetTooltip([row.Oid, row.Index]);
            value.MusicPressed = OnModelCheck;
            value.MusicRewound = OnModelRefresh;
            value.MusicSought = OnModelReset;
            value.ModelHousePressed = OnModelHouse;
            value.OpenWorn = slot => { if (PreviewEquip.TryGetValue(slot, out var icon)) PreviewProduct(icon.Product); };
        }
    }
    MeratMarketView native;

    /// <summary>The offers whose luck was asked for: one press is one draw until the answer came or was given up.</summary>
    internal readonly OnceEach draws = new();
    bool OnNative(string name, object[] args) =>
        Native == null || !name.Equals("onClickRandomSalePick", StringComparison.OrdinalIgnoreCase) || args.Length == 0 || draws.Begin(ExtractOid(args[0]).GetHashCode());

    /// <summary>The tab the next view opens on; -1 when the market opens from outside.</summary>
    int againTab = -1;
    /// <summary>Another view takes this one's place while the market is open: it loads as at an opening, on the tab that shows. No request
    /// that is out is forgotten, so a purchase on its way stays the one.</summary>
    public void ShowAgain()
    {
        againTab = Tab;
        ResetPreviewSlot();
        CloseMusic();
        UnsubscribeImages();
        pendingIcons.Clear();
        pendingBlueprintImages.Clear();
        layerPage = null;
        Array.Clear(loaded);
        SendPending = SearchPending = false;
        searchTab = -1;
        loadDone = false;
        ResetPreviewState();
    }

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    /// <summary>A call to what shows the market, <paramref name="target"/> being the window or one of its pages.</summary>
    object Show(object target, string method, params object[] args) => Native != null ? Native.Take(target, method, args) : Host.Invoke(target, method, args);
    /// <summary>A row of a list, with its functions.</summary>
    object Row(Dictionary<string, object> row) => Native != null ? row : Host.ToAs(row);

    // ---- the preview

    bool wornDirty;
    /// <summary>What the shown figure wears changed: the icons follow at the next frame, however many of them there were.</summary>
    void ShowWorn() => wornDirty = Native != null;

    void TickNative()
    {
        draws.Expire();
        if (Native == null || !wornDirty || Host?.Entity == null || IsClosed) return;
        wornDirty = false;
        var worn = new List<MarketWorn>();
        foreach (var (slot, icon) in PreviewEquip.OrderBy(static p => p.Key))
        {
            if (IconMembers(icon) is not { } members) continue;
            // the item brings some of them too: the later one counts, as in the movie's object
            var of = new Dictionary<string, object>();
            foreach (var (key, value) in members) of[key] = value;
            worn.Add(new(slot, of.TryGetValue("iconPath", out var path) ? path as string ?? "" : "", of.TryGetValue("itemGrade", out var grade) ? Convert.ToInt32(grade, CultureInfo.InvariantCulture) : 0,
                MeratMarketRows.Key(icon.Product.Key), OpensProduct(icon), of, () => MeratProductTooltip.Of(Model, icon.Product, Host?.Player?.Translate, plain: Tab == 4)));
        }
        Native.ShowWorn(worn);
    }

    void ChangeNativeModel(int slot, AsObject data)
    {
        Native.ShowFigure(slot, data);
        changingModel = true;
        try { OnChangeModel([slot]); }
        finally { changingModel = false; }
        ShowWorn();
    }
}
