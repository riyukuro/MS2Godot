using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneScrollWindow"/>.</summary>
sealed partial class PhoneScrollCanvas(PhoneScrollHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, host.Movie)
{
    static readonly StringName NodeName = "PhoneScrollCanvas";

    public PhoneScrollWindow Window { get; } = host.Window;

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
