using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The attendance as the engine draws it: a window for the mouse, a page for fingers.</summary>
public partial class HudScene
{
    ProgressLook attendLook;
    ProgressLook AttendLook() => attendLook ??= new(AttendGiftCanvas.Movie, AttendGiftCanvas.Ask)
    {
        Shown = () => AttendGiftOpen ? attendGiftMovie : null, IsNative = () => attendGift?.Native != null,
        Again = () => { attendGift.Keep(); attendGiftMovie = OtherForm(attendGiftMovie, NewAttendView); },
    };

    MovieDialog NewAttendView()
    {
        var c = attendGift;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(AttendLook(), c, PhoneAttendGiftWindow.LayoutWidth,
            () => { var h = new AttendGiftWindowHost(c); return (h, (art, image, missing) => new AttendGiftCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneAttendGiftWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }
}
