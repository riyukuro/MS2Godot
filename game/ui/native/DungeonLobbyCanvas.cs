using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="NativeLobbyTitle"/>: the band and its two lines, once for each change.</summary>
public sealed partial class DungeonLobbyCanvas : GuildCanvasBase
{
    public const string Movie = "uidungeonlobby";
    const string Lobby = "UIDungeonLobby";
    static readonly StringName NodeName = "DungeonLobby";

    readonly NativeLobbyTitle part;
    DrawLayer back, texts;

    public DungeonLobbyCanvas(NativeLobbyTitle part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p) => Own(p, Lobby);

    protected override void Make()
    {
        (back, texts) = (NewLayer(), NewLayer());
        Ground(back, Lobby, Vector2.Zero);
    }

    protected override void Fill()
    {
        double left = (NativeLobbyTitle.Wide - part.Width) / 2;
        Put(back, new Transform2D(new Vector2((float)(part.Width / NativeLobbyTitle.Wide), 0), new Vector2(0, 1), At(left, 0)));
        texts.Clear();
        One(texts, Lobby, "m_title", part.Title, Vector2.Zero, part.Width - 54);
        One(texts, Lobby, "m_subTitle", part.Line, Vector2.Zero, part.Width - 54);
        part.Drawn();
    }
}
