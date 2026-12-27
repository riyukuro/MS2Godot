using Godot;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui;

/// <summary>The Meret Market's own drawing (<see cref="Native.MeratMarketCanvas"/>, on phones <see cref="PhoneMeratMarketWindow"/>); its
/// movie opens as the other windows' do.</summary>
public partial class HudScene
{
    ProgressLook meratMarketLook;
    Action releaseMeratAvatar;

    ProgressLook MeratMarketLook() => meratMarketLook ??= new(Native.MeratMarketCanvas.Movie, Native.MeratMarketCanvas.Ask)
    {
        Shown = () => meratMarket is { IsClosed: false } ? meratMarketMovie : null,
        IsNative = () => meratMarket?.Native != null,
        Again = () =>
        {
            var c = meratMarket;
            c.ShowAgain();
            releaseMeratAvatar?.Invoke();
            meratMarketMovie = meratMarketMovie.ReplacedBy(() => NewMeratMarketView(c));
        },
    };

    MovieDialog NewMeratMarketView(MeratMarketDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        MeratMarketWindowHost host = null;
        MovieDialog m = null;
        m = NewProgressView(MeratMarketLook(), c, PhoneMeratMarketWindow.LayoutWidth,
            () => { host = new MeratMarketWindowHost(c); return (host, (art, image, missing) => new Native.MeratMarketCanvas(host, Native.MeratMarketCanvas.AvatarUrl(c.Host.Id), assets, art, image, missing)); },
            kit => { var page = new PhoneMeratMarketWindow(kit); return (new PhoneMeratMarketHost(c, page), page); });
        HookMeratMarketAvatar(m, c);
        // the view asks for the figure's picture before the one who makes it is hooked in
        (m.View?.Native as Native.MeratMarketCanvas)?.Look();
        return m;
    }

    MeratMarketWindow NativeMeratMarket => (meratMarketMovie?.View?.Native as Native.MeratMarketCanvas)?.Window;

    /// <summary>Scripted runs: a window point on each shown place of a kind.</summary>
    List<Vector2> NativeMarketPoints(MeratMarketWindow w, MeratSpot part)
    {
        var list = new List<Vector2>();
        if (meratMarketMovie?.Host.Entity is not Ms2.Avm2.Flash.AsDisplayObject e) return list;
        for (int i = 0; w.PlaceOf(part, i) is { } at; i++)
            list.Add(meratMarketMovie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + at.X + at.Width / 2), (float)(e.y + at.Y + at.Height / 2)));
        return list;
    }
}
