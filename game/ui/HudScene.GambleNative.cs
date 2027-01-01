using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The box of a talk's gamble as the engine draws it, over the talk's lower part; on phones the same film, larger.</summary>
public partial class HudScene
{
    ProgressLook gambleLook;

    ProgressLook GambleLook() => gambleLook ??= new(GambleArt.Movie, GambleCanvas.Ask)
    {
        Shown = () => GambleOpen ? gambleMovie : null, IsNative = () => gamble?.Native != null,
        Again = () => gambleMovie = OtherForm(gambleMovie, NewGambleView), Films = true,
    };

    MovieDialog NewGambleView()
    {
        var c = gamble;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(GambleLook(), c, PhoneGambleWindow.LayoutWidth,
            () =>
            {
                var h = new GambleWindowHost(c);
                return (h, (art, image, missing) => new GambleCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneGambleWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }
}
