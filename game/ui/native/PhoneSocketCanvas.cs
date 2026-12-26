using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneSocketWindow"/>. <paramref name="clips"/> are the pictures of the window's movie, for the film.</summary>
sealed partial class PhoneSocketCanvas(PhoneSocketHost host, UiAssets assets, PhoneSet set, NativePictures clips, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, SocketCanvas.MovieName)
{
    static readonly StringName NodeName = "PhoneSocketCanvas";

    public PhoneSocketWindow Window { get; } = host.Window;
    readonly Func<string, string> words = assets.Str;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new SocketFilm(this, clips, words, Window.State);
    protected override Vector2 FilmCorner => Vector2.Zero;
    protected override int FilmSlots => SocketFilm.Slots;
    protected override string BindingOf(int shown) => SocketFilm.BindingOf(Window.State, shown);
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var what = Window.TakeFilm();
        return (what != SocketDirty.None, (what & SocketDirty.Info) != 0);
    }
}
