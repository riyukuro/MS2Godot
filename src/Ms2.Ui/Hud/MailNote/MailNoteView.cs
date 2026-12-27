using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The note of a mail from the game (UISystemMailNotifyDialog, ms2/client/ms2/uisystemmailnotifydialog.cpp), whoever draws it: a button
/// that stays, and the note itself, which comes and goes by the two states of the movie's clip. <see cref="SystemMailNotifyDialogController"/>
/// has all of its rules.
/// </summary>
public sealed class MailNoteView : WindowView
{
    /// <summary>The clip's frames: "open" plays from the first one and rests, "close" goes on from there.</summary>
    public const int OpenRest = 18, CloseFrom = 19, Last = 34;
    const double Fps = 60, LongestStep = 0.05;

    /// <summary>The note says how long an event still runs, instead of what came with the mail.</summary>
    public bool OnTime { get; private set; }
    /// <summary>The note's clip is in the state "close", gone or on its way.</summary>
    public bool Closed { get; private set; } = true;
    public double Frame { get; private set; } = Last;
    /// <summary>Any of the note can be seen.</summary>
    public bool Shows => Frame < Last;
    public bool Moves => Closed ? Frame < Last : Frame < OpenRest;

    public string Title { get; private set; } = "";
    public string Text { get; private set; } = "";
    public string Remain { get; private set; } = "";
    public ItemInfoSlot Item { get; private set; }

    /// <summary>What the note shows, or whether it is there, is other.</summary>
    public Action Changed = static () => { };
    /// <summary>The note is at another frame of its way.</summary>
    public Action Posed = static () => { };
    /// <summary>The mouse is over the note (the movie's hitTestEvent).</summary>
    public Func<bool> MouseOver = static () => false;
    /// <summary>What the four buttons do: the one that stays, the note's two, and that of the event.</summary>
    public Action Show, Detail, Leave, Join;

    public void Say(string title, string text, ItemInfoSlot item)
    {
        (Title, Text, Item) = (title, text, item);
        Changed();
    }

    public void Left(string remain)
    {
        if (remain == Remain) return;
        Remain = remain;
        Changed();
    }

    public void Open(bool onTime)
    {
        (OnTime, Closed, Frame) = (onTime, false, 0);
        Changed();
        Posed();
    }

    public void Close()
    {
        if (Closed) return;
        (Closed, Frame) = (true, CloseFrom);
        Changed();
        Posed();
    }

    public void Advance(double dt)
    {
        if (!Moves) return;
        Frame = Math.Min(Closed ? Last : OpenRest, Frame + Math.Min(dt, LongestStep) * Fps);
        if (!Shows) Changed();
        Posed();
    }
}
