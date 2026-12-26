using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneLapenshardWindow"/>. <paramref name="clips"/> are the pictures of the window's movie, for the film.</summary>
sealed partial class PhoneLapenshardCanvas(PhoneLapenshardHost host, UiAssets assets, PhoneSet set, NativePictures clips, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, LapenshardCanvas.MovieName)
{
    static readonly StringName NodeName = "PhoneLapenshardCanvas";

    public PhoneLapenshardWindow Window { get; } = host.Window;
    readonly Func<string, string> words = assets.Str;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new LapenshardFilm(this, clips, words, Window.State, resultOnly: true, () => Window.FilmName);
    protected override Vector2 FilmCorner => new((float)(LapenshardFilm.PageX - PhoneLapenshardWindow.LapenshardFilmX), (float)(LapenshardFilm.PageY - PhoneLapenshardWindow.LapenshardFilmY));
    protected override int FilmSlots => LapenshardFilm.Slots;
    protected override string BindingOf(int shown) => LapenshardFilm.BindingOf(Window.State, shown);
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var what = Window.TakeFilm();
        return (what != LapenDirty.None, (what & LapenDirty.Info) != 0);
    }
}
