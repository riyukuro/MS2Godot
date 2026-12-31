namespace Ms2.Ui.Hud;

/// <summary>
/// A button of the trophy window beside the stock ones that takes the rewards of many trophies in one send. It is a hook: whatever fills
/// <see cref="AchieveController.Many"/> decides when it exists; the window only shows it, and presses it while <see cref="Ready"/> says so.
/// </summary>
public sealed class AchieveMany
{
    /// <summary>The button's text: a text key.</summary>
    public string Text = "";
    /// <summary>Whether the window has the button now.</summary>
    public Func<bool> Shown = static () => true;
    /// <summary>Whether a press would take something.</summary>
    public Func<bool> Ready = static () => false;
    /// <summary>The press.</summary>
    public Action Press = static () => { };
}
