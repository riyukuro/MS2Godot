using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Launch;

/// <summary>
/// Which login servers make accounts for players who ask (server extension Register), for the login screen: it shows its button for a
/// server that says so and for no other; and which have game data of their own (ServerData), which it asks for before the player types
/// (<see cref="ServerDataForm"/>). The word stands in the first thing a server sends, so whoever asked a server whether it is
/// there has it: the server page (<see cref="ServerBrowser.Heard"/>) and every login. For a start that had neither, <see cref="Ask"/> asks
/// the same way (<see cref="ServerProbe"/>: nothing is sent), beside the login screen, which waits for nothing. No answer = no button.
/// All of it on the game's own thread.
/// </summary>
public static class RegisterOffers
{
    static readonly Dictionary<(string Host, int Port), (bool Registers, bool Data)> known = new();
    static readonly HashSet<(string Host, int Port)> asking = new();

    static (string, int) Key(string host, int port) => ((host ?? "").ToLowerInvariant(), port);

    /// <summary>A server's word is there or is another one.</summary>
    public static event Action Changed;

    /// <summary>True for a server that said it makes accounts.</summary>
    public static bool Has(string host, int port) => known.GetValueOrDefault(Key(host, port)).Registers;

    /// <summary>Whether a server said it has game data of its own; null while nothing was heard of it.</summary>
    public static bool? HasData(string host, int port) => known.TryGetValue(Key(host, port), out var said) ? said.Data : null;

    /// <summary>What a server asked by the server page answered. One that is down, stayed silent or is of no known version said nothing, and the word it gave before stays.</summary>
    public static void Note(string host, int port, ServerAnswer answer) => Note(host, port, answer, false);

    static void Note(string host, int port, ServerAnswer answer, bool keep)
    {
        if (answer.Up && answer.Kind != ServerKind.Unknown) Learn(host, port, (answer.Registers, answer.Data), answer.WebLogin, keep);
    }

    /// <summary>What a server's hello said on a connection of the login, and the https host that took the password there, "" for none.</summary>
    public static void Learn(string host, int port, ExtensionSet offered, string web = "") =>
        Learn(host, port, (offered.Has(ServerExtension.Register), offered.Has(ServerExtension.ServerData)), offered.Has(ServerExtension.WebLogin), true, web);

    static void Learn(string host, int port, (bool Registers, bool Data) said, bool webLogin, bool keep, string web = "")
    {
        var key = Key(host, port);
        if (webLogin) WebLoginMemory.Learn(host, port, web, keep);
        if (known.TryGetValue(key, out var was) && was == said) return;
        known[key] = said;
        Changed?.Invoke();
    }

    /// <summary>Asks a server whose word is not there yet; one question at a time. <paramref name="probe"/> null is the real one.</summary>
    public static async Task Ask(string host, int port, Func<string, int, CancellationToken, Task<ServerAnswer>> probe = null)
    {
        var key = Key(host, port);
        if (string.IsNullOrEmpty(host) || port <= 0 || known.ContainsKey(key) || !asking.Add(key)) return;
        try { Note(host, port, await (probe ?? ServerProbe.Ask)(host, port, CancellationToken.None), true); }
        finally { asking.Remove(key); }
    }

    /// <summary>
    /// A request to a server that makes accounts. <paramref name="ask"/> sends it: it is told what the password's way is held against, for the
    /// player's word when the server does not take it over https as it did before (<see cref="PasswordConsent"/>), and
    /// tells what the hello of its own connection said, so an offer that is withdrawn is forgotten with the refusal.
    /// </summary>
    public static async Task<RegisterAnswer> Request(string host, int port, Func<string, Action<ExtensionSet, string>, Task<RegisterAnswer>> ask, PasswordConsent consent)
    {
        if (!Has(host, port)) return new RegisterAnswer(RegisterStatus.Closed);
        (ExtensionSet Offered, string Web)? heard = null;
        try { return await consent.Run(WebLoginMemory.Of(host, port), before => ask(before, (offered, web) => heard = (offered, web))); }
        finally { if (heard is { } h) Learn(host, port, h.Offered, h.Web); }
    }

    /// <summary>For the tests: nothing is known.</summary>
    internal static void Forget() { known.Clear(); asking.Clear(); WebLoginMemory.Reset(); Changed = null; }
}
