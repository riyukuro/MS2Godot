// The roulette dialog's packets (client/ms2/uirewardnotify.cpp UIRouletteDialog, uitalkcinematic.cpp:1133, cinematiccomponent.cpp:1215).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Outbound BonusGame (SendOp 0x43; GMS2 0x44): u8 0 + i32 the game id when the "RouletteDialog" talk command opens
/// (UITalkManager::FUN_141b1eb90, uitalkcinematic.cpp:1133, atoi of the argument); u8 2 the spin
/// (CRouletteCinematicComponent::vfunc_2 @0x141081620, cinematiccomponent.cpp:1215, followed by SendNpcTalkMode2(0)); u8 3 the last spin's end
/// (UIRouletteDialog::vfunc_28 "onSpinComplete" @0x141ac4ec0, uirewardnotify.cpp). The server answers a load with <see cref="RouletteMessage"/> of mode 1
/// (the twelve slots) and a spin with mode 2.
/// </summary>
public sealed record BonusGameRequest(byte Command, int GameId = 0) : IOutPacket
{
    public const byte LoadCommand = 0, SpinCommand = 2, EndCommand = 3;
    public Outbound Op => Outbound.BonusGame;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        if (Command == LoadCommand) w.WriteInt(GameId);
    }
}

/// <summary>One slot of the roulette: item id, rarity (Unk_VipItemRank, a byte) and amount.</summary>
public readonly record struct RouletteItem(int ItemId, int Rarity, int Count);

/// <summary>One spin of the roulette (Unk_RouletteSpin): the slot (0 to 11) it stops on and the item it gives (id, amount, rarity as a short).</summary>
public readonly record struct RouletteSpin(int Slot, int ItemId, int Count, int Rarity);

/// <summary>RecvOp::BonusGame (UIRouletteDialog::OnRoulettePacket @0x141ac5e70, uirewardnotify.cpp). Mode 1: u8 the flag (m_1e0), i32 count and per
/// slot i32 item id, u8 rarity, i32 amount, then i32 (m_178); it opens the dialog. Mode 2: i32 count and per spin i32 slot, i32 item id, i32 amount,
/// i16 rarity; it starts the spins. <see cref="Read"/> returns null for other modes.</summary>
public sealed record RouletteMessage(byte Mode, byte Flag, IReadOnlyList<RouletteItem> Items, int Extra, IReadOnlyList<RouletteSpin> Spins) {
    public const byte Open = 1, Spin = 2;
    public static RouletteMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case Open:
            {
                byte flag = r.ReadByte();
                int n = r.ReadInt();
                var items = new List<RouletteItem>(n > 0 && n < 4096 ? n : 0);
                for (int i = 0; i < n && i < 4096; i++) { int id = r.ReadInt(); int rank = r.ReadByte(); items.Add(new RouletteItem(id, rank, r.ReadInt())); }
                return new RouletteMessage(mode, flag, items, r.ReadInt(), Array.Empty<RouletteSpin>());
            }
            case Spin:
            {
                int n = r.ReadInt();
                var spins = new List<RouletteSpin>(n > 0 && n < 4096 ? n : 0);
                for (int i = 0; i < n && i < 4096; i++) { int slot = r.ReadInt(), id = r.ReadInt(), count = r.ReadInt(); spins.Add(new RouletteSpin(slot, id, count, (ushort)r.ReadShort())); }
                return new RouletteMessage(mode, 0, Array.Empty<RouletteItem>(), 0, spins);
            }
            default: return null;
        }
    }
}
