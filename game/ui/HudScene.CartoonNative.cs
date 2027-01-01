using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The story book as the engine draws it; on phones a page.</summary>
public partial class HudScene
{
    ProgressLook cartoonLook;

    ProgressLook CartoonLook() => cartoonLook ??= new(CartoonCanvas.Movie, CartoonCanvas.Ask)
    {
        Shown = () => CartoonOpen ? cartoonMovie : null, IsNative = () => cartoon?.Native != null,
        Again = () => cartoonMovie = OtherForm(cartoonMovie, NewCartoonView),
    };

    MovieDialog NewCartoonView()
    {
        var c = cartoon;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(CartoonLook(), c, PhoneCartoonWindow.LayoutWidth,
            () =>
            {
                var h = new CartoonWindowHost(c);
                return (h, (art, image, missing) => new CartoonCanvas(h, c.Book, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneCartoonWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }
}
