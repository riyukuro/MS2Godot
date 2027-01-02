using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>The rates of a server in percent of the tables' amounts: 100 is 1x. In a request 0 is "as it is".</summary>
public readonly record struct ServerRateSet(int KillExp, int QuestExp, int Meso, int Drop) {
    public const int One = 100, Min = 10, Max = 10_000, MaxDrop = 1000;
    /// <summary>An event lies within a year and a day, its start and its end.</summary>
    public const int MostSeconds = 366 * 86_400;
    public static readonly ServerRateSet AllOne = new(One, One, One, One);

    public bool IsOne => this == AllOne;
    /// <summary>Rates a server can have.</summary>
    public bool Fits => Within(KillExp, Max) && Within(QuestExp, Max) && Within(Meso, Max) && Within(Drop, MaxDrop);
    static bool Within(int rate, int most) => rate >= Min && rate <= most;

    public static ServerRateSet Read(ByteReader r) => new(r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt());
    public void Write(ByteWriter w) { w.WriteInt(KillExp); w.WriteInt(QuestExp); w.WriteInt(Meso); w.WriteInt(Drop); }
}

/// <summary>Why a <see cref="RatesMessage"/> came.</summary>
public enum RatesKind : byte {
    /// <summary>When the player enters, and at each change.</summary>
    State = 0,
    /// <summary>The state, and the player asked for the window.</summary>
    Open = 1,
    /// <summary>The answer to a <see cref="RatesRequest"/>, with the state after it.</summary>
    Answer = 2,
}

/// <summary>Rates that stand in for the lasting ones from a start to an end, both in Unix seconds of the server's clock.</summary>
public sealed record RatesEvent(ServerRateSet Rates, long Start, long End);

/// <summary>
/// Inbound Extension ServerRates (docs/live-rates.md): the lasting rates, the event that is planned or runs, the server's clock, and the
/// rates of this moment. <see cref="MayChange"/> only says whether a window with entries makes sense: the server checks every request.
/// </summary>
public sealed record RatesMessage(RatesKind Kind, bool Done, string Message, bool MayChange, ServerRateSet Always, RatesEvent Event, long ServerNow, ServerRateSet Now) {
    /// <summary>The longest answer that is read.</summary>
    public const int MaxMessage = 300;
    /// <summary>The last time that is read, in Unix seconds: the end of the year 9998. A date ends with 9999, and a window counts days from here on.</summary>
    public const long LastSecond = 253_370_764_799;

    /// <summary>What an Extension packet says for a connection that agreed on <paramref name="agreed"/>: null for another command or a kind
    /// this build does not know, and null unread when the connection did not agree on it. Throws when an agreed one does not read.</summary>
    public static RatesMessage Accept(ExtensionSet agreed, RawPacket p) =>
        agreed.Has(ServerExtension.ServerRates) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.ServerRates ? Read(p.Reader()) : null;

    public static RatesMessage Read(ByteReader r) {
        if (r.ReadByte() != (byte) ExtensionCommand.ServerRates) throw new InvalidDataException("not an extension ServerRates");
        var kind = (RatesKind) r.ReadByte();
        if (kind > RatesKind.Answer) return null;
        bool done = true;
        string message = "";
        if (kind == RatesKind.Answer) {
            done = r.ReadByte() != 0;
            message = r.ReadUnicodeString();
            if (message.Length > MaxMessage || (message.Length > 0 && !SeenText.Shows(message))) throw new InvalidDataException("an answer about the rates that does not show");
        }
        bool mayChange = r.ReadByte() != 0;
        var always = Rates(r);
        bool planned = r.ReadByte() != 0;
        var eventRates = planned ? Rates(r) : default;
        long now = Time(r), start = Time(r), end = Time(r);
        if (planned && end <= start) throw new InvalidDataException("rates of an event that ends before it starts");
        var current = Rates(r);
        r.ExpectEnd("Extension ServerRates");
        return new RatesMessage(kind, done, message, mayChange, always, planned ? new RatesEvent(eventRates, start, end) : null, now, current);
    }

    static ServerRateSet Rates(ByteReader r) => ServerRateSet.Read(r) is { Fits: true } rates ? rates : throw new InvalidDataException("rates no server has");

    static long Time(ByteReader r) => r.ReadLong() is >= 0 and <= LastSecond and var at ? at : throw new InvalidDataException("rates at a time no clock shows");
}

public enum RatesAction : byte { Status = 0, Always = 1, Event = 2, NoEvent = 3, AllOne = 4 }

/// <summary>
/// Outbound Extension ServerRates: an admin asks for a change. A rate of 0 stays as it is (in an event: is the lasting one), and a start of
/// 0 is now. The server checks the right and the numbers; its answer is a <see cref="RatesMessage"/> of kind Answer.
/// </summary>
public sealed record RatesRequest(RatesAction Action, ServerRateSet Rates = default, long Start = 0, long End = 0) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerRates);
        w.WriteByte(0);
        w.WriteByte((byte) Action);
        Rates.Write(w);
        w.WriteLong(Start);
        w.WriteLong(End);
    }
}
