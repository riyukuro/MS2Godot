using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the dismantle and the donation window (<see cref="Native.BreakCanvas"/>) and when their movies open instead:
/// with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    readonly DrawnLook dismantleLook = new(Native.BreakCanvas.DismantleMovie, Native.BreakCanvas.AskDismantle),
        donationLook = new(Native.BreakCanvas.DonationMovie, Native.BreakCanvas.AskDonation);

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewBreakView(ItemBreakDialogController c, bool donation, Action again)
    {
        c.Native = null;
        var look = donation ? donationLook : dismantleLook;
        var art = BoardArt(look);
        if (NewPhoneBreakView(c, look, art, again) is { } phone) return phone;
        var native = art == null ? null : new BreakWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (native != null)
            m.View.ShowNative(new Native.BreakCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(look, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    /// <summary>The window for fingers with the bag inside it; null when it is not the one to open now.</summary>
    MovieDialog NewPhoneBreakView(ItemBreakDialogController c, DrawnLook look, Native.NativeWindowArt art, Action again)
    {
        if (art == null || look.PhoneBroken || !PhoneUi.Chosen(GetWindow()) || PhoneUi.For(assets, GetWindow(), PhoneWorkWindow.LayoutWidth) is not { } set) return null;
        var win = new PhoneBreakWindow(set.Kit(), c.Kind);
        HoldBag(win);
        var host = new PhoneBreakHost(c, win);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View.ShowNative(new Native.PhoneBreakCanvas(host, assets, set, art.Pictures, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"{look.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
            look.PhoneBroken = true;
            if (IsInsideTree()) again();
        }));
        return m;
    }

    /// <summary>The bag is inside the page: the one that covers the screen would only lie under it.</summary>
    void HoldBag(PhoneWorkWindow win)
    {
        if (phoneBag != null && inventory is { IsClosed: false } under) under.CloseAtOnce();
        win.OpenBag = () => ShowShopBag(CreateShopBag(), win);
        win.ShutBag = () => { if (win.Bag is { } bag && inventory == bag.Controller && !inventory.IsClosed) inventory.CloseAtOnce(); };
    }

    PhoneBreakWindow PhoneBreak => ItemBreakOpen && itemBreakMovie?.View?.Native is Native.PhoneBreakCanvas c ? c.Window : null;
    /// <summary>The page with the bag inside that is open, and its view.</summary>
    PhoneWorkWindow PhoneWork => (PhoneWorkWindow)PhoneBreak ?? PhoneLock;

    bool SayInPhoneWork(string text) => PhoneBreak is { } open && SayInPhone(itemBreakMovie, open, text);

    void ShowBreakWindow()
    {
        if (ItemBreakOpen && (itemBreak.Native != null) == Settings.OriginalInventory) reopenItemBreak?.Invoke();
    }
}
