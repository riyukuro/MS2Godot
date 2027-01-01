using Ms2.Net.Packets;

namespace Ms2.Ui.ServerBlocks;

/// <summary>
/// Where blocks come from: the connected server over the extension ServerBlocks, or anything else of this client that puts a server's
/// features into the same messages. Every source has its own numbers for panels and marks, and the player can switch each off; the
/// limits for what is on the screen and the rules for a press are one for all of them.
/// </summary>
/// <param name="id">Names the source for the player's settings; it does not change.</param>
/// <param name="back">Takes what the player did: a <see cref="ServerBlockPress"/> or a <see cref="ServerBlockAsked"/>.</param>
public sealed class ServerBlockSource(string id, Action<ServerBlockOut> back)
{
    string name = "";

    public string Id { get; } = id;

    /// <summary>The name the player reads beside "From the server" and on the option page; empty when it has none that can be shown.</summary>
    public string Name
    {
        get => name;
        set => name = value != null && ServerBlockMessage.IsLine(value) ? value : "";
    }

    /// <summary>The body of a panel in the source's pack, by its name; null when there is none.</summary>
    public Func<string, byte[]> PackPanel { get; init; } = _ => null;

    /// <summary>The player wants to see it. <see cref="ServerBlockState.Switch"/> changes it.</summary>
    public bool On { get; internal set; } = true;
    /// <summary>It may give blocks on this connection. <see cref="ServerBlockState.Opens"/> and <see cref="ServerBlockState.Closes"/> change it.</summary>
    public bool IsOpen { get; internal set; }

    internal readonly ServerBlockFlood ValueFlood = new(), MarkFlood = new();
    internal readonly Dictionary<string, double> Opened = [];
    internal bool MarksShut;

    internal void Back(ServerBlockOut word) => back(word);

    internal void Renew()
    {
        ValueFlood.Clear();
        MarkFlood.Clear();
        Opened.Clear();
        MarksShut = false;
    }
}
