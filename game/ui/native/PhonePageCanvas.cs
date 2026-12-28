using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of a phone's page that needs nothing but its parts. A slot whose part says which item it shows (<see cref="PhonePart.Shows"/>)
/// is drawn as every item slot; so is one of a <see cref="PhonePlainWindow"/> that names its item's binding.</summary>
sealed partial class PhonePageCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhonePageCanvas";
    /// <summary>What it draws, and the pictures and letters it draws it with (for the scripted runs and the picture check).</summary>
    public PhoneWindow Page { get; }
    public PhoneSet Set { get; }

    public PhonePageCanvas(string movie, PhoneWindowHost host, PhoneWindow page, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Page, Set) = (page, set);
        Name = NodeName;
    }

    WindowFilm film;
    /// <summary>The movie that plays (checks).</summary>
    internal VideoPlayerNode Film => film?.Player;

    protected override void Fill()
    {
        base.Fill();
        var plays = Page.Film;
        if (plays == null && film == null) return;
        film ??= new WindowFilm(this, assets.Packs, Page is PhoneGuideMovieWindow guide ? guide.View.Say : null);
        if (plays is { } f && Above(f.Area) is { } over) film.Show(over, new Rect2(f.Box.X, f.Box.Y, f.Box.W, f.Box.H), f.Movie); else film.Show(null, default, "");
    }

    /// <summary>The figure of a page that shows one, null while there is none.</summary>
    public Func<Texture2D> Figure;
    protected override void DrawPicture(PhoneArea area, DrawLayer layer)
    {
        if (Page is not PhoneSkillPreviewWindow { View.FigureShown: true } page || area != page.Figure || Figure?.Invoke() is not { } tex) return;
        layer.Pages.Add(tex);
        var at = page.Picture;
        RenderingServer.CanvasItemAddTextureRect(layer.Id, new Rect2(at.X, at.Y, at.W, at.H), tex.GetRid(), false, Colors.White);
    }

    readonly BagSlotLook look = new();
    readonly List<(string Name, object Value)> members = new();
    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part)
    {
        if (Page is PhonePlainWindow plain)
        {
            if (part.Binding == null) return null;
            members.Clear();
            look.Read(plain.ShownOn(part.Binding, members) ? members : null);
            return look;
        }
        if ((part.Shows as ItemInfoSlot ?? (part.Shows as PathReward)?.Reward) is not { } item || (Page as PhoneProgressWindow)?.Shown is not { } view) return null;
        look.Read(view.Members(item, members) ? members : null);
        return look;
    }

    protected override void DrawOver(PhoneArea area, PhonePart part, BagSlotLook look, DrawLayer layer)
    {
        if (part.Shows is not ItemInfoSlot || look.Total <= 0 || look.Remain <= 0) return;
        DrawClock(layer, Vector2.Zero, look, look.Remain, look.Total);
        (Page as PhoneProgressWindow)?.Cools(area);
    }
}
