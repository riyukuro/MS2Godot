using System.Globalization;
using System.Text;
using System.Text.Json;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

/// <summary>
/// What a server tells of itself for the list, before anybody logs in. All of it is a stranger's: <see cref="Of(ServerInfoAnswer)"/>
/// leaves out whatever is not within these limits, and the page shows the rest as plain text.
/// </summary>
public sealed record ServerInfo
{
    /// <summary>The longest description and link address, in characters, and the largest numbers of players the list has room for.</summary>
    public const int TextLength = 160, LinkLength = 200, MostPlayers = 99_999;
    /// <summary>More marks on one letter than any writing has: they would grow out of their line.</summary>
    const int MarksOnALetter = 4;

    /// <summary>Who plays there right now, and how many fit in; null when the server does not say.</summary>
    public int? Players { get; init; }
    public int? Most { get; init; }
    /// <summary>Its rates when they are not 1x, and the Unix second they end, to the minute; null for rates that stay.</summary>
    public ServerRateSet? Rates { get; init; }
    public long? RatesEnd { get; init; }
    public string Text { get; init; } = "";
    /// <summary>Addresses that begin with https, in the one form the question shows and the browser gets; "" for none. The Discord one is of
    /// Discord's own two hosts: a button with that name opens nothing else.</summary>
    public string Discord { get; init; } = "";
    public string Web { get; init; } = "";
    /// <summary>The hash of its picture, by which the page finds it, and its size; "" for none.</summary>
    public string Picture { get; init; } = "";
    public int PictureWidth { get; init; }
    public int PictureHeight { get; init; }

    static readonly ServerInfo Nothing = new();
    internal ServerInfo OrNull => this == Nothing ? null : this;

    /// <summary>What of a server's answer can be shown, still without its picture; null for nothing.</summary>
    public static ServerInfo Of(ServerInfoAnswer said, DateTimeOffset? now = null)
    {
        var rates = said.Rates is { Fits: true, IsOne: false } ? said.Rates : null;
        long? end = rates != null && said.RatesLeft is > 0 and <= ServerRateSet.MostSeconds ? (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() + said.RatesLeft : null;
        int? players = said.Players is >= 0 and <= MostPlayers ? said.Players : null;
        return new ServerInfo
        {
            Players = players, Most = players != null && said.Most is >= 1 and <= MostPlayers ? said.Most : null,
            Text = Words(said.Text), Discord = Invite(said.Discord), Web = Link(said.Website),
            Rates = rates, RatesEnd = end is { } at ? (at + 30) / 60 * 60 : null,
        }.OrNull;
    }

    static string Words(string text)
    {
        text = text?.Trim() ?? "";
        return text.Length <= TextLength && Shows(text) ? text : "";
    }

    static string Link(string address) =>
        address != null && ChatWebLinks.Check(address) is { Length: <= LinkLength } checkedForm && checkedForm.StartsWith("https://", StringComparison.Ordinal) ? checkedForm : "";

    static string Invite(string address) =>
        Link(address) is { Length: > 0 } link && (link.StartsWith("https://discord.gg/", StringComparison.Ordinal) || link.StartsWith("https://discord.com/", StringComparison.Ordinal)) ? link : "";

    /// <summary>Letters and signs by their kind that are drawn as nothing: the Hangul fillers and the empty braille pattern.</summary>
    static bool Blank(Rune r) => r.Value is 0x115F or 0x1160 or 0x3164 or 0xFFA0 or 0x2800;

    /// <summary>Characters a player can see, in one line that runs the way its letters do.</summary>
    static bool Shows(string text)
    {
        int marks = 0;
        bool seen = false;
        foreach (var r in text.EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(r);
            if (r.Value == 0xFFFD || kind is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned) return false;
            bool mark = kind is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
            marks = mark ? marks + 1 : 0;
            if (marks > MarksOnALetter) return false;
            seen |= !mark && kind != UnicodeCategory.SpaceSeparator && !Blank(r);
        }
        return seen;
    }

    // ---- what the list's file keeps, so the page has its place for it from the start

    /// <summary>Without the players and the rates: they are of the moment.</summary>
    internal ServerInfo Lasting => (this with { Players = null, Most = null, Rates = null, RatesEnd = null }).OrNull;

    /// <summary>From the file, held to the same limits; null when it says nothing this version can show.</summary>
    internal static ServerInfo Of(JsonElement file)
    {
        if (file.ValueKind != JsonValueKind.Object) return null;
        var info = new ServerInfo { Text = Words(Said("text")), Discord = Invite(Said("discord")), Web = Link(Said("website")) };
        if (Said("picture") is { } hash && Ms2.Formats.Pack.ServerPackStore.IsHash(hash) && Side("picture_width", ServerPicture.MaxWidth) is > 0 and var w && Side("picture_height", ServerPicture.MaxHeight) is > 0 and var h)
            info = info with { Picture = hash, PictureWidth = w, PictureHeight = h };
        return info.OrNull;

        string Said(string key) => file.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int Side(string key, int most) => file.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int side) && side <= most ? side : 0;
    }

    internal JsonElement ToFile()
    {
        var file = new Dictionary<string, object>();
        if (Text.Length > 0) file["text"] = Text;
        if (Discord.Length > 0) file["discord"] = Discord;
        if (Web.Length > 0) file["website"] = Web;
        if (Picture.Length > 0) (file["picture"], file["picture_width"], file["picture_height"]) = (Picture, PictureWidth, PictureHeight);
        return JsonSerializer.SerializeToElement(file);
    }
}
