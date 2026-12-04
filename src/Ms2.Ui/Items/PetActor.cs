using Ms2.Quest;

namespace Ms2.Ui.Items;

/// <summary>
/// The field pet actor's name and its option hide: CPet (unit_140b0f4c0_petactor.cpp), made by CSceneStateGame::OnFieldAddPet
/// (scenestategame.cpp:9682).
/// </summary>
public static class PetActor
{
    /// <summary>The string table of the pet names (the table id FUN_141811980 is given at @0x140b10c80).</summary>
    public const int PetNameTable = 0x3b;

    /// <summary>
    /// CPet::FUN_140b10150 @0x140b10150 (:390): 0 without an owner pc; 1 for the own pc's pet while DisplayHideMyPet is on, 1 for
    /// another pc's pet while DisplayShowOnlyMyPet is on; else IsHidden (any hide reason on the pet).
    /// <paramref name="hideOtherPet"/> is the GMS2 option DisplayHideOtherPet (its option movie's m_displayHideOtherPet check box,
    /// the KMS client has neither): taken here to hide another pc's pet, the way DisplayShowOnlyMyPet does.
    /// STILL-OPEN: the GMS2 exe's own pet hide function was not found, so which pets DisplayHideOtherPet hides is INFERRED from the
    /// option's name and place next to DisplayHideMyPet.
    /// </summary>
    public static bool Hidden(bool hasOwner, bool ownerIsMine, bool hideMyPet, bool showOnlyMyPet, bool hideOtherPet, bool hideReasons)
    {
        if (!hasOwner) return false;
        if (hideMyPet && ownerIsMine) return true;
        if ((showOnlyMyPet || hideOtherPet) && !ownerIsMine) return true;
        return hideReasons;
    }

    /// <summary>
    /// CPet::FUN_140b10c80 @0x140b10c80 (:595), called with the packet's name by OnFieldAddPet (scenestategame.cpp:9709): an empty
    /// name becomes the pet name table's text of the pet id (<paramref name="tableName"/>); a name then (and an npc row with a name
    /// tag) is put on the tag by vfunc_76, for a pet without an owner (a taming npc) inside s_pet_tamingnpc_name with the prefix
    /// s_pet_tamingnpc_max_perfix_name at the maximum taming point or s_pet_tamingnpc_default_perfix_name. Null: the tag keeps
    /// the npc row's name (no name, or the row has no name tag).
    /// </summary>
    public static string TagText(string packetName, string tableName, bool rowNametag, int ownerId, bool tamingPointMax, Func<string, string> common)
    {
        string name = string.IsNullOrEmpty(packetName) ? tableName ?? "" : packetName;
        if (name.Length == 0 || !rowNametag) return null;
        if (ownerId != 0) return name;
        string prefix = common(tamingPointMax ? "s_pet_tamingnpc_max_perfix_name" : "s_pet_tamingnpc_default_perfix_name");
        return ClientFormat.Format(common("s_pet_tamingnpc_name"), prefix, name);
    }
}
