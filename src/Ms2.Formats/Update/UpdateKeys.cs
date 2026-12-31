namespace Ms2.Formats.Update;

/// <summary>
/// The public halves of the keys an update of the game may be signed with (<see cref="SignedUpdate"/>); either one counts. The second is a
/// spare for the day the first is lost or stolen (docs/client-builds.md). They are part of the program and come from nowhere else: no
/// setting, no environment variable and no file beside the game stands in for them. Another project's builds need keys of their own here.
/// </summary>
public static class UpdateKeys
{
    const string Key = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY5xDcTizBRhebZpYk2Fqhs6uYbI5
        GeXHswj3tZKBp7zXz2G2W/nW6TZbKgYHchHitJkXxO8myoGHH4xVnI+tDA==
        -----END PUBLIC KEY-----
        """;

    const string Spare = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEd3g8NP2X3bBb1255OlMohHWCuNhU
        nSESjXdsH9carPtEYYtjWjoepSkKw9RFd5kKRRqqeD8oLwhqJ87wkG+wyg==
        -----END PUBLIC KEY-----
        """;

    public static IReadOnlyList<string> Ours { get; } = Array.AsReadOnly([Key, Spare]);
}
