using System.Globalization;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneSelectBoxWindow"/>.</summary>
sealed partial class PhoneSelectBoxCanvas(PhoneSelectBoxHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, host.Movie)
{
    static readonly StringName NodeName = "PhoneSelectBoxCanvas";

    public PhoneSelectBoxWindow Window { get; } = host.Window;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => null;             // the window has none
    protected override int FilmSlots => 0;
    protected override string BindingOf(int shown) => null;
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm() => default;
}

/// <summary>Draws <see cref="PhoneMultiOpenWindow"/>.</summary>
sealed partial class PhoneMultiOpenCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneMultiOpenCanvas";
    public PhoneMultiOpenWindow Window { get; }
    readonly PhoneMultiOpenHost host;
    readonly BagSlotLook look = new();
    readonly List<(string, object)> members = new(48);

    public PhoneMultiOpenCanvas(PhoneMultiOpenHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(host.Movie, host, assets, set.Art, set.Ink, image, missing) => (this.host, Window, Name) = (host, host.Window, NodeName);

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part)
    {
        members.Clear();
        if (part.Binding == null || !host.Members(part.Binding, members)) return null;
        look.Read(members);
        return look;
    }
}

/// <summary>Draws <see cref="PhonePreviewWindow"/>; the figure is a picture its owner makes when it is asked for.</summary>
sealed partial class PhonePreviewCanvas(PhonePreviewHost host, object owner, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, host.Movie)
{
    static readonly StringName NodeName = "PhonePreviewCanvas";
    readonly Func<string, Texture2D> image = image;
    string figure;
    PhoneRect figureOf;

    public PhonePreviewWindow Window { get; } = host.Window;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => null;             // the window has none
    protected override int FilmSlots => 0;
    protected override string BindingOf(int shown) => null;
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm() => default;

    protected override void DrawPicture(PhoneArea area, DrawLayer layer)
    {
        base.DrawPicture(area, layer);
        if (area != Window.Items || Window.Figure is not { Empty: false } f) return;
        if (figure == null || figureOf != f) (figure, figureOf) = (string.Create(CultureInfo.InvariantCulture, $"img://{owner}:avatar/{f.W}/{f.H}"), f);
        if (image(figure) is not { } picture) return;
        layer.Pages.Add(picture);
        RenderingServer.CanvasItemAddTextureRect(layer.Id, new Rect2(f.X, f.Y, f.W, f.H), picture.GetRid());
    }
}

/// <summary>Draws <see cref="PhoneOpenBoxWindow"/>: the machine or the box is the desktop window's own, larger, and so are the cards of the pets.</summary>
sealed partial class PhoneOpenBoxCanvas : PhoneUpgradeCanvas
{
    static readonly StringName NodeName = "PhoneOpenBoxCanvas";
    public PhoneOpenBoxWindow Window { get; }
    readonly PhoneOpenBoxHost host;
    readonly NativePictures boxPictures;
    readonly PetCards cards;
    OpenBoxBoard drawn;
    int frame = -1;

    /// <param name="pictures">The box's own, those of the desktop's window.</param>
    public PhoneOpenBoxCanvas(PhoneOpenBoxHost host, object owner, UiAssets assets, PhoneSet set, NativePictures pictures, Func<string, Texture2D> image, Action<string> missing)
        : base(host, host.Window, assets, set, image, missing, host.Movie)
    {
        (this.host, Window, boxPictures) = (host, host.Window, pictures);
        cards = new PetCards(this, pictures, image, owner);
    }

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new OpenBoxArt(this, boxPictures, Window.Film, () => Window.Board);
    protected override Vector2 FilmCorner => PhoneOpenBoxWindow.FilmPart(Window.Board.Kind) is var part ? new Vector2(-(float)part.X, -(float)part.Y) : default;
    protected override int FilmSlots => OpenBoxArt.SlotsOf(Window.Board.Kind);
    protected override string BindingOf(int shown) => OpenBoxArt.BindingOf(Window.Board, shown);
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var was = (Moved: frame != Window.Film.Ran, Shown: !ReferenceEquals(drawn, Window.Board));
        (frame, drawn) = (Window.Film.Ran, Window.Board);
        return was;
    }

    protected override void DrawPicture(PhoneArea area, DrawLayer layer)
    {
        base.DrawPicture(area, layer);
        if (area != Window.Popup || Window.Board.Cards.Count == 0) return;
        foreach (var (card, box) in Window.Cards) cards.DrawAt(layer, card, box);
    }
}
