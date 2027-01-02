using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

/// <summary>
/// The wait for a server that starts again as the game's own message box: one text that goes on in place, and one button that ends the wait.
/// The box is up as long as the wait is. Where the game closes all its boxes at once (the scene changes, the session starts anew) the player
/// has said nothing: it comes back.
/// </summary>
public sealed class RestartBox
{
    readonly RestartWait wait;
    MessageBoxData box;

    /// <summary>The wait is over and its box is gone.</summary>
    public event Action Gone;
    public bool Over { get; private set; }

    public RestartBox(RestartWait wait)
    {
        this.wait = wait;
        wait.Bind(Follow, Leave);
    }

    /// <summary>A few times a second: the wait goes on, and the box is there.</summary>
    public void Tick()
    {
        if (Over) return;
        wait.Look();
        if (!Over && !MessageBoxQueue.Contains(box)) MessageBoxQueue.Show(box = Make());
    }

    /// <summary>The login screen goes. A login that is on its way goes on without the box.</summary>
    public void Drop()
    {
        if (Over) return;
        wait.Drop();
        Leave();
    }

    /// <summary>The wait has something else to say.</summary>
    void Follow()
    {
        if (Over || !MessageBoxQueue.Contains(box)) return;
        bool sameButton = box.Btn0 == wait.Button;
        if (!sameButton && MessageBoxQueue.Current() == box)
        {
            // a shown box keeps its buttons: another one takes its place
            var before = box;
            MessageBoxQueue.Show(box = Make());
            MessageBoxQueue.Withdraw(before);
            return;
        }
        string text = wait.Message;
        if (sameButton && box.Msg == text) return;
        box.Msg = text;
        box.SetButtonLabels(wait.Button, "", "");
        MessageBoxQueue.Renew(box);
    }

    // each box answers by a closure of its own: two with the same one count as the same box
    MessageBoxData Make()
    {
        MessageBoxData made = null;
        made = MessageBoxQueue.CreateWithCallback(wait.Message, 0, (_, _) => Pressed(made));
        made.SetButtonLabels(wait.Button, "", "");
        return made;
    }

    bool Pressed(MessageBoxData pressed)
    {
        if (pressed == box && MessageBoxQueue.Layer is not { ClosesAll: true }) wait.Answer();
        return true;
    }

    void Leave()
    {
        if (Over) return;
        Over = true;
        MessageBoxQueue.Withdraw(box);
        Gone?.Invoke();
    }
}
