using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>What plays over the middle of the screen when the player's job rank goes up, without its movie (ours): the job's symbol and a
/// line with its name. <see cref="ChangeJobEffectController"/> says which job; it plays once by the movie's frames.</summary>
public sealed class NativeChangeJobEffect(UiHost host, AsDisplayObject clip, Func<uint> now) : NativeShow(host, clip, now)
{
    /// <summary>The frames that show: on the movie's last one it goes.</summary>
    public const int Frames = 297;
    /// <summary>The frame it begins on, the movie's own first one.</summary>
    public const int First = 0;
    /// <summary>Its middle stands so far down the screen.</summary>
    public const double Down = 0.5;
    /// <summary>The lowest of its line from the middle, and the movie's letters.</summary>
    public const double Lowest = 185, Letters = 22;

    /// <summary>The job whose symbol it has, by the client's number of it (301 is the second rank of 300).</summary>
    public int Job { get; private set; }
    public string Text { get; private set; } = "";
    /// <summary>It is over.</summary>
    internal Action Gone = static () => { };

    public static NativePartHost NewHost(ChangeJobEffectController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    internal void Show(int job, string text, int from)
    {
        (Job, Text) = (job, text ?? "");
        Shows(true);
        Begin(Math.Clamp(from, First, Frames - 1));
    }

    protected override void Turn()
    {
        if (Frame < 0) return;
        Mark();
        if (++Frame < Frames) return;
        Frame = -1;
        Shows(false);
        Gone();
    }
}
