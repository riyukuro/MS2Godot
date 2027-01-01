using System;
using System.Linq;
using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>Where the stack of minimized offers stands, what is kept of it and of its offers from one login to the next, and its form without
/// the movie (ours).</summary>
public sealed partial class AdPushDialogController
{
    const string AccountFile = "AdPushDialogAccount";

    /// <summary>The cards in place of the movie's; null while the movie is shown.</summary>
    public NativeAdPushBadges Native { get; private set; }

    /// <summary>The account's settings folder: an offer that one account buys once is remembered there (AdPushEntityLimitedBundle::vfunc_7
    /// @0x140e439a0).</summary>
    public Func<ICharacterFolder> AccountFolder = static () => null;
    /// <summary>The minimap (0x4e29): whether it is loaded and its left edge; null for none.</summary>
    public Func<(bool Loaded, double? X)?> Minimap = static () => null;
    /// <summary>The event board (0x4f01), when it is there: whether it is loaded, its left edge and its width.</summary>
    public Func<(bool Loaded, double X, double Width)?> EventBoard = static () => null;
    /// <summary>PlayerInfo's HasDTReward.</summary>
    public Func<bool> HasDtReward = static () => false;

    /// <summary>An offer is minimized, so the row has a card.</summary>
    public bool HasBadges
    {
        get
        {
            foreach (var entity in active.Values) if (entity.Minimized) return true;
            return false;
        }
    }

    /// <summary>The player's own place of the stack, as a share of the stage.</summary>
    float rateX, rateY;
    /// <summary>Where the stack was put last: it stands elsewhere once the player has dragged it.</summary>
    (double X, double Y) put;
    DialogSettings loaded, saved = new("AdPushDialog"), accountLoaded, accountSaved = new("AdPushDialog");

    public override void OnLoadCompleteBeforeBase()
    {
        base.OnLoadCompleteBeforeBase();
        Native = PartHost is { } own
            ? new NativeAdPushBadges(Host, own)
            {
                Opened = id => { if (active.TryGetValue(id, out var entity)) entity.SetMinimized(false); },
                Resized = () => { if (Native is { Dragging: false }) PlaceAgain(); },
            }
            : null;
        limitedBundle = Native?.Root ?? Host?.Child("m_limitedBundle");
    }

    // ---- the place

    bool InTheRow => Model?.AlignWidgets is { } row && row.HasWidgetForEntity(this, false);

    /// <summary>UIAdPushDialog::ShowOrRetry (@0x140e41c60): the row of widgets is laid out again when the stack stands in it, else its own
    /// place is looked for.</summary>
    void ShowOrRetry()
    {
        if (InTheRow) Model.AlignWidgets.RequestLayout(false);
        else showStateDirty = true;
    }

    void PlaceAgain()
    {
        if (Host?.Entity == null) return;
        ShowOrRetry();
        if (showStateDirty) FixPosition();
    }

    /// <summary>UIAdPushDialog::OnDirtyPos (@0x140e42210).</summary>
    void OnDirtyPos() => PlaceAgain();

    /// <summary>UIAdPushDialog::vfunc_43 (@0x140e404c0).</summary>
    public override void Layout(double stageW, double stageH) => FixPosition(stageW, stageH);

    /// <summary>UIAdPushDialog::vfunc_44 (@0x140e40550): the row of widgets places the stack, not the dialog. The original gives the row the
    /// stack's left edge though its cards lie to the left of its place, so it stands its own width too far left and the next widget lies on
    /// it; the engine's cards end where the row says.</summary>
    internal override int AlignTo(int alignType, int dx, int dy)
    {
        Host.Align(Host.Entity, 5, 0, 0);
        if (limitedBundle == null) return 0;
        if (Native is not { } own)
        {
            Host.Align(limitedBundle, alignType, dx, dy);
            put = StackPlace();
            return (int)Math.Ceiling(Rt.ToNumber(Host.Get(limitedBundle, "width")));
        }
        int wide = (int)Math.Ceiling(own.Row * own.Root.scaleX), high = (int)Math.Ceiling(NativeAdPushBadges.Height * own.Root.scaleY);
        Host.Align(own.Root, alignType, dx + wide, dy, wide, high);
        put = StackPlace();
        return wide;
    }

