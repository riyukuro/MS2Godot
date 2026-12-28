using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of a menu's entry, which may move on its own: drawn when it is another one, else only its place changes. The
/// pictures lie in the shared library, by the entry's name.</summary>
sealed class MenuIcon
{
    public const string Faces = "export_common_menu_";

    public readonly DrawLayer Place, Plain, Added;
    string face;

    /// <summary>With <paramref name="added"/> the whole picture is added to what lies under it.</summary>
    public MenuIcon(NativeWindowCanvas canvas, DrawLayer under, bool added = false)
    {
        Place = canvas.NewLayer(under);
        (Plain, Added) = (canvas.NewLayer(Place, additive: added), canvas.NewLayer(Place, additive: true));
    }

    public static void Ask(NativePictures p)
    {
        foreach (var def in Ms2.Ui.Hud.GameMenuTable.Defs) if (p.Has(Faces + def.Name)) p.Film(Faces + def.Name);
    }

    /// <summary>The picture of an entry's name; nothing for one the library has none of, as in the movie.</summary>
    public void Show(NativePictures pics, string name)
    {
        if (face == name) return;
        face = name;
        Plain.Clear();
        Added.Clear();
        if (name == null || !pics.Has(Faces + name)) return;
        var film = pics.Film(Faces + name);
        film.Draw(Plain);
        if (film.Adds) film.Draw(Added, add: true);
    }
}
