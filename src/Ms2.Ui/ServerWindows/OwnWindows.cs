namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The windows that are open, looked at to see that one of them went: it may have lain over something a server drew, and the player's next
/// press was meant for it. It is so too for a question a server asked and takes back itself in the moment the player answers.
/// </summary>
public sealed class OwnWindows
{
    List<UiController> open = [], before = [];

    /// <summary>One went since the last call, or is on its way out.</summary>
    public bool Went(IReadOnlyList<UiController> live)
    {
        (before, open) = (open, before);
        open.Clear();
        bool went = false;
        for (int i = 0; i < live.Count; i++)
        {
            var d = live[i];
            if (!d.IsDialogEntity || d.IsClosed || d.Minimized) continue;
            went |= d.CloseRuns;
            open.Add(d);
        }
        for (int i = 0; i < before.Count && !went; i++)
            if (!(i < open.Count && open[i] == before[i]) && !open.Contains(before[i])) went = true;
        before.Clear();     // holds no window that is gone
        return went;
    }
}