    (double X, double Y) StackPlace() => (Rt.ToNumber(Host.Get(limitedBundle, "x")), Rt.ToNumber(Host.Get(limitedBundle, "y")));

    /// <summary>UIAdPushDialog::FixPosition (@0x140e42250): the player's own place while it is on the stage, else beside the minimap or in the
    /// corner; beside the event board when that would lie on it.</summary>
    public void FixPosition(double stageW = 0, double stageH = 0)
    {
        if (limitedBundle == null || Host?.Player == null) return;
        bool again = showStateDirty;
        showStateDirty = false;
        if (stageW <= 0 && Host.Player.Stage != null) stageW = Rt.ToNumber(Host.Get(Host.Player.Stage, "stageWidth"));
        if (stageH <= 0 && Host.Player.Stage != null) stageH = Rt.ToNumber(Host.Get(Host.Player.Stage, "stageHeight"));
        if (stageW <= 0) stageW = 1280;
        if (stageH <= 0) stageH = 720;
        const double margin = 100.0;
        double x = rateX * stageW, y = rateY * stageH;
        if (EditAlign != 0 && x >= margin && x <= stageW + margin && y >= 0 && y <= stageH)
        {
            if (again && BesideEventBoard(x) is { } beside) x = beside;
        }
        else
        {
            (x, y) = DefaultBadgePosition(stageW);
            if (BesideMinimap() is { } edge) (x, y) = (edge, 0);
            if (BesideEventBoard(x) is { } beside) x = beside;
        }
        if (Native is { Row: > 0 } own) (x, y) = own.OnStage(x, y);
        Host.Set(limitedBundle, "x", x);
        Host.Set(limitedBundle, "y", y);
        put = StackPlace();
    }

    /// <summary>UIAdPushDialog::FindDirtyPos (@0x140e41d80).</summary>
    double? BesideMinimap()
    {
        if (Minimap() is not { Loaded: true, X: { } edge }) return null;
        return Native != null ? edge : edge - Math.Ceiling(Rt.ToNumber(Host.Get(limitedBundle, "width")));
    }

    /// <summary>UIAdPushDialog::FindMinimizePos (@0x140e41f30).</summary>
    double? BesideEventBoard(double x)
    {
        if (EventBoard() is not { } board) return null;
        if (board.Loaded) return board.Width > 10 && Math.Abs(board.X - x) < board.Width ? board.X : null;
        if (HasDtReward()) ShowOrRetry();
        return null;
    }

    protected override bool DragMovedNothing => Native is { } own ? !own.Moved : base.DragMovedNothing;

    // ---- what is kept

    /// <summary>UIAdPushDialog::vfunc_4 (@0x140e3f590): the character's file has the stack's place and the offers, the account's those that an
    /// account buys once, without the ones whose sale is over. Ours: the place is written once the player has chosen one, and with
    /// editAlign, so that it is still the player's after the next login; the original puts the stack back into its row.</summary>
    public override void SaveTransform()
    {
        if (Host?.Entity == null) return;
        TakePlace();
        if (Host.Folder is not { } folder) return;
        foreach (var entity in active.Values) SaveEntity(entity);
        if (EditAlign != 0 && limitedBundle != null)
        {
            saved.Set("limitedbundle", "editAlign", EditAlign);
            saved.Set("limitedbundle", "rateX", rateX);
            saved.Set("limitedbundle", "rateY", rateY);
        }
        folder.Write(TypeName + ".xml", saved.ToString());
        if (AccountFolder() is not { } account) return;
        long now = ServerTime();
        foreach (var node in accountSaved.Root.Elements().ToArray())
            if (Number(node, "saleEndTime") is > 0 and var end && end <= now) node.Remove();
        account.Write(AccountFile + ".xml", accountSaved.ToString());
    }

