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
