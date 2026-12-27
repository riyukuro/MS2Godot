using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Launch;

/// <summary>
/// Which login servers make accounts for players who ask (server extension Register), for the login screen: it shows its button for a
/// server that says so and for no other. The word stands in the first thing a server sends, so whoever asked a server whether it is
/// there has it: the server page (<see cref="ServerBrowser.Heard"/>) and every login. For a start that had neither, <see cref="Ask"/> asks
/// the same way (<see cref="ServerProbe"/>: nothing is sent), beside the login screen, which waits for nothing. No answer = no button.
/// All of it on the game's own thread.
/// </summary>
public static class RegisterOffers
{
    static readonly Dictionary<(string Host, int Port), bool> known = new();
    static readonly HashSet<(string Host, int Port)> asking = new();
    static readonly HashSet<(string Host, int Port)> web = new();

    static (string, int) Key(string host, int port) => ((host ?? "").ToLowerInvariant(), port);

    /// <summary>A server's word is there or is another one.</summary>
    public static event Action Changed;

    /// <summary>True for a server that said it makes accounts.</summary>
    public static bool Has(string host, int port) => known.GetValueOrDefault(Key(host, port));

    /// <summary>What an asked server answered. One that is down, stayed silent or is of no known version said nothing, and the word it gave before stays.</summary>
    public static void Note(string host, int port, ServerAnswer answer)
    {
        if (answer.Up && answer.Kind != ServerKind.Unknown) Learn(host, port, answer.Registers, answer.WebLogin);
    }

    /// <summary>What a server's hello said on a connection of the login.</summary>
    public static void Learn(string host, int port, ExtensionSet offered) =>
        Learn(host, port, offered.Has(ServerExtension.Register), offered.Has(ServerExtension.WebLogin));

    static void Learn(string host, int port, bool registers, bool webLogin)
    {
        var key = Key(host, port);
        if (webLogin) web.Add(key);
        if (known.TryGetValue(key, out bool was) && was == registers) return;
        known[key] = registers;
        Changed?.Invoke();
    }

    /// <summary>Asks a server whose word is not there yet; one question at a time. <paramref name="probe"/> null is the real one.</summary>
    public static async Task Ask(string host, int port, Func<string, int, CancellationToken, Task<ServerAnswer>> probe = null)
    {
        var key = Key(host, port);
        if (string.IsNullOrEmpty(host) || port <= 0 || known.ContainsKey(key) || !asking.Add(key)) return;
        try { Note(host, port, await (probe ?? ServerProbe.Ask)(host, port, CancellationToken.None)); }
        finally { asking.Remove(key); }
    }

    /// <summary>
    /// A request to a server that makes accounts. <paramref name="ask"/> sends it: it is told whether the server took passwords over https
    /// at any time since the start (a later hello without the web login may be a changed one, so no password goes out on it), and
    /// tells what the hello of its own connection said, so an offer that is withdrawn is forgotten with the refusal.
    /// </summary>
    public static async Task<RegisterAnswer> Request(string host, int port, Func<bool, Action<ExtensionSet>, Task<RegisterAnswer>> ask)
    {
        if (!Has(host, port)) return new RegisterAnswer(RegisterStatus.Closed);
        ExtensionSet? heard = null;
        try { return await ask(web.Contains(Key(host, port)), offered => heard = offered); }
        finally { if (heard is { } offered) Learn(host, port, offered); }
    }

    /// <summary>For the tests: nothing is known.</summary>
    internal static void Forget() { known.Clear(); asking.Clear(); web.Clear(); Changed = null; }
}
