namespace Ms2.Ui.Launch;

/// <summary>
/// What the question window over the login screen shows and where its presses go: a heading, a few lines, a bar and up to two buttons.
/// Two things ask through it: a server's own data (<see cref="ServerDataForm"/>) and the wait for a server that starts again
/// (<see cref="RestartWait"/>). The window on a PC and the page on a phone know only this.
/// </summary>
public interface IAskForm
{
    string Title { get; }
    /// <summary>What it is about, under the title; "" for nothing.</summary>
    string Subject { get; }
    string Line { get; }
    /// <summary>The line tells of something that went wrong.</summary>
    bool Warns { get; }
    string SizeText { get; }
    /// <summary>More about it, under the line.</summary>
    string What { get; }
    string Note { get; }
    bool HasBar { get; }
    /// <summary>How far the bar is, 0 to 1.</summary>
    double Part { get; }
    string Progress { get; }
    /// <summary>The two buttons, "" for one that is not there.</summary>
    string YesText { get; }
    string NoText { get; }
    /// <summary>Changes with every step: a press that began on another step's button does nothing.</summary>
    int StepKey { get; }
    /// <summary>It moves by itself: <see cref="Look"/> is called every now and then.</summary>
    bool Works { get; }
    /// <summary>A phone keeps its screen on.</summary>
    bool KeepsAwake { get; }

    void Yes();
    void No();
    /// <summary>Escape, Back and the cross.</summary>
    void Back();
    void Look();
    /// <summary>The window goes: what runs ends, and nothing is told any more.</summary>
    void Drop();
    /// <summary>The window that shows it: told when something is different, and once when it is over.</summary>
    void Bind(Action changed, Action ended);
}
