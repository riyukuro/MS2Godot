using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Net;

/// <summary>
/// What an id and a password must be for a request for an account. The server checks the same and its answer names the rule with the
/// server's own limits; here they save the player a request, which counts as a try.
/// </summary>
public static class RegisterRules {
    public const int MinId = 3, MaxId = 20, MinPassword = 8, MaxPassword = 64;

    public static bool IdLetter(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
    public static bool PasswordLetter(char c) => c is >= ' ' and <= '~';

    /// <summary>The first rule that is broken, null when both are good.</summary>
    public static RegisterAnswer? Check(string id, string password) {
        id ??= ""; password ??= "";
        if (id.Length is < MinId or > MaxId) return Broken(RegisterRule.IdLength, MinId, MaxId);
        if (!id.All(IdLetter)) return Broken(RegisterRule.IdCharacters);
        if (password.Length is < MinPassword or > MaxPassword) return Broken(RegisterRule.PasswordLength, MinPassword, MaxPassword);
        if (!password.All(PasswordLetter) || password[0] == ' ' || password[^1] == ' ') return Broken(RegisterRule.PasswordCharacters);
        if (string.Equals(id, password, StringComparison.OrdinalIgnoreCase)) return Broken(RegisterRule.PasswordIsId);
        return null;
    }

    static RegisterAnswer Broken(RegisterRule rule, int min = 0, int max = 0) => new(RegisterStatus.NotAllowed, rule, min, max);
}

/// <summary>
/// Server extension Register (docs/server-extensions.md): asks a login server for an account, on a connection of its own. The server
/// says in its hello whether it takes such requests; one that does not (every stock server) gets nothing but the version answer every
/// connection starts with. With the web login agreed the password goes to the https address the server sent, checked as
/// <see cref="WebLogin"/>'s, and never on the game connection; a connection without a good address gives up. The answer is no login.
/// </summary>
public static class RegisterClient {
    /// <summary>The answer version this client reads, posted as <c>version</c>.</summary>
    public const int Version = 1;
    /// <summary>How long the server may take for each of its answers; it waits up to 10 s for its own account server.</summary>
    public const int TimeoutMs = 15000;

    /// <summary>
    /// Never throws but for <paramref name="ct"/> and the held password. <paramref name="id"/> is what the player typed; the login sends it with
    /// <paramref name="region"/> after it, and here the two go apart. <paramref name="http"/> null is the process's client.
    /// <paramref name="webBefore"/>: what is known of the server's web login (<see cref="LoginClient.WebLoginBefore"/>), so a connection without it,
    /// or with another host, sends no password and ends with <see cref="PasswordHeldException"/>, for the player to be asked.
    /// <paramref name="heard"/> gets what this connection's hello offered, and once more with the https host when that answered.
    /// </summary>
    public static async Task<RegisterAnswer> AskAsync(string host, int port, string id, string region, string password, byte[] machineId = null,
        HttpClient http = null, CancellationToken ct = default, int timeoutMs = TimeoutMs, string webBefore = null, Action<ExtensionSet, string> heard = null) {
        machineId ??= new byte[16];
        // one limit for each step, also for a server that goes on sending something else, or never reads or answers the post
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeoutMs);
        try {
            using var transport = new TcpTransport();
            await transport.ConnectAsync(host, port, limit.Token);
            limit.CancelAfter(timeoutMs);
            string address = null;
            bool asked = false;
            while (true) {
                limit.Token.ThrowIfCancellationRequested();
                if (!transport.TryNext(out var p, out bool ended)) {
                    if (ended) return new RegisterAnswer(RegisterStatus.Failed);
                    await Task.Delay(5, limit.Token);
                    continue;
                }
                var agreed = transport.Session?.Extensions ?? ExtensionSet.Empty;
                switch (transport.OpOf(p)) {
                    case Inbound.VersionResult: return new RegisterAnswer(RegisterStatus.Failed);
                    case Inbound.Extension:
                        if (RegisterAnswer.Accept(agreed, p) is { } answer) return answer;
                        address = RegisterRequest.ReadAddress(agreed, p) ?? address;
                        break;
                    case Inbound.RequestLogin when !asked:
                        asked = true;
                        var offered = transport.Session?.Offered ?? ExtensionSet.Empty;
                        heard?.Invoke(offered, "");
                        if (!agreed.Has(ServerExtension.Register)) return new RegisterAnswer(RegisterStatus.Closed);
                        limit.CancelAfter(timeoutMs);
                        WebLogin.Hold(agreed.Has(ServerExtension.WebLogin), address, webBefore);
                        if (agreed.Has(ServerExtension.WebLogin)) {
                            var posted = await PostAsync(address, id, region, password, machineId, http, limit.Token);
                            if (posted.Status is RegisterStatus.Made or RegisterStatus.Taken or RegisterStatus.NotAllowed) heard?.Invoke(offered, WebLogin.HostOf(address));
                            return posted;
                        }
                        await transport.SendAsync(new RegisterRequest(id, password, region, machineId), limit.Token);
                        break;
                }
            }
        } catch (Exception e) when (e is not PasswordHeldException && !ct.IsCancellationRequested) {
            return new RegisterAnswer(RegisterStatus.Failed);
        }
    }

    /// <summary>
    /// Posts <c>{"version", "id", "region", "password", "machine"}</c> and reads <c>{"version", "status", "rule", "min", "max"}</c>.
    /// 429 is too many tries, 404 a server without the page (closed); any other answer, or none, is a failure.
    /// </summary>
    static async Task<RegisterAnswer> PostAsync(string address, string id, string region, string password, byte[] machineId, HttpClient http, CancellationToken ct) {
        var failed = new RegisterAnswer(RegisterStatus.Failed);
        if (WebLogin.HttpsUri(address) is not { } uri) return failed;
        using var response = await WebLogin.PostAsync(uri, Body(id, region, password, machineId), http, ct);
        if (response == null) return failed;
        if (response.StatusCode == HttpStatusCode.TooManyRequests) return new RegisterAnswer(RegisterStatus.Limited);
        if (response.StatusCode == HttpStatusCode.NotFound) return new RegisterAnswer(RegisterStatus.Closed);
        if (response.StatusCode != HttpStatusCode.OK) return failed;
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));   // what does not read is a failure too
        var root = json.RootElement;
        if (root.GetProperty("version").GetInt32() < 1) return failed;
        int Number(string name) => root.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0;
        return root.GetProperty("status").GetString() switch {
            "made" => new RegisterAnswer(RegisterStatus.Made),
            "taken" => new RegisterAnswer(RegisterStatus.Taken),
            "closed" => new RegisterAnswer(RegisterStatus.Closed),
            "not-allowed" => RegisterAnswer.Of((int) RegisterStatus.NotAllowed, Number("rule"), Number("min"), Number("max")),
            _ => failed,
        };
    }

    static byte[] Body(string id, string region, string password, byte[] machineId) {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer)) {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            w.WriteString("id", id);
            w.WriteString("region", region);
            w.WriteString("password", password);
            w.WriteString("machine", new Guid(machineId).ToString());
            w.WriteEndObject();
        }
        return buffer.ToArray();
    }
}
