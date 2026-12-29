using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The pictures of one movie outside the field, begun on a worker before the window opens.</summary>
public sealed class DrawnArt(string movie, Action<NativePictures> ask)
{
    System.Threading.Tasks.Task<NativeWindowArt> started;
    NativeWindowArt art;
    bool broken;

    /// <param name="page">A part of the page before the login.</param>
    public void Start(UiAssets assets, bool page = true)
    {
        if (OptionArt.MovieChosen || broken || art != null || started != null) return;
        started = page ? NativeWindowArt.StartPage(assets, movie, ask) : NativeWindowArt.Start(assets, movie, ask);
    }

    /// <summary>Null when the movie is to open.</summary>
    public NativeWindowArt Take(UiAssets assets)
    {
        if (OptionArt.MovieChosen || broken) return null;
        try { art ??= NativeWindowArt.Finish(started, assets, movie, ask); }
        catch (Exception e) { Refuse(e.Message); }
        started = null;
        if (art?.Pictures.Broken is { } what) Refuse(what);
        return art;
    }

    /// <summary>The page is left: what was read ahead for it and never drawn is let go. Main thread.</summary>
    public void LetGo()
    {
        started?.ContinueWith(static t => { if (t.IsCompletedSuccessfully) t.Result.EndReads(); });
        started = null;
        art?.EndReads();
    }

    public void Refuse(string what)
    {
        GD.PushWarning($"{movie}: the original window opens, the UI packs lack a part of the new one ({what})");
        art?.EndReads();
        art = null;
        broken = true;
    }
}
