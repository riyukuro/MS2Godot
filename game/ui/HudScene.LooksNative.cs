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

    // ---- the bill of the salons, the dye workshop and the wedding hall

    ProgressLook serviceBillLook;
    ProgressLook ServiceBillLook() => serviceBillLook ??= new(Native.ServiceBillCanvas.Movie, Native.ServiceBillCanvas.Ask)
    {
        Shown = () => BillOpen ? billMovie : null,
        IsNative = () => billDialog?.Native != null,
        Again = () => { if (billDialog.CanShowAgain) billMovie = billMovie.ReplacedBy(() => NewServiceBillView(billDialog)); },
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
    SceneGameBeautyShopController SceneExit => beautySceneMovie?.Host.Controller as SceneGameBeautyShopController;

    MovieDialog NewSceneExitView(SceneGameBeautyShopController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        SceneExitRoom? room = PhoneUi.Chosen(GetWindow()) ? SceneExitRoom.Of(PhoneUi.MetricsFor(GetWindow(), PhoneServiceBillWindow.LayoutWidth)) : null;
        return NewProgressView(sceneExitLook, c, 0, () => { var h = new SceneExitHost(c, room); return (h, (art, image, missing) => new Native.SceneExitCanvas(h, assets, art, image, missing)); }, null);
    }
}
