using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Ui.Native;

/// <summary>A movie of the game's archive in a window drawn by the engine: over and over, without its sound, as the original's windows play
/// their lessons. It is made with the first movie, and plays inside of a layer of the window's canvas, whose place, light and end it shares.</summary>
/// <param name="caption">Takes the key of the caption that shows from now on, "" for none.</param>
sealed class WindowFilm(NativeWindowCanvas owner, PackSet packs, Action<string> caption = null)
{
    static readonly StringName NodeName = "Film";
    VideoPlayerNode player;
    string shown = "";

    /// <summary>The player, null before the first movie (checks).</summary>
    public VideoPlayerNode Player => player;

    /// <summary>What plays from now on, and where; an empty name stops it. The same one goes on.</summary>
    public void Show(DrawLayer inside, Rect2 box, string movie)
    {
        if (movie.Length == 0) { Stop(); return; }
        if (player == null)
        {
            player = new VideoPlayerNode { Name = NodeName };
            // a player that is freed ends its caption: the window of a released dialog hears nothing of it
            if (caption != null) player.SubtitleChanged += key => { if (!owner.LetGo) caption(key); };
            owner.AddChild(player);
        }
        if (shown.Length == 0) player.SetProcess(true);
        RenderingServer.CanvasItemSetParent(player.GetCanvasItem(), inside.Id);
        if (player.Position != box.Position) player.Position = box.Position;
        if (player.Size != box.Size) player.Size = box.Size;
        if (shown == movie) return;
        shown = movie;
        player.Play(packs, movie, loop: true);
    }

    void Stop()
    {
        if (shown.Length == 0) return;
        shown = "";
        player.Stop();
        player.SetProcess(false);
    }
}
