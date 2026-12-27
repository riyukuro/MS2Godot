using Ms2.Net;

namespace Ms2.Ui.Launch;

/// <summary>
/// Which login servers took passwords over https at any time (server extension WebLogin), and at which https host. A later hello without
/// that, or with another host, may be the server's own change, or somebody else's on the way, so the player is asked before a password
/// goes out like that (<see cref="PasswordConsent"/>). A host that is known stays until the player lets it be forgotten.
/// The server list's file keeps it, in the server's entry (<see cref="ServerEntry.WebLogin"/>) or beside them for a server that has none.
/// All of it on the game's own thread.
/// </summary>
public static class WebLoginMemory
{
    static readonly Dictionary<(string Host, int Port), string> run = new();
    static (string, int) Key(string host, int port) => ((host ?? "").ToLowerInvariant(), port);

    /// <summary>What the server list's file says of an address (as <see cref="Of"/>), and how an entry of it learns; null = there is no list.</summary>
    public static Func<string, int, string> Kept;
    public static Action<string, int, string> Keep;

    /// <summary>Null for a server that never had the web login, else its https host, "" while that is not known.</summary>
    public static string Of(string host, int port) => Either(Kept?.Invoke(host, port), run.GetValueOrDefault(Key(host, port)));

    /// <summary>One server under two addresses: the word that says more.</summary>
    public static string Either(string a, string b) => string.IsNullOrEmpty(a) ? b ?? a : a;

    /// <summary>The server offers it now, and <paramref name="web"/> is the https host that took a password, "" when none did yet.
    /// <paramref name="keep"/> false: the caller has the server list open and keeps it there itself.</summary>
    public static void Learn(string host, int port, string web = "", bool keep = true)
    {
        string all = Either(Of(host, port), web);
        run[Key(host, port)] = all;
        if (keep && Keep != null && Kept?.Invoke(host, port) != all) Keep(host, port, all);
    }

    /// <summary>The player says so in the server page, or its entry has another address now.</summary>
    public static void Forget(string host, int port) => run.Remove(Key(host, port));

    /// <summary>For the tests: nothing is known.</summary>
    internal static void Reset() { run.Clear(); Kept = null; Keep = null; }
}

/// <summary>
/// The player's word for one login or one request for an account. A password held back (<see cref="PasswordHeldException"/>) is asked about;
/// yes sends it on a new connection and counts until this login is through, no leaves the exception to the caller. The next login asks again.
/// A yes to another https host is one to that host only; it lets no password go unprotected.
/// </summary>
/// <param name="ask">Asks the player: the other https host, null when the password would go into a game packet.</param>
public sealed class PasswordConsent(Func<string, Task<bool>> ask)
{
    bool plain;
    string host;

    /// <summary>The word of the login whose last connection starts now, taken away with it: whatever connects after that asks again, as another
    /// try after a refusal. A login that has none gets a new one.</summary>
    public static PasswordConsent Last(ref PasswordConsent kept, Func<PasswordConsent> fresh)
    {
        var word = kept ?? fresh();
        kept = null;
        return word;
    }

    /// <param name="before">What is known of the server's web login (<see cref="WebLoginMemory.Of"/>).</param>
    /// <param name="send">Connects and sends; told what the password's way is held against, null = it goes whatever the way.</param>
    public async Task<T> Run<T>(string before, Func<string, Task<T>> send)
    {
        while (true)
        {
            try { return await send(plain || before == null ? null : host ?? before); }
            catch (PasswordHeldException held)
            {
                if (!await ask(held.MovedTo)) throw;
                if (held.MovedTo == null) plain = true; else host = held.MovedTo;
            }
        }
    }
}
