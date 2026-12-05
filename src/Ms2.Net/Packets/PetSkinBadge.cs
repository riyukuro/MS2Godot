// Inbound PetSkinBadge: UIPetExtractionScrollDialog::vfunc_79 (@0x140e712e0, uipetextractionscrolldialog.cpp).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// The pet extraction answer (PetSkinBadge), as UIPetExtractionScrollDialog::vfunc_79 (@0x140e712e0) reads it: u8 result; for
/// result 0 the i64 pet uid, the i64 badge uid and the badge gem's body (CGemPetSkin::vfunc_3: i32 pet id). 2 is the full
/// inventory, 3 and any other result the invalid one; neither reads more.
/// </summary>
public sealed record PetSkinBadge(byte Result, long PetUid, long BadgeUid, int PetId)
{
    /// <summary>The result of a made badge.</summary>
    public const byte Extracted = 0;
    /// <summary>The results with a notice of their own (s_petextraction_inventoryfull, s_petextraction_invalid).</summary>
    public const byte InventoryFull = 2, Invalid = 3;

    public static PetSkinBadge Read(ByteReader r)
    {
        byte result = r.ReadByte();
        if (result != Extracted)
        {
            r.ExpectEnd("PetSkinBadge");
            return new PetSkinBadge(result, 0, 0, 0);
        }
        long pet = r.ReadLong();
        long badge = r.ReadLong();
        int petId = r.ReadInt();
        r.ExpectEnd("PetSkinBadge");
        return new PetSkinBadge(result, pet, badge, petId);
    }
}
