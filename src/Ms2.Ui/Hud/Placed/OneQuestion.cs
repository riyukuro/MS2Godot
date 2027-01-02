namespace Ms2.Ui.Hud;

/// <summary>The one question a window may have open: only its first answer counts, and it goes with the window.</summary>
public sealed class OneQuestion
{
    /// <summary>Whether a question is still to be answered: a map change drops the boxes that wait behind another one unanswered.</summary>
    public Func<MessageBoxData, bool> Stands = MessageBoxQueue.Contains;
    MessageBoxData box;

    public bool Open
    {
        get
        {
            if (box != null && !Stands(box)) box = null;
            return box != null;
        }
    }

    /// <summary>It is this box.</summary>
    public bool Is(MessageBoxData question) => question != null && box == question;

    public void Ask(MessageBoxData question, Action<MessageBoxData> show)
    {
        box = question;
        show(question);
        // the second press of a double click on the button that asks is no answer to a question nobody has read
        if (question != null && MessageBoxQueue.Current() == question) MessageBoxQueue.Layer?.StartInputGrace();
    }

    /// <summary>A button of <paramref name="question"/> was pressed; false when it is not the open one any more.</summary>
    public bool Answered(MessageBoxData question)
    {
        if (question == null || box != question) return false;
        box = null;
        return true;
    }

    /// <summary>Takes the question back, unanswered.</summary>
    public void Drop()
    {
        if (box is not { } open) return;
        box = null;
        MessageBoxQueue.Withdraw(open);
    }
}
