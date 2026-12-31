using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The appraise of a treasure map as the engine draws it, beside the talk it belongs to; on phones a page over it.</summary>
public partial class HudScene
{
    ProgressLook treasureMapLook;

    ProgressLook TreasureMapLook() => treasureMapLook ??= new(ItemTreasureMapCanvas.Movie, ItemTreasureMapCanvas.Ask)
    {
        Shown = () => TreasureMapOpen ? treasureMapMovie : null, IsNative = () => treasureMap?.Native != null,
        Again = () => treasureMapMovie = OtherForm(treasureMapMovie, NewTreasureMapView),
    };

    MovieDialog NewTreasureMapView()
    {
        var c = treasureMap;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(TreasureMapLook(), c, PhoneTreasureMapWindow.LayoutWidth,
            () =>
            {
                var h = new ItemTreasureMapWindowHost(c);
                return (h, (art, image, missing) => new ItemTreasureMapCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneTreasureMapWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }
}
