using System;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;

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
    Task<string> layout;
    bool broken, laidOut;

    /// <param name="signs">What the log calls the signs.</param>
    /// <param name="ask">What <paramref name="started"/> was begun with.</param>
    protected HeadSignArt(UiAssets assets, string movie, string signs, Action<NativePictures> ask, Task<NativeWindowArt> started)
    {
        (Assets, this.movie, this.signs) = (assets, movie, signs);
        (this.ask, this.started) = (ask, started);
    }

    /// <summary>Has the worker that reads the movie call <see cref="LayOut"/> too, for a kind whose first sign comes in a fight; the first
    /// sign does it otherwise. The last thing in the constructor of a kind whose LayOut uses nothing but the pictures it is given, all
    /// of them asked for by its Ask.</summary>
    protected void LayOutAhead() => layout = started.ContinueWith(static (made, me) =>
    {
        string lacks = null;
        made.Result.Pictures.Prepare(pics => lacks = ((HeadSignArt)me).LayOut(pics));   // takes no texture, as the asking did
        return lacks;
    }, this, default, TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

    /// <summary>The worker is done with the movie, and its atlases are read, begun here: neither <see cref="Usable"/> nor the first sign
    /// waits. False again once the last sign took the pages with it, until they are read for the next.</summary>
    internal bool Read => laidOut ? broken || Art.PagesRead() : layout is not { IsCompleted: false } && NativeWindowArt.AtlasesRead(started, Assets);

    /// <summary>No frame laid it out (the checks).</summary>
    internal bool LaidOutAhead { get; private set; }

    /// <summary>The atlases of the pictures (the checks).</summary>
    internal System.Collections.Generic.IReadOnlyList<string> Files => started.Result.Files;

    /// <summary>The kinds whose pictures were taken before they were read, so that the frame read them or waited (the checks).</summary>
    internal static readonly System.Collections.Generic.List<string> TakenUnread = new();

    protected NativeWindowArt Art { get; private set; }
    /// <summary>How many pictures were made so far (for the cost check).</summary>
    internal int Flattened => Art.Pictures.Flattened;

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
        if (!Read) TakenUnread.Add(signs);
        laidOut = true;
        string what;
        try
        {
            string lacks = null;
            if (layout != null)
            {
                AheadTask.Take(started);
                lacks = layout.GetAwaiter().GetResult();    // the worker is done with the pictures before anything here touches them
            }
            Art = NativeWindowArt.Finish(started, Assets, movie, ask);
            LaidOutAhead = layout != null && !Art.Pictures.AnyWhole;
            Art.Pictures.DrawFromSheet();
            Art.Text.FromSheet = true;
            if (LaidOutAhead) TakePages();
            else lacks = LayOut(Art.Pictures);
            what = Art.Pictures.Broken ?? lacks;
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

    /// <summary>A picture a sign waits for is there now.</summary>
    internal event Action Came { add => Art.Pictures.Came += value; remove => Art.Pictures.Came -= value; }

    /// <summary>Whether a picture has its atlases and the meshes of its outlines, so that the frame that draws it first makes none of
    /// them; false while they are made (<see cref="Came"/> tells when to ask again). The other argument is what it is known by.</summary>
    protected bool There(string name, Func<NativePictures, NativePicture> picture) => Art.Pictures.Later(name, picture);

    /// <summary>What the pictures drawn so far could not express, null when nothing.</summary>
    internal string Gap => Art?.Pictures.Broken;

    /// <summary>The pages went with the last sign (NativeWindowArt.Closed): the pictures take theirs again, each in its place.</summary>
    protected void TakePages() => ask(Art.Pictures);

    /// <summary>After a sign was drawn.</summary>
    protected void Painted() => Art.Drawn();

    /// <summary>The characters that would be markup, as text.</summary>
    protected static string Plain(string text) =>
        text == null ? "" : text.AsSpan().IndexOfAny('&', '<', '>') < 0 ? text : text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
