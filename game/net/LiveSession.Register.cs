using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;

namespace Ms2Godot.Net;

/// <summary>
/// Making an account from the login screen (server extension Register, docs/server-extensions.md): whether the server of the next login takes
/// such a request, and the request itself. The window over it is <see cref="RegisterForm"/>'s.
/// </summary>
public partial class LiveSession
{
    /// <summary>The login server the next login goes to: the command line's address before the server page's pick; no host when there is none.</summary>
    static (string Host, int Port) LoginAddress(LauncherArgs args) => args.HasAddress ? (args.Host, args.Port) : (launchHost, launchPort);

    static (string Host, int Port) LoginAddress() => LaunchArgs() is { Problem: null } args ? LoginAddress(args) : default;

    /// <summary>The login server as "host:port" for what the player allows one server (<see cref="Ms2.Ui.Hud.WebQuestions"/>), "" without one.
    /// It names the player's server: not for the log or the screen.</summary>
    internal static string LoginServerKey => LoginAddress() is { Host: { Length: > 0 } host } at ? host + ":" + at.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

    /// <summary>The login server said that it makes accounts. False as long as nothing is known: the login screen shows no button then.</summary>
    public static bool RegisterOffered => LoginAddress() is { Host: not null } at && RegisterOffers.Has(at.Host, at.Port);

    /// <summary>For the login screen as it opens: asks the login server when nobody did, without holding anything up. <see cref="RegisterOffers.Changed"/> tells.</summary>
    public static void AskRegister()
    {
        WebLoginOnFile();
        var (host, port) = LoginAddress();
        _ = RegisterOffers.Ask(host, port);
    }

    /// <summary>The request, on a connection of its own; it is no login and leaves the session as it is.</summary>
    public async Task<RegisterAnswer> RegisterAsync(string id, string password, CancellationToken stop)
    {
        if (!RegisterOffered) return new RegisterAnswer(RegisterStatus.Closed);
        var args = LaunchArgs();
        var (to, port) = LoginAddress(args);
        ServerDialects.Current = ServerDialects.Select(to, args.Dialect);   // as the login that follows
        WebLoginOnFile();
        RegisterAnswer answer;
        try
        {
            answer = await RegisterOffers.Request(to, port, (before, heard) =>
                RegisterClient.AskAsync(to, port, id, "KR", password, machine, ct: stop, webBefore: before, heard: heard), AskPlainPassword());
        }
        catch (PasswordHeldException) { GD.Print("live: new account: the player keeps the password, nothing was sent"); throw; }
        GD.Print($"live: new account: {answer.Status} {(answer.Rule == RegisterRule.None ? "" : answer.Rule)}");
        return answer;
    }
}
