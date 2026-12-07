using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIRandomCoupon (0x4f99) on the HUD: the coupon pick animation the Merat market gives (SetPick, uirandomcoupon.cpp,
/// driven by CMeratMarketMan::OnRandomCouponPick, meratmarketman.cpp:2581).
/// </summary>
public partial class HudScene
{
    RandomCouponController randomCoupon;
    MovieDialog randomCouponMovie;

    /// <summary>SetProduct + SetPick(mode, a, coupon, name): mode 0 shows nothing; a pick already up is replaced.</summary>
    public void OpenRandomCoupon(int mode, int a, int coupon, string name, object product = null)
    {
        if (mode == 0) return;
        CloseRandomCoupon();
        var c = new RandomCouponController
        {
            PlaySound = key => FieldAudio.Instance?.PlayUi(key),
            // uirandomcoupon.cpp:133 (onButtonShow): FindMeratMarketDialog(0x4ec1)->OnProductSelected(m_spProduct).
            ProductSelected = p =>
            {
                if (meratMarket is { IsClosed: false } && p is Ms2.Net.Packets.MeratProduct mp)
                    meratMarket.OnProductSelected(mp);
            },
        };
        c.Hidden += CloseRandomCoupon;
        randomCoupon = c;
        randomCouponMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        // UIRandomCoupon sets m_2c = 0x23 (uirandomcoupon.cpp:81) and UIHeadUpDisplay::vfunc_2 loads its movie at that depth
        // (LoadSwf(m_2c, m_44, 0), uiheadupdisplay.cpp:59; UIRandomCoupon is a UIHeadUpDisplay, uirandomcoupon.h:18): CommonDepth.GuideEvent, after the guide event (loaded at init), so the guide's tip and arrows
        // stay under the pick
        ((Node)guideEventLayer ?? uiRoot).AddChild(randomCouponMovie);
        if (product != null) c.SetProduct(product);
        c.SetPick(mode, a, coupon, name);
    }

    void CloseRandomCoupon()
    {
        if (randomCouponMovie == null) return;
        var m = randomCouponMovie;
        randomCouponMovie = null;
        randomCoupon = null;
        m.Host.Unload();
        m.QueueFree();
    }

    public string RandomCouponText() => randomCoupon == null
        ? "closed"
        : $"open load={randomCouponMovie?.Loaded} mode={randomCoupon.Mode} coupon={randomCoupon.Coupon} button={randomCoupon.ButtonShown}";
}
