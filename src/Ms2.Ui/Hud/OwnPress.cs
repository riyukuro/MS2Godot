namespace Ms2.Ui.Hud;

/// <summary>
/// Whether the code that runs now was started by the player's press in one of our own windows (<see cref="NativeWindowHost"/>
/// begins it around a button's action). <see cref="WebQuestions"/> answers such a press also in the pause after a "no". A
/// movie cannot claim one: its calls into the client end it for their time (<see cref="UiHost"/>). Work put off to a later
/// frame has lost it, and counts as the server's.
/// </summary>
public static class OwnPress
{
    [ThreadStatic] static bool now;

    public static bool Now => now;
    /// <summary>The reason of an address that opens now, for a caller that serves both.</summary>
    public static WebReason Reason => now ? WebReason.Press : WebReason.Server;

    /// <summary>A press runs until the scope is disposed.</summary>
    public static Scope Begin() => new(true);
    /// <summary>Code of a movie runs until the scope is disposed.</summary>
    public static Scope Suspend() => new(false);

    public readonly struct Scope : IDisposable
    {
        readonly bool before;
        internal Scope(bool value) { before = now; now = value; }
        public void Dispose() => now = before;
    }
}
