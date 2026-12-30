namespace Ms2.Net;

/// <summary>A test run's view of the packets of every connection: '&gt;' written to the socket, '&lt;' read from it (on the
/// network thread, before anything handles it), 'h' handled by the game, with the time that took. Nobody listens in play.</summary>
public static class PacketTrace {
    /// <summary>Kind, opcode, body bytes, milliseconds of the handling ('h' only). Called from any thread.</summary>
    public static Action<char, int, int, double> Seen;
}
