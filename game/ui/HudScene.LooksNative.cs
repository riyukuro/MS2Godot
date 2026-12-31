using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the premium club, the offer that slides in, the salons with their bill and the wardrobe: more rows of
/// <see cref="ProgressLooks"/>.</summary>
public partial class HudScene
{
    // ---- the premium club

    ProgressLook vipLook;
    ProgressLook VipLook() => vipLook ??= new(Native.VipCanvas.Movie, Native.VipCanvas.Ask)
    {
        Shown = () => VipDialogOpen ? vipMovie : null,
        IsNative = () => vipDialog?.Native != null,
        Again = () => vipMovie = vipMovie.ReplacedBy(NewVipView),
    };

    MovieDialog NewVipView()
    {
        var c = vipDialog;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(vipLook, c, PhoneVipWindow.LayoutWidth,
            () => { var h = new VipWindowHost(c); return (h, (art, image, missing) => new Native.VipCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneVipWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the shop of the premium club

    ProgressLook vipGoodsLook;
    ProgressLook VipGoodsLook() => vipGoodsLook ??= new(Native.VipGoodsShopCanvas.Movie, Native.VipGoodsShopCanvas.Ask)
    {
        Shown = () => VipGoodsShopOpen ? vipGoodsShopMovie : null,
        IsNative = () => vipGoodsShop?.Native != null,
        Again = () => vipGoodsShopMovie = vipGoodsShopMovie.ReplacedBy(NewVipGoodsShopView),
    };

    MovieDialog NewVipGoodsShopView()
    {
        var c = vipGoodsShop;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(vipGoodsLook, c, PhoneVipGoodsShopWindow.LayoutWidth,
            () => { var h = new VipGoodsShopWindowHost(c); return (h, (art, image, missing) => new Native.VipGoodsShopCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneVipGoodsShopWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the offer that slides in

    ProgressLook offerLook;
    ProgressLook OfferLook() => offerLook ??= new(Native.OfferCanvas.Movie, Native.OfferCanvas.Ask)
    {
        Shown = () => SmartRecommendNotifyOpen ? smartRecommendNotifyMovie : null,
        IsNative = () => smartRecommendNotify?.Native != null,
        Again = () => smartRecommendNotifyMovie = smartRecommendNotifyMovie.ReplacedBy(NewOfferView),
    };
    PhoneOfferWindow phoneOffer;

    MovieDialog NewOfferView()
    {
        var c = smartRecommendNotify;
        (c.Native, phoneOffer) = (null, null);
        _ = ProgressLooks;
        return NewProgressView(offerLook, c, PhoneOfferWindow.LayoutWidth,
            () => { var h = new OfferWindowHost(c); return (h, (art, image, missing) => new Native.OfferCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = phoneOffer = new PhoneOfferWindow(kit);
                c.Native = page.View;
                PlacePhoneOffer();
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; if (phoneOffer == page) phoneOffer = null; }), page);
            });
    }

    /// <summary>The offer's card stands at the right over the buttons of the game.</summary>
    void PlacePhoneOffer()
    {
        if (phoneOffer is not { } page) return;
        var screen = PhoneUi.ScreenOf(GetWindow());
        var (_, _, _, floor) = FreeAbove(screen, 0);
        page.PutAt((int)floor - page.Kit.M.Gap);
    }

    // ---- the bill of an offer

    ProgressLook smartBillLook;
    ProgressLook SmartBillLook() => smartBillLook ??= new(Native.SmartBillCanvas.Movie, Native.SmartBillCanvas.Ask)
    {
        Shown = () => SmartRecommendBillingOpen ? smartRecommendBillingMovie : null,
        IsNative = () => smartRecommendBilling?.Native != null,
        Holds = () => !smartRecommendBilling.CanShowAgain,
        Again = () => smartRecommendBillingMovie = smartRecommendBillingMovie.ReplacedBy(NewSmartBillView),
    };

    MovieDialog NewSmartBillView()
    {
        var c = smartRecommendBilling;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(smartBillLook, c, PhoneSmartBillWindow.LayoutWidth,
            () => { var h = new SmartBillWindowHost(c); return (h, (art, image, missing) => new Native.SmartBillCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneSmartBillWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the salons

    ProgressLook salonsLook;
    ProgressLook SalonsLook() => salonsLook ??= new(Native.SalonsCanvas.Movie, Native.SalonsCanvas.Ask)
    {
        Shown = () => BeautyListOpen ? beautyListMovie : null,
        IsNative = () => beautyList?.Native != null,
        Again = () => beautyListMovie = beautyListMovie.ReplacedBy(NewSalonsView),
    };

    MovieDialog NewSalonsView()
    {
        var c = beautyList;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(salonsLook, c, PhoneSalonsWindow.LayoutWidth,
            () => { var h = new SalonsWindowHost(c); return (h, (art, image, missing) => new Native.SalonsCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneSalonsWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the salon itself: the hair, the make-up, the face and the skin

    ProgressLook beautyLook;
    ProgressLook BeautyLook() => beautyLook ??= new(Native.BeautyCanvas.Movie, Native.BeautyCanvas.Ask)
    {
        Shown = () => beautyMovie,
        IsNative = () => Beauty?.Native != null,
        // the looks, the tried one and its colours are the controller's: another drawing of them is a new window of the same salon
        Holds = () => Beauty?.CanShowAgain != true,
        Again = () => { if (Beauty is { } c) { beautyMovie = beautyMovie.ReplacedBy(() => NewBeautyView(c)); ShowSceneExit(); } },
    };
    BeautyShopDialogController Beauty => beautyMovie?.Host.Controller as BeautyShopDialogController;

    MovieDialog NewBeautyView(BeautyShopDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        beautyGuideVideo = null;
        var m = NewProgressView(beautyLook, c, PhoneBeautyWindow.LayoutWidth,
            () => { var h = new BeautyWindowHost(c); return (h, (art, image, missing) => new Native.BeautyCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneBeautyWindow(kit); return (new PhoneBeautyHost(c, page), page); });
        // the bill is modal (UIModalDialog vfunc_8 @0x141a55380): no mouse reaches the shop, and its move and attack channels of s_keyInput are
        // held (BillDialogController is a ModalDialogController); after a buy the root's input stays off until the answer (:1860)
        m.View.Blocked = () => BillOpen || c.InputOff && c.Native == null;    // the own window can be left while the answer is on its way
        if (c.Native != null) { c.Native.Pixels = () => m.View.PixelsPerUnit; return m; }
        // BeautyShopDialog.initData -> m_movieGuideDialog.initData(guideCategory, guideMoviePath) puts a looped VideoPlayer (m_moviePlayer,
        // 320x200) in m_movie and plays the path (Common/Customize_Hair.usm, Customize_MakeUp.usm); the host draws its picture. close
        // stops and nulls the player (the host stops with it), and the video is the movie's child: it goes with the dialog.
        m.AddChild(beautyGuideVideo = new MovieVideo(m, assets.Packs, () => m.Host.Child("m_movieGuideDialog") is { } g ? m.Host.Get(g, "m_moviePlayer") : null));
        return m;
    }

    // ---- the bill of the salons, the dye workshop and the wedding hall

    ProgressLook serviceBillLook;
    ProgressLook ServiceBillLook() => serviceBillLook ??= new(Native.ServiceBillCanvas.Movie, Native.ServiceBillCanvas.Ask)
    {
        Shown = () => BillOpen ? billMovie : null,
        IsNative = () => billDialog?.Native != null,
        Holds = () => !billDialog.CanShowAgain,
        Again = () => billMovie = billMovie.ReplacedBy(() => NewServiceBillView(billDialog)),
    };

    MovieDialog NewServiceBillView(BillDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        var m = NewProgressView(serviceBillLook, c, PhoneServiceBillWindow.LayoutWidth,
            () => { var h = new ServiceBillWindowHost(c); return (h, (art, image, missing) => new Native.ServiceBillCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneServiceBillWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
        // Modal.popUp moves it to the layer of the popups (34): the salon hides that of the dialogs (25)
        m.DepthLayer = CommonDepth.PopupModal;
        return m;
    }

    // ---- the button that leaves a salon

    ProgressLook sceneExitLook;
    ProgressLook SceneExitLook() => sceneExitLook ??= new(Native.SceneExitCanvas.Movie, Native.SceneExitCanvas.Ask)
    {
        Paged = false,
        Shown = () => beautySceneMovie,
        IsNative = () => SceneExit?.Native != null,
        Again = () => beautySceneMovie = beautySceneMovie.ReplacedBy(() => NewSceneExitView(SceneExit)),
    };
    /// <summary>The salon's page of a phone has a cross of its own, which leaves the scene as the button does: one of them shows.</summary>
    void ShowSceneExit()
    {
        if (beautySceneMovie != null) beautySceneMovie.Visible = beautyMovie?.View?.Native is not Native.PhonePageCanvas;
    }
    SceneGameBeautyShopController SceneExit => beautySceneMovie?.Host.Controller as SceneGameBeautyShopController;

    MovieDialog NewSceneExitView(SceneGameBeautyShopController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        SceneExitRoom? room = PhoneUi.Chosen(GetWindow()) ? SceneExitRoom.Of(PhoneUi.MetricsFor(GetWindow(), PhoneServiceBillWindow.LayoutWidth)) : null;
        return NewProgressView(sceneExitLook, c, 0, () => { var h = new SceneExitHost(c, room); return (h, (art, image, missing) => new Native.SceneExitCanvas(h, assets, art, image, missing)); }, null);
    }

    // ---- the wardrobe

    ProgressLook closetLook;
    ProgressLook ClosetLook() => closetLook ??= new(Native.ClosetCanvas.Movie, Native.ClosetCanvas.Ask)
    {
        Shown = () => ClosetOpen ? closetMovie : null,
        IsNative = () => closet?.Native != null,
        Again = () => { closet.ShowAgain(); closetMovie = closetMovie.ReplacedBy(() => NewClosetView(closet)); },
    };

    MovieDialog NewClosetView(ClosetDialogController c)
    {
        var view = new ClosetView();
        return NewViewOf(ClosetLook(), c, view, v => c.Native = v, () => c.Native, PhoneClosetWindow.LayoutWidth,
            released =>
            {
                var h = new ClosetWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.ClosetCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneClosetWindow(kit, view) { HasKeys = static () => SystemKeyboard.KeysAtHand });
    }
}
