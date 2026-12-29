namespace Ms2.Ui.Items;

/// <summary>
/// CItemDataTable's item tags (InitItemTags @0x14055b3f0, itemdatatable.cpp:1241): AddItemTag(n, name) for n = 1..219 in
/// this order. GetTagByName (:578) gives the tag of a name compared without case, 0 for a name not listed; an item's
/// stringTag (CItemData Load, itemdata.cpp:338) and an ingredient's tag (CIngredientContainer::FUN_14026b9d0) are read
/// through it, and CItemData::HasStringTag compares the tags.
/// </summary>
public static class ItemTags
{
    static readonly string[] names =
    {
        "FreeChannelChatCoupon",
        "FreeWorldChatCoupon",
        "FreeSuperChatCoupon",
        "FreeReviveCoupon",
        "FreeDesignCoupon",
        "FreePetNameChangeCoupon",
        "DungeonRewardTicketA",
        "DungeonRewardTicketB",
        "DungeonRewardTicketC",
        "air_taxi",
        "air_taxi_advanced",
        "beauty_face",
        "beauty_hair",
        "beauty_itemcolor",
        "beauty_skin",
        "beauty_makeup",
        "beauty_hair_special",
        "beauty_hair_special_bonus",
        "Cashshop_Figure",
        "party_call",
        "ShadowPointReset",
        "LulluKey",
        "LulluBox",
        "LulluKey01",
        "LulluBox01",
        "LulluKey02",
        "LulluBox02",
        "LulluKey03",
        "LulluBox03",
        "LulluKey04",
        "LulluBox04",
        "LulluKey05",
        "LulluBox05",
        "LulluKey06",
        "LulluBox06",
        "LulluKey07",
        "LulluBox07",
        "LulluKey08",
        "LulluBox08",
        "LulluKey09",
        "LulluBox09",
        "LulluKey10",
        "LulluBox10",
        "LulluKey11",
        "LulluBox11",
        "LulluKey12",
        "LulluBox12",
        "LulluKey13",
        "LulluBox13",
        "LulluKey14",
        "LulluBox14",
        "LulluKey15",
        "LulluBox15",
        "LulluKey16",
        "LulluBox16",
        "LulluKey17",
        "LulluBox17",
        "LulluKey18",
        "LulluBox18",
        "LulluKey19",
        "LulluBox19",
        "LulluKey20",
        "LulluBox20",
        "LulluKey21",
        "LulluBox21",
        "LulluKey22",
        "LulluBox22",
        "LulluKey23",
        "LulluBox23",
        "LulluKey24",
        "LulluBox24",
        "LulluKey25",
        "LulluBox25",
        "LulluKey26",
        "LulluBox26",
        "LulluKey27",
        "LulluBox27",
        "LulluKey28",
        "LulluBox28",
        "LulluKey29",
        "LulluBox29",
        "LulluKey30",
        "LulluBox30",
        "PetBox",
        "DungeonLimitItem",
        "SkinGemDustA",
        "SkinGemDustB",
        "SkinCrystal",
        "SkinGemMaterial",
        "CharmStone",
        "ProtectStone",
        "MetaCell",
        "RedCrystal",
        "GreenCrystal",
        "BlueCrystal",
        "CrystalPiece",
        "Onix",
        "ChaosOnix",
        "CrystalGemstone",
        "FishingLure",
        "LockItemOptionWeapon",
        "LockItemOptionArmor",
        "LockItemOptionAccessory",
        "LockItemOptionPet",
        "UGCEventOxOpen",
        "ItemExtraction",
        "PetExtraction",
        "ExpenseRewardTicket",
        "AutoMastery",
        "DustBlue",
        "DustPurple",
        "DustOrange",
        "DustWhite",
        "DustRed",
        "DustGreen",
        "DustCyan",
        "DustYellow",
        "SkillBookTreeAddTabCoupon",
        "EpicCharmStone",
        "EpicProtectStone",
        "SlimeFood",
        "Firework",
        "GemstoneA01",
        "GemstoneA02",
        "GemstoneA03",
        "GemstoneA04",
        "GemstoneA05",
        "GemstoneA06",
        "GemstoneA07",
        "GemstoneA08",
        "GemstoneA09",
        "GemstoneA10",
        "GemstoneB01",
        "GemstoneB02",
        "GemstoneB03",
        "GemstoneB04",
        "GemstoneB05",
        "GemstoneB06",
        "GemstoneB07",
        "GemstoneB08",
        "GemstoneB09",
        "GemstoneB10",
        "GemstoneC01",
        "GemstoneC02",
        "GemstoneC03",
        "GemstoneC04",
        "GemstoneC05",
        "GemstoneC06",
        "GemstoneC07",
        "GemstoneC08",
        "GemstoneC09",
        "GemstoneC10",
        "GemstoneD01",
        "GemstoneD02",
        "GemstoneD03",
        "GemstoneD04",
        "GemstoneD05",
        "GemstoneD06",
        "GemstoneD07",
        "GemstoneD08",
        "GemstoneD09",
        "GemstoneD10",
        "GemstoneE01",
        "GemstoneE02",
        "GemstoneE03",
        "GemstoneE04",
        "GemstoneE05",
        "GemstoneE06",
        "GemstoneE07",
        "GemstoneE08",
        "GemstoneE09",
        "GemstoneE10",
        "GemstoneF01",
        "GemstoneF02",
        "GemstoneF03",
        "GemstoneF04",
        "GemstoneF05",
        "GemstoneF06",
        "GemstoneF07",
        "GemstoneF08",
        "GemstoneF09",
        "GemstoneF10",
        "GemstoneG01",
        "GemstoneG02",
        "GemstoneG03",
        "GemstoneG04",
        "GemstoneG05",
        "GemstoneG06",
        "GemstoneG07",
        "GemstoneG08",
        "GemstoneG09",
        "GemstoneG10",
        "GemstoneH01",
        "GemstoneH02",
        "GemstoneH03",
        "GemstoneH04",
        "GemstoneH05",
        "GemstoneH06",
        "GemstoneH07",
        "GemstoneH08",
        "GemstoneH09",
        "GemstoneH10",
        "EnchantJockerItemNormal",
        "EnchantJockerItemRare",
        "EnchantJockerItemElite",
        "EnchantJockerItemExcellent",
        "EnchantJockerItemLegendary",
        "EnchantJockerItemEpic",
        "FameCompletionTicket",
        "PrismShard",
        "PrismStone",
        "WeddingHallCoupon_Grade1",
        "WeddingHallCoupon_Grade2",
        "WeddingHallCoupon_Grade3",
        "GuildStorageItemOnlyToMe",
        "PetEXP",
        "UGCMapOX",
        "Enix",
        "Eragonix",
    };