    /// <summary>The place the player has dragged the stack to is the player's from then on, also where nothing can be written.</summary>
    void TakePlace()
    {
        if (EditAlign == 0 || limitedBundle == null) return;
        var (w, h) = StageSize();
        var at = StackPlace();
        if (at != put && w > 0 && h > 0) (rateX, rateY, put) = ((float)(at.X / w), (float)(at.Y / h), at);
    }

    /// <summary>UIAdPushDialog::vfunc_5 (@0x140e3f9b0).</summary>
    public override void LoadTransform()
    {
        if (Host?.Folder is not { } folder) return;
        loaded = DialogSettings.Parse(TypeName, folder.Read(TypeName + ".xml"));
        saved = new DialogSettings(TypeName);
        accountLoaded = DialogSettings.Parse(TypeName, AccountFolder()?.Read(AccountFile + ".xml"));
        accountSaved = accountLoaded == null ? new DialogSettings(TypeName) : DialogSettings.Parse(TypeName, accountLoaded.ToString());
        if (loaded == null) return;
        loaded.Get("limitedbundle", "editAlign", ref EditAlign);
        loaded.Get("limitedbundle", "rateX", ref rateX);
        loaded.Get("limitedbundle", "rateY", ref rateY);
    }

    /// <summary>AdPushEntityLimitedBundle::vfunc_7 (@0x140e439a0).</summary>
    static bool OfTheAccount(AdPushEntityLimitedBundle entity) => entity.Product.Premium?.BuyLimit == 1;
    /// <summary>AdPushEntityLimitedBundle::GetLimitedBundleName (@0x140e01de0).</summary>
    static string NodeName(AdPushEntityLimitedBundle entity) => "limited_" + entity.Product.Premium.Id;

    static XElement Node(DialogSettings of, string name) =>
        of?.Root.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));

    static long Number(XElement node, string name) =>
        long.TryParse((string)node.Attribute(name), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long v) ? v : 0;

    /// <summary>AdPushEntityLimitedBundle::vfunc_4 (@0x140e43590): a sold out offer has no entry.</summary>
    void SaveEntity(AdPushEntityLimitedBundle entity)
    {
        if (entity?.Product.Premium is not { } offer) return;
        var to = OfTheAccount(entity) ? accountSaved : saved;
        Node(to, NodeName(entity))?.Remove();
        if (MeratProductRules.IsSoldOut(offer)) return;
        var node = new DialogSettings(NodeName(entity));
        node.Root.SetAttributeValue("marketSN", offer.Id);
        node.Root.SetAttributeValue("minimize", entity.Minimized ? "true" : "false");
        node.Root.SetAttributeValue("endTime", entity.EndTime);
        node.Root.SetAttributeValue("saleEndTime", offer.EndDate);
        if (entity.HasMaximizePos && Host?.Entity != null)
        {
            var (w, h) = StageSize();
            if (w > 0 && h > 0)
            {
                node.Set("transform", "rateX_maximize", (float)(entity.MaximizeX / w));
                node.Set("transform", "rateY_maximize", (float)(entity.MaximizeY / h));
            }
        }
        to.Root.Add(node.Root);
    }

    /// <summary>UIAdPushDialog::FindLoadedEntry (@0x140e41280) and AdPushEntityLimitedBundle::vfunc_5 (@0x140e437f0): the offer is minimized
    /// again when the player had minimized it, and its time goes on from where it was.</summary>
    void RestoreEntity(AdPushEntityLimitedBundle entity)
    {
        if (entity.Product.Premium == null) return;
        string name = NodeName(entity);
        if (((OfTheAccount(entity) ? Node(accountLoaded, name) : null) ?? Node(loaded, name)) is not { } node) return;
        (float, float)? place = null;
        float x = -1, y = -1;
        var at = DialogSettings.Parse(node.Name.LocalName, node.ToString());
        at.Get("transform", "rateX_maximize", ref x);
        at.Get("transform", "rateY_maximize", ref y);
        var (w, h) = StageSize();
        if (x >= 0 && y >= 0 && w > 0 && h > 0) place = ((float)(x * w), (float)(y * h));
        entity.Restore((string)node.Attribute("minimize") is "true" or "1", Number(node, "endTime"), place);
    }
}
