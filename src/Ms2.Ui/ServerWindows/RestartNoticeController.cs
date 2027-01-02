using Ms2.Ui.Launch;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The line that counts down to an announced restart (docs/planned-restarts.md): the time in the client's own words, and under it the
/// reason as the server's owner typed it. The cross folds it away until the last minute; a press says it again in the chat.
/// </summary>
public sealed class RestartNoticeController : NoticeLineController
{
    public override string TypeName => "RestartNotice";
    protected override int TooltipId => -46;

    public RestartCount Count;
    /// <summary>The client's own words by their keys.</summary>
    public Func<string, string> Words = static key => key;

    int written = -1;
    string time = "";

    protected override (string, string) Line()
    {
        if (Count is not { Shown: true } c) return ("", "");
        int left = c.IsDown ? 0 : c.Left;
        if (left != written)
        {
            written = left;
            time = left > 0 ? RestartWords.Fill(Words, LaunchText.RestartIn, RestartWords.Clock(left)) : Words(LaunchText.RestartNow);
        }
        return c.Reason.Length > 0 ? (time, c.Reason) : ("", time);
    }

    protected override void Take() => Count?.SayAgain();
    protected override void Leave() => Count?.Fold();
}
