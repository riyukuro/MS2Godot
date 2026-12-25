using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneBoardWindow"/>. <paramref name="clips"/> are the pictures of the window's movie, for the film.</summary>
sealed partial class PhoneBoardCanvas(PhoneBoardHost host, UiAssets assets, PhoneSet set, NativePictures clips, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, BoardCanvas.MovieOf(host.Window.State.Kind))
{
    static readonly StringName NodeName = "PhoneBoardCanvas";

    public PhoneBoardWindow Window { get; } = host.Window;
    readonly Func<string, string> words = assets.Str;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new BoardFilm(this, clips, words, Window.State, BoardWindowState.FilmFrom);
    protected override Vector2 FilmCorner => new((float)(BoardWindow.BoardX - BoardWindow.PanelX), (float)(BoardWindow.BoardY - BoardWindow.PanelY));
    protected override int FilmSlots => BoardFilm.Slots;
    protected override string BindingOf(int shown) => BoardFilm.BindingOf(Window.State, shown);
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var what = Window.TakeFilm();
        return (what != BoardDirty.None, (what & (BoardDirty.Info | BoardDirty.Values)) != 0);
    }
}
