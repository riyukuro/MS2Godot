using System.Buffers.Binary;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Extended;

/// <summary>How far the character is with a notice of the wanted board.</summary>
public enum WantedState : byte { Open, InProgress, Ready, Claimed }

/// <summary>One notice as the server posts it: the quest it stands for, how far it is, and for a field boss its map and the seconds until it
/// comes (0: it is there, or the notice has none).</summary>
public readonly record struct WantedNotice(int QuestId, WantedState State, int Progress, int Goal, int BossMapId, int BossSpawnSeconds);

/// <summary>
/// 0xE00F from a server of the extended dialect: the wanted board. Body, little endian: u8 kind, then kind 0 (<see cref="Open"/>, the
/// answer to talking to the board) and 1 (<see cref="Update"/>) i32 seconds to the next notices (0 or more), u8 count (at most
/// <see cref="Most"/>), and per notice i32 quest (above 0), u8 state (0 to 3), i32 progress, i32 goal (0 &lt;= progress &lt;= goal), i32 boss map
/// (0 or more), i32 seconds to the boss (0 or more); kind 2 (<see cref="Close"/>) nothing. A short body, one with bytes left over or with
/// a value outside of these is malformed and ignored whole.
/// </summary>
public sealed class WantedBoardMessage
{
    public const ushort Op = 0xE00F;
    public const byte Open = 0, Update = 1, Close = 2;
    public const int Most = 32;
    const int NoticeBytes = 21;

    public byte Kind;
    public int NextSeconds;
    public WantedNotice[] Notices = [];

    /// <summary>The message of a body, or false for a malformed one.</summary>
    public static bool TryRead(ReadOnlySpan<byte> body, out WantedBoardMessage message)
    {
        message = null;
        if (body.IsEmpty) return false;
        byte kind = body[0];
        body = body[1..];
        if (kind == Close)
        {
            if (!body.IsEmpty) return false;
            message = new() { Kind = kind };
            return true;
        }
        if (kind > Close || body.Length < 5) return false;
        int next = Int(body), count = body[4];
        body = body[5..];
        if (next < 0 || count > Most || body.Length != count * NoticeBytes) return false;
        var list = new WantedNotice[count];
        for (int i = 0; i < count; i++, body = body[NoticeBytes..])
        {
            var n = new WantedNotice(Int(body), (WantedState)body[4], Int(body[5..]), Int(body[9..]), Int(body[13..]), Int(body[17..]));
            if (n.QuestId <= 0 || n.State > WantedState.Claimed || n.Progress < 0 || n.Goal < n.Progress || n.BossMapId < 0 || n.BossSpawnSeconds < 0) return false;
            list[i] = n;
        }
        message = new() { Kind = kind, NextSeconds = next, Notices = list };
        return true;

        static int Int(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32LittleEndian(b);
    }
}

/// <summary>
/// 0xE00F to a server of the extended dialect: u8 command, and for all but <see cref="Close"/> an i32: the quest of the notice that is taken
/// or whose reward is claimed, or the object id of the board that is talked to. Only the extended profile has a number for it, so no other
/// connection can send it.
/// </summary>
public sealed record WantedBoardRequest(byte Command, int Id = 0) : IOutPacket
{
    public const byte Take = 0, Claim = 1, Close = 2, Open = 3;
    public Outbound Op => (Outbound)WantedBoardMessage.Op;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        if (Command != Close) w.WriteInt(Id);
    }
}
