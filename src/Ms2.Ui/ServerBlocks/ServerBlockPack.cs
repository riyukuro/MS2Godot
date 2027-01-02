using System.Text;
using System.Text.Json;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;

namespace Ms2.Ui.ServerBlocks;

/// <summary>
/// What the laid data pack has in <c>blocks/</c>: the bodies of panels that its server shows by name, and words that count from the start of
/// the connection. It is for a connection of that server only (<see cref="For"/>).
/// </summary>
public sealed class ServerBlockPack
{
    readonly ServerPack pack;

    ServerBlockPack(ServerPack pack) => this.pack = pack;

    /// <summary>The blocks of the laid pack on a connection; null when its server did not offer this very pack there. A pack an author laid
    /// by hand does nothing at another server either.</summary>
    /// <param name="offered">The hash the server offered on this connection; null without an offer.</param>
    /// <param name="anywhere">The author's switch of the command line: whatever the server offers.</param>
    public static ServerBlockPack For(ServerPack laid, string offered, bool anywhere = false) => laid != null && (anywhere || laid.Hash == offered) ? new(laid) : null;

    /// <summary>The body of a panel, or null when the pack has none of this name.</summary>
    /// <exception cref="InvalidDataException">The file can not be read or is another one by now.</exception>
    public byte[] Panel(string name) => Read(ServerPackRules.BlockPanels + name + ".json");

    public bool HasWords => pack.Files.Any(f => f.Archive == null && f.Name == ServerPackRules.BlockWords);

    /// <summary>The words of the pack, in its order.</summary>
    /// <exception cref="InvalidDataException">The file does not read.</exception>
    public IReadOnlyList<ServerBlockMessage.Word> Words() => Read(ServerPackRules.BlockWords) is { } b ? WordsOf(b) : [];

    byte[] Read(string name)
    {
        try { return pack.Block(name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ServerPackException) { throw new InvalidDataException($"{name} of the server's pack can not be read", e); }
    }

    static List<ServerBlockMessage.Word> WordsOf(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = ServerPackRules.MaxBlockDepth });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("words", out var words) || words.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("the pack's words without \"words\"");
            var read = new List<ServerBlockMessage.Word>();
            foreach (var w in words.EnumerateObject())
            {
                if (!ServerBlockMessage.IsName(w.Name)) throw new InvalidDataException("a word of the pack with a name that can not be");
                read.Add(new(w.Name, false, Encoding.UTF8.GetBytes(w.Value.GetRawText())));
            }
            return read;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new InvalidDataException("the pack's words do not read", e); }
    }

    /// <summary>The author's tool: what this client would refuse a file of <c>blocks/</c> for.</summary>
    public static IEnumerable<string> Faults(ServerBlockTable table, string name, byte[] json)
    {
        if (name != ServerPackRules.BlockWords) return FaultOf(() => ServerBlockReader.Panel(table, json));
        List<ServerBlockMessage.Word> words = [];
        var faults = FaultOf(() => words = WordsOf(json)).ToList();
        foreach (var w in words)
        {
            if (words.Count(o => o.Name == w.Name) > 1) faults.Add($"the word '{w.Name}' comes twice");
            else if (table.WordOf(w.Name) is not { } word) faults.Add($"the word '{w.Name}', which this client does not have");
            else faults.AddRange(FaultOf(() => ServerBlockReader.Word(word, w.Json)).Select(f => $"{w.Name}: {f}"));
        }
        return faults;
    }

    static string[] FaultOf(Action read)
    {
        try { read(); return []; }
        catch (InvalidDataException e) { return [e.Message.Replace("a server window with ", "", StringComparison.Ordinal)]; }
    }
}
