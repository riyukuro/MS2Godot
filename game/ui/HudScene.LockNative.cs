using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The item lock as the engine draws it: a window beside the bag, on phones a page with the bag inside.</summary>
public partial class HudScene
{
    ProgressLook lockLook;

    ProgressLook LockLook() => lockLook ??= new(ItemLockCanvas.Movie, ItemLockCanvas.Ask)
    {
        Shown = () => ItemLockOpen ? itemLockMovie : null, IsNative = () => itemLock?.Native != null,
        Again = () =>
        {
            itemLockMovie = OtherForm(itemLockMovie, NewLockView);
            // the page has shut the bag it held
            if (PhoneLock is { } page) page.OpenBag(); else itemLock.PlaceBesideInventory();
        },
    };

    PhoneLockWindow PhoneLock => ItemLockOpen ? lockLook?.Page as PhoneLockWindow : null;

    MovieDialog NewLockView()
    {
        var c = itemLock;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(LockLook(), c, PhoneWorkWindow.LayoutWidth,
            () =>
            {
                var h = new ItemLockWindowHost(c);
                return (h, (art, image, missing) => new ItemLockCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneLockWindow(kit);
                HoldBag(page);
                return (new PhoneLockHost(c, page), page);
            });
    }
}
