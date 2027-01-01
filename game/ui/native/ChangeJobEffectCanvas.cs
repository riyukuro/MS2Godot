using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The job rank's effect, drawn from <see cref="NativeChangeJobEffect"/> with the clips of the player's own movie file: its line is
/// written once, then only its layers move and fade.</summary>
public sealed partial class ChangeJobEffectCanvas : NativeWindowCanvas
{
    public const string Movie = "uichangejobeffect";
    const string Symbol = "UIChangeJobEffect", Said = "m_text/title/textField";
    static readonly StringName NodeName = "ChangeJobEffect";
    /// <summary>The clips that stand at the job's own picture: they are labelled by its number.</summary>
    static readonly string[] OfTheJob = ["m_jobSymbol1", "m_jobSymbol2", "m_jobEndEffect1", "m_jobEndEffect2"];
    static readonly NoticeFilm.Rules Rules = new() { States = OfTheJob, GoesOn = true };

    readonly NativeChangeJobEffect part;
    readonly Action<NoticeFilm.Words, Color?> write;
    DrawLayer under;
    NoticeFilm film;
    bool up;

    public ChangeJobEffectCanvas(NativeChangeJobEffect part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        write = (w, _) => DrawText(w.Layer, w.Field, w.Text, Vector2.Zero);
        Name = NodeName;
    }

    /// <summary>All its pictures, of every job.</summary>
    public static void Ask(NativePictures pics) => NoticeFilm.Ask(pics, Symbol, Rules);

    /// <summary>The last job by its second rank, and what the movie calls its sign: two figures changed places there, so the movie never
    /// finds it and shows the first job's sign.</summary>
    const int LastJob = 1101;
    const string SignOfLast = "_1011";

    /// <summary>The movie's light sweeps over the whole screen on this one frame again, while the sign already goes: a slip that is left
    /// out (on a phone it would flash over the buttons).</summary>
    internal const int Flash = 211;
    /// <summary>Shows that frame as the movie does (checks).</summary>
    internal static bool ShowsFlash;

    /// <summary>The state with the job's sign.</summary>
    string LookOf(string clip)
    {
        string own = "_" + part.Job;
        return film.Has(clip, own) ? own : part.Job == LastJob && film.Has(clip, SignOfLast) ? SignOfLast : null;
    }

    /// <summary>The clips of the job that have no sign of it; null for none (checks).</summary>
    internal string WithoutSign => film == null ? "any clip" : string.Join(", ", Array.FindAll(OfTheJob, c => LookOf(c) == null)) is { Length: > 0 } clips ? clips : null;

    protected override void Make() { }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (part.Frame >= 0)
        {
            film ??= new NoticeFilm(this, pics, under = NewLayer(), Symbol, Rules);
            if (anew)
            {
                foreach (string clip in OfTheJob) if (LookOf(clip) is { } look) film.Pose(clip, look);
                film.Renew();
                film.Text(Said)?.Say(part.Text);
            }
            film.Show(part.Frame == Flash && !ShowsFlash ? Flash - 1 : part.Frame);
            film.Write(write);
        }
        if (under != null && up != part.Frame >= 0) RenderingServer.CanvasItemSetVisible(under.Id, up = part.Frame >= 0);
        part.Drawn();
    }
}
