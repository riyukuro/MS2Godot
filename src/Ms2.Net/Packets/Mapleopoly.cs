using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>One board cell of the Load message (FUN_140f227a0): i16 kind, i32 arg, i32 count.</summary>
public sealed record MapleopolyCell(short Kind, int Arg, int Count);

/// <summary>
/// Inbound Mapleopoly (RecvOp 0xE5; GMS2 0xE7), UIBlueMarbleGameDialog::vfunc_79 (uibluemarblegamedialog.cpp): u8 kind, then
/// 0 load: i32 position, i32 free dice, i32 consume item id, i32 consume item count, i32 cell count, cells (<see cref="MapleopolyCell"/>);
/// 2 roll: u8 action, i32 position, i32 dice 1, i32 dice 2, i32 free dice;
/// 4 result: i16 action, i32 position, i32 free dice, i32 arg, i32 arg 2;
/// 6 error: u8 result (1 consume fail, 4 dice complete, 5 not complete).
/// Other kinds read nothing.
/// </summary>
public sealed record MapleopolyMessage(
    byte Kind, int Position, int FreeDice, int ConsumeItemId, int ConsumeItemCount, IReadOnlyList<MapleopolyCell> Cells,
    int Action, int Dice1, int Dice2, int Arg, int Arg2, byte Result)
{
    public const byte Load = 0, Roll = 2, ResultKind = 4, Error = 6;

    public static MapleopolyMessage Read(ByteReader r)
    {
        byte kind = r.ReadByte();
        var m = new MapleopolyMessage(kind, 0, 0, 0, 0, null, 0, 0, 0, 0, 0, 0);
        switch (kind)
        {
            case Load:
            {
                int pos = r.ReadInt(), free = r.ReadInt(), item = r.ReadInt(), itemCount = r.ReadInt();
                int n = r.ReadInt();
                var cells = new List<MapleopolyCell>(Math.Max(0, Math.Min(n, 256)));
                for (int i = 0; i < n; i++) cells.Add(new MapleopolyCell(r.ReadShort(), r.ReadInt(), r.ReadInt()));
                return m with { Position = pos, FreeDice = free, ConsumeItemId = item, ConsumeItemCount = itemCount, Cells = cells };
            }
            case Roll:
            {
                int action = r.ReadByte();
                int pos = r.ReadInt(), d1 = r.ReadInt(), d2 = r.ReadInt(), free = r.ReadInt();
                return m with { Action = action, Position = pos, Dice1 = d1, Dice2 = d2, FreeDice = free };
            }
            case ResultKind:
            {
                int action = r.ReadShort();
                int pos = r.ReadInt(), free = r.ReadInt(), a = r.ReadInt(), b = r.ReadInt();
                return m with { Action = action, Position = pos, FreeDice = free, Arg = a, Arg2 = b };
            }
            case Error: return m with { Result = r.ReadByte() };
            default: return m;
        }
    }
}

/// <summary>
/// Outbound Mapleopoly (SendOp 0x8D; GMS2 0x8E), the board window's requests: u8 0 load (OnLoadInit), u8 1 roll (onDice),
/// u8 3 the move is shown (after onDice's queue), u8 5 + i32 dice 1 + i32 dice 2 the debug roll (onClickDebugDice).
/// </summary>
public sealed record MapleopolyRequest(byte Command, int Dice1 = 0, int Dice2 = 0) : IOutPacket
{
    public const byte LoadCommand = 0, RollCommand = 1, ShownCommand = 3, DebugRollCommand = 5;
    public Outbound Op => Outbound.Mapleopoly;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        if (Command != DebugRollCommand) return;
        w.WriteInt(Dice1);
        w.WriteInt(Dice2);
    }
}
