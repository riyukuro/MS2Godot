using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="PhoneMergeWindow"/>. <paramref name="clips"/> are the pictures of the window's movie, for the film.</summary>
sealed partial class PhoneMergeCanvas(PhoneMergeHost host, UiAssets assets, PhoneSet set, NativePictures clips, Func<string, Texture2D> image, Action<string> missing)
    : PhoneUpgradeCanvas(host, host.Window, assets, set, image, missing, MergeCanvas.Movie)
{
    static readonly StringName NodeName = "PhoneMergeCanvas";

    public PhoneMergeWindow Window { get; } = host.Window;
    readonly Func<string, string> words = assets.Str;
    readonly Func<string, Texture2D> pictures = image;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
    }

    protected override IUpgradeFilm NewFilm() => new MergeFilm(this, clips, words, pictures, Window.State, whole: false);
    protected override Vector2 FilmCorner => new((float)-MergeWindow.Scene.X, (float)-MergeWindow.Scene.Y);
    /// <summary>The film's items are pictures without a slot.</summary>
    protected override int FilmSlots => 0;
    protected override string BindingOf(int shown) => null;
    protected override bool SlotMembers(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);

    /// <summary>An item with a merged value has the window's own rim.</summary>
    protected override void DrawOver(PhoneArea area, PhonePart part, BagSlotLook look, DrawLayer layer)
    {
        if (area == Window.Items && host.Merged(part.Binding)) DrawPicture(layer, Only(clips, MergeCanvas.SlotOf, MergeCanvas.Rim), Vector2.Zero);
    }

    protected override (bool Moved, bool Shown) TakeFilm()
    {
        var what = Window.TakeFilm();
        return (what != MergeDirty.None, (what & (MergeDirty.Moulds | MergeDirty.Outcome)) != 0);
    }
}