    // GMS2 CItemDataTable::InitItemTags (GMS2_64/maplestory2.exe @0x14035a260) inserts four DungeonRewardType tags at
    // indices 10..13, shifting air_taxi..WeddingHallCoupon_Grade3 (KMS 10..214) to GMS2 14..218 and omitting KMS 215..219.
    const int Gms2ShiftStart = 10, Gms2Shift = 4, Gms2Max = 218;
    static readonly string[] gms2DungeonTypes =
    {
        "DungeonRewardTypeA",
        "DungeonRewardTypeB",
        "DungeonRewardTypeC",
        "DungeonRewardTypeD",
    };

    static readonly Dictionary<string, int> byName = BuildByName();

    static Dictionary<string, int> BuildByName()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Length; i++) d.TryAdd(names[i], i + 1);
        for (int i = 0; i < gms2DungeonTypes.Length; i++) d.TryAdd(gms2DungeonTypes[i], names.Length + i + 1);
        return d;
    }

    /// <summary>GetTagByName: the canonical tag id of a name (no case), 0 when the name is not a tag.</summary>
    public static int ByName(string name) =>
        name == null ? 0 : byName.TryGetValue(name, out int t) || ofRecipes.TryGetValue(name, out t) ? t : 0;

    // the tags the exe does not list but a recipe asks for, numbered past every tag of a packet (OfRecipe)
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> ofRecipes = new(StringComparer.OrdinalIgnoreCase);
    const int FirstOfRecipes = 0x10000;
    static int lastOfRecipes = FirstOfRecipes - 1;

    /// <summary>
    /// The tag a recipe's ingredient names. DEPARTURE: the client drops a name its exe does not list (tag 0) and then counts the item
    /// the ingredient is shown with. A server's newer game files ask for fish of a tier (FishTier1 to 6) this way, with a stand-in item
    /// nobody owns, and give each such fish the same stringTag; a name of the files gets a tag of its own here, so the bag's
    /// items with it count. The official recipes name listed tags only. Only a recipe adds names: an item's own unlisted tag stays 0.
    /// </summary>
    public static int OfRecipe(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsAsciiDigit(name[0])) return 0;
        int tag = ByName(name);
        return tag != 0 ? tag : ofRecipes.GetOrAdd(name, static _ => Interlocked.Increment(ref lastOfRecipes));
    }

    /// <summary>
    /// The tag name of a wire tag id: KMS2_DEV InitItemTags (@0x14055b3f0, 1..219) when <paramref name="isGms2"/> is false,
    /// GMS2 InitItemTags (GMS2_64 @0x14035a260, 1..218 with DungeonRewardTypeA..D at 10..13) when true; null when out of range.
    /// </summary>
    public static string NameOf(int tag, bool isGms2 = false)
    {
        if (!isGms2)
        {
            if (tag >= 1 && tag <= names.Length) return names[tag - 1];
            int extra = tag - names.Length - 1;
            return extra >= 0 && extra < gms2DungeonTypes.Length ? gms2DungeonTypes[extra] : null;
        }
        if (tag >= 1 && tag < Gms2ShiftStart) return names[tag - 1];
        if (tag >= Gms2ShiftStart && tag < Gms2ShiftStart + Gms2Shift) return gms2DungeonTypes[tag - Gms2ShiftStart];
        if (tag >= Gms2ShiftStart + Gms2Shift && tag <= Gms2Max) return names[tag - Gms2Shift - 1];
        return null;
    }

    /// <summary>
    /// Resolves a wire tag id to the canonical tag id used by <see cref="ByName"/> and <see cref="ItemDataTable.TagItemId(int, bool)"/>.
    /// KMS wire ids pass through unchanged; GMS2 wire ids map via <see cref="NameOf(int, bool)"/> and <see cref="ByName"/>.
    /// </summary>
    public static int FromWire(int tag, bool isGms2) =>
        !isGms2 ? tag : NameOf(tag, true) is { } name ? ByName(name) : 0;
}
