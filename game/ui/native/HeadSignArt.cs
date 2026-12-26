using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pictures one kind of sign over the heads (<see cref="HeadSigns"/>) is drawn from: one for all layers that show such signs, read
/// on a worker from the first call on, kept while a sign stands. When the packs lack a part, the movie's own clips are shown instead.
/// </summary>
public abstract class HeadSignArt
{
    protected readonly UiAssets Assets;
    readonly string movie, signs;
    readonly Action<NativePictures> ask;
    readonly Task<NativeWindowArt> started;
    bool broken, laidOut, drawn;

    /// <param name="signs">What the log calls the signs.</param>
    /// <param name="ask">What <paramref name="started"/> was begun with.</param>
    protected HeadSignArt(UiAssets assets, string movie, string signs, Action<NativePictures> ask, Task<NativeWindowArt> started)
    {
        (Assets, this.movie, this.signs) = (assets, movie, signs);
        (this.ask, this.started) = (ask, started);
    }

    /// <summary>The worker is done with the movie: <see cref="Usable"/> does not wait.</summary>
    internal bool Read => started.IsCompleted;

    protected NativeWindowArt Art { get; private set; }

    /// <summary>Whether the packs hold what the signs are drawn from. Waits for the worker the first time.</summary>
    public bool Usable
    {
        get
        {
            if (!laidOut) Finish();
            return !broken;
        }
    }

    void Finish()
    {
        laidOut = true;
        string what;
        try
        {
            Art = NativeWindowArt.Finish(started, Assets, movie, ask);
            Art.Pictures.DrawFromSheet();
            Art.Text.FromSheet = true;
            what = Art.Pictures.Broken ?? LayOut(Art.Pictures) ?? Art.Pictures.Broken;
        }
        catch (Exception e) { what = e.Message; }
        if (what == null) return;
        GD.PushWarning($"{signs}: the original ones are shown, the UI packs lack a part of the new ones ({what})");
        Art?.EndReads();
        broken = true;
    }

    /// <summary>Takes the places and sizes from the movie; gives what it lacks, or null.</summary>
    protected abstract string LayOut(NativePictures pics);

    internal void Opened() => Art.Opened();
    internal void Closed() => Art.Closed();

    /// <summary>What the pictures drawn so far could not express, null when nothing.</summary>
    internal string Gap => Art?.Pictures.Broken;

    /// <summary>The pages went with the last sign (NativeWindowArt.Closed): the pictures take theirs again, each in its place.</summary>
    protected void TakePages() => ask(Art.Pictures);

    /// <summary>After a sign was drawn.</summary>
    protected void Painted()
    {
        if (drawn) return;
        drawn = true;
        Art.Drawn();
    }

    /// <summary>The characters that would be markup, as text.</summary>
    protected static string Plain(string text) =>
        text == null ? "" : text.AsSpan().IndexOfAny('&', '<', '>') < 0 ? text : text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
