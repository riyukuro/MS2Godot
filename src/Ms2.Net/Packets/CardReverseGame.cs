using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>One card of the deck message: i32 item id, u8 rank, i32 count.</summary>
public sealed record CardReverseCard(int ItemId, byte Rank, int Count);

/// <summary>
/// Inbound CardReverseGame (RecvOp 0xDA; GMS2 0xDC), UICardReverseGameDialog::vfunc_79 (uicardreversegamedialog.cpp:180): u8 mode,
/// 0 deck: i32, i32, i32 count, count x <see cref="CardReverseCard"/>; 1 shuffle; 2 pick: i32 the card index; 3 result: u8.
/// </summary>
public sealed record CardReverseMessage(byte Mode, int Value1, int Value2, IReadOnlyList<CardReverseCard> Cards, int Index, byte Result)
{
    public const byte Deck = 0, Shuffle = 1, Pick = 2, ResultMode = 3;

    public static CardReverseMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var m = new CardReverseMessage(mode, 0, 0, null, 0, 0);
        switch (mode)
        {
            case Deck:
            {
                int a = r.ReadInt(), b = r.ReadInt();
                int n = r.ReadInt();
                var cards = new List<CardReverseCard>(Math.Max(0, Math.Min(n, 64)));
                for (int i = 0; i < n; i++) cards.Add(new CardReverseCard(r.ReadInt(), r.ReadByte(), r.ReadInt()));
                return m with { Value1 = a, Value2 = b, Cards = cards };
            }
            case Pick: return m with { Index = r.ReadInt() };
            case ResultMode: return m with { Result = r.ReadByte() };
            default: return m;
        }
    }
}

/// <summary>
/// Outbound CardReverseGame (SendOp 0x86; GMS2 0x87), a single u8: 0 load (OnLoadInit, :162), 1 shuffle (onShuffleButton),
/// 2 a card was clicked (onCardClick; the client writes no index, it keeps the clicked one itself).
/// </summary>
public sealed record CardReverseRequest(byte Command) : IOutPacket
{
    public const byte Load = 0, ShuffleCommand = 1, CardClick = 2;
    public Outbound Op => Outbound.CardReverseGame;
    public void Write(ByteWriter w) { w.WriteByte(Command); }
}
