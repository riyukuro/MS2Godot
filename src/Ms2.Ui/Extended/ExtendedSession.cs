using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// What the extended server the character is on has sent beyond the stock packets. It goes with the game connection (<see cref="Clear"/>);
/// the next server sends its own. A malformed packet, and one this client has no use for, changes nothing and ends nothing.
/// </summary>
public sealed class ExtendedSession
{
    public readonly FieldRewardBook FieldRewards = new();
    public readonly WantedBoardBook WantedBoard = new();
    public readonly SnapshotMeterBook SnapshotMeter = new();
    /// <summary>The channel on the name tag of a player of the field.</summary>
    public readonly GhostTagBook Ghosts = new();
    /// <summary>Charges given back to a skill.</summary>
    public Action<RechargeRefund> GiveBack = static _ => { };
    /// <summary>Where the features' requests go: the game connection.</summary>
    public Action<Ms2.Net.Wire.IOutPacket> Send { set => WantedBoard.Send = SnapshotMeter.Send = value; }
    /// <summary>A line for the log, once for each kind of malformed packet.</summary>
    public Action<string> Log = static _ => { };
    readonly HashSet<ushort> malformed = new();

    /// <summary>One packet of the game connection; true when it was one of the features'.</summary>
    public bool Handle(ProtocolProfile profile, ushort opcode, ReadOnlySpan<byte> body)
    {
        if (!DialectExtension.IsExtension(opcode) || !ExtendedWire.OwnPackets(profile)) return false;
        bool read;
        switch (opcode)
        {
            case DialectExtension.RechargeRefundOp:
                if (read = DialectExtension.TryReadRefund(body, out var refund)) GiveBack(refund);
                break;
            case DialectExtension.FieldRewardsOp:
                if (read = FieldRewardMessage.TryRead(body, out var rewards)) FieldRewards.Apply(rewards);
                break;
            case DialectExtension.WantedBoardOp:
                if (read = WantedBoardMessage.TryRead(body, out var board)) WantedBoard.Apply(board);
                break;
            case DialectExtension.MeterOp:
                read = SnapshotMeter.Read(body);
                break;
            case GhostTagMessage.Op:
                if (read = GhostTagMessage.TryRead(body, out var ghost)) Ghosts.Apply(ghost);
                break;
            default: return false;
        }
        if (!read && malformed.Add(opcode)) Log($"packet 0x{opcode:X4} of {body.Length} bytes is malformed, ignored");
        return true;
    }

    /// <summary>The character enters a new field: what the server named for the players of the one before is dropped.</summary>
    public void NewField() => Ghosts.Clear();

    public void Clear()
    {
        Ghosts.Clear();
        FieldRewards.Clear();
        WantedBoard.Clear();
        SnapshotMeter.Clear();
        malformed.Clear();
    }
}
