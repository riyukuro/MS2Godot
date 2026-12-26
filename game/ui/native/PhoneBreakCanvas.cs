using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneBreakWindow"/>. <paramref name="clips"/> are the pictures of the window's movie, for the film.</summary>
sealed partial class PhoneBreakCanvas(PhoneBreakHost host, UiAssets assets, PhoneSet set, NativePictures clips, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, BreakCanvas.MovieOf(host.Window.State.Kind))
{
    static readonly StringName NodeName = "PhoneBreakCanvas";

    public PhoneBreakWindow Window { get; } = host.Window;
    readonly Func<string, string> words = assets.Str;
    readonly BagSlotLook look = new();
    readonly List<(string Name, object Value)> members = new();

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new BreakFilm(this, clips, words, Window.State);
    protected override Vector2 FilmCorner => BreakWindow.FilmBox(Window.State.Kind) is var b ? new((float)-b.X, (float)-b.Y) : default;
    protected override int FilmSlots => BreakFilm.Slots;
    protected override string BindingOf(int shown) => BreakFilm.BindingOf(Window.State, shown);
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part)
    {
        if (part.Slot < 0) return null;
        members.Clear();
        look.Read(host.Members(area, part, members) ? members : null);
        return look;
    }

    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var what = Window.TakeFilm();
        return (what != BreakDirty.None, (what & BreakDirty.Items) != 0);
    }
}
