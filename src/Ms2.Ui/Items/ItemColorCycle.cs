using System;
using Ms2.Net.Packets;

namespace Ms2.Ui.Items;

/// <summary>
/// Multi-slot dye colour cycle on a worn item (CItemExtraData m_colors / AdvanceCycle,
/// commonfiles/itemextradata.cpp:129-133, 165-174, 299-309, 418-431; CItemDataTable::GetPaletteColorOrRandom
/// @0x140558b70, itemdatatable.cpp:830-843; CEquipModel::FUN_1411ffee0 @0x1411ffee0, equipmodel.cpp:444-453).
/// <para>
/// Items whose &lt;customize&gt; lists more than one defaultColorIndex allocate one colour slot per entry with its
/// palette row (or a random row when the index is -1 / past the palette) and its colorDelay (ms, 0 past the list).
/// Only slot 0 travels on the wire (CItemExtraData::vfunc_5 / vfunc_6 / vfunc_8, itemextradata.cpp:193-219),
/// overwriting slot 0's RGB while preserving its delay and slots 1..N-1. Every frame, PC::vfunc_53 -&gt;
/// CEquipment::FUN_1411e76c0 -&gt; CEquipItem::Update -&gt; CEquipModel::vfunc_19 calls AdvanceCycle; when
/// m_nNextTick &lt; nowMs, m_nNextTick becomes nowMs + current slot's delay and m_nIndex advances mod count.
/// </para>
/// </summary>
public sealed class ItemColorCycle
{
    /// <summary>One colour slot of CItemExtraData::m_colors (EquipColorInfo: m_aRgb[0..2] + m_n2c delay in ms).</summary>
    public readonly record struct Slot(Rgba Primary, Rgba Secondary, Rgba Tertiary, int DelayMs);

    readonly Slot[] slots;
    ulong nextTickMs;

    /// <summary>CItemExtraData::CItemExtraData (@0x140598e60, itemextradata.cpp:129-133): m_nIndex = 0, m_nNextTick = nowMs.</summary>
    public ItemColorCycle(Slot[] slots, ulong initialTickMs)
    {
        if (slots == null || slots.Length == 0) throw new ArgumentException("At least one colour slot is required.", nameof(slots));
        this.slots = slots;
        nextTickMs = initialTickMs;
    }

    /// <summary>CItemExtraData m_bMulti: true only when the item holds more than one colour slot.</summary>
    public bool IsMulti => slots.Length > 1;

    /// <summary>Total colour slots (m_colors.size()).</summary>
    public int Count => slots.Length;

    /// <summary>Current colour slot index (m_nIndex).</summary>
    public int Index { get; private set; }

    /// <summary>Next scheduled tick in milliseconds (m_nNextTick).</summary>
    public ulong NextTickMs => nextTickMs;

    /// <summary>CItemExtraData::GetCurrentColor (@0x14059a2c0, itemextradata.cpp:408-414).</summary>
    public Slot Current => slots[Index];

    /// <summary>CItemExtraData::GetSlotColor (@0x14059a230, itemextradata.cpp:398-404).</summary>
    public Slot SlotAt(int index) => slots[index];

    /// <summary>
    /// CItemExtraData::AdvanceCycle (@0x14059a350, itemextradata.cpp:418-431):
    /// single-slot items never advance; multi-slot items step when m_nNextTick &lt; nowMs, scheduling
    /// m_nNextTick = nowMs + GetCurrentDelay() BEFORE incrementing m_nIndex (wrapping to 0 at Count).
    /// Zero allocations.
    /// </summary>
    public bool Advance(ulong nowMs)
    {
        if (slots.Length <= 1) return false;
        if (nextTickMs < nowMs)
        {
            int delay = slots[Index].DelayMs;
            nextTickMs = nowMs + (ulong)(delay > 0 ? delay : 0);
            if (++Index >= slots.Length) Index = 0;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Builds a multi-slot cycle from the item model's colour head (CItemExtraData::vfunc_4 @0x140599050,
    /// InitColorsFromPalette @0x140599ab0, itemextradata.cpp:165-174, 299-309) and optional wire slot 0
    /// (vfunc_6 / vfunc_8, :200-219). Returns null when the model is not multi-colour or has no palette rows.
    /// </summary>
    public static ItemColorCycle Build(ItemModelTable.Model head, ColorPaletteTable palettes, EquipColor wireSlot0,
        ulong initialTickMs, Func<int, int> nextRandom = null)
    {
        if (head == null || !head.MultiColor || head.Palette == 0 || palettes == null) return null;
        var rows = palettes.Rows(head.Palette);
        if (rows.Count == 0) return null;
        int count = head.DefaultColors.Count;
        var slots = new Slot[count];
        for (int i = 0; i < count; i++)
        {
            int idx = head.DefaultColor(i);
            // CItemDataTable::GetPaletteColorOrRandom (@0x140558b70, itemdatatable.cpp:830-843)
            int sel = idx >= 0 && idx < rows.Count
                ? idx
                : (nextRandom != null ? nextRandom(rows.Count) : Random.Shared.Next(rows.Count));
            if ((uint)sel >= (uint)rows.Count) sel = 0;
            var row = rows[sel];
            slots[i] = new Slot(FromArgb(row.Ch0), FromArgb(row.Ch1), FromArgb(row.Ch2), head.ColorDelay(i));
        }
        // Only slot 0 arrives on the wire (vfunc_6 / vfunc_8 overwrite slot 0 RGB while keeping its delay m_n2c)
        if (wireSlot0.IsDyed)
            slots[0] = new Slot(wireSlot0.Primary, wireSlot0.Secondary, wireSlot0.Tertiary, slots[0].DelayMs);
        return new ItemColorCycle(slots, initialTickMs);
    }

    static Rgba FromArgb(uint v) => new((byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24));
}
