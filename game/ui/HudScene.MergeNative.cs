using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the item merge window (<see cref="Native.MergeCanvas"/>) and when its movie opens instead: with the option
/// "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    readonly DrawnLook mergeLook = new(Native.MergeCanvas.Movie, Native.MergeCanvas.Ask);

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewMergeView(ItemMergeOptionDialogController c, Action again)
    {
        c.Native = null;
        var art = BoardArt(mergeLook);
        if (NewPhoneMergeView(c, art, again) is { } phone) return phone;
        var native = art == null ? null : new MergeWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (native != null)
            m.View.ShowNative(new Native.MergeCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(mergeLook, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    /// <summary>The window for fingers; null when it is not the one to open now.</summary>
    MovieDialog NewPhoneMergeView(ItemMergeOptionDialogController c, Native.NativeWindowArt art, Action again)
    {
        if (art == null || mergeLook.PhoneBroken || PhoneEnchantSet() is not { } set) return null;
        var host = new PhoneMergeHost(c, new PhoneMergeWindow(set.Kit()));
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View.ShowNative(new Native.PhoneMergeCanvas(host, assets, set, art.Pictures, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"{mergeLook.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
            mergeLook.PhoneBroken = true;
            if (IsInsideTree()) again();
        }));
        return m;
    }

    /// <summary>The merge window for fingers while it is open.</summary>
    PhoneMergeWindow PhoneMerge => ItemMergeOpen && itemMergeMovie?.View?.Native is Native.PhoneMergeCanvas c ? c.Window : null;

    bool SayInPhoneMerge(string text) => PhoneMerge is { } open && SayInPhone(itemMergeMovie, open, text);

    void ShowMergeWindow()
    {
        if (ItemMergeOpen && (itemMerge.Native != null) == Settings.OriginalInventory) reopenItemMerge?.Invoke();
    }
}
