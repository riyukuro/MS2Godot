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
    /// <summary>Charges given back to a skill.</summary>
    public Action<RechargeRefund> GiveBack = static _ => { };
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
            default: return false;
        }
        if (!read && malformed.Add(opcode)) Log($"packet 0x{opcode:X4} of {body.Length} bytes is malformed, ignored");
        return true;
    }

    public void Clear()
    {
        FieldRewards.Clear();
        malformed.Clear();
    }
}
