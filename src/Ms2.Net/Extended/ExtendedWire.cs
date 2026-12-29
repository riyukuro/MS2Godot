namespace Ms2.Net.Extended;

/// <summary>
/// Where the stock packets of a server of the extended dialect differ from the stock ones: the packet readers ask here. Every answer is
/// false on a stock profile, so a stock server is read exactly as before.
/// </summary>
public static class ExtendedWire
{
    /// <summary>The dialect's own packets (<see cref="Packets.DialectExtension"/>) come on this connection.</summary>
    public static bool OwnPackets(ProtocolProfile profile) => profile?.ExtendedValues == true;

    /// <summary>The dungeon closing photo's value is an i64, its entries 24 bytes.</summary>
    public static bool WideClosingPhoto(ProtocolProfile profile) => profile.ExtendedValues;

    /// <summary>The emote list and learn may come in the KMS2 entry form.</summary>
    public static bool LongEmoteEntries(ProtocolProfile profile) => profile.ExtendedValues;

    /// <summary>The bag has the tabs of <see cref="ExtendedTabs"/>.</summary>
    public static bool MoreTabs(ProtocolProfile profile) => profile.ExtendedValues;

    /// <summary>The number of an outgoing packet that only this dialect has: its own, on a connection of the dialect.</summary>
    public static bool Carries(ProtocolProfile profile, Outbound op, out ushort number)
    {
        number = (ushort)op;
        if (OwnPackets(profile) && Packets.DialectExtension.IsExtension(number)) return true;
        number = 0;
        return false;
    }
}
