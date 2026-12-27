using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/name_tag_symbol.tscn) of the Insignia packet on a player's name tag (CSceneStateGame::OnNametag,
/// scenestategame.cpp:7314-7331; the tag's setData again, FUN_141a5ff60):
/// - a player added with no symbol shown shows none; a symbol shown builds that symbol's mark;
/// - another symbol replaces the mark (the old one goes); the symbol hidden hides m_symbol and keeps the mark, and shown again
///   shows the same mark (NameTag.setSymbol);
/// - the player's level up and adventure level up (PC::vfunc_131 / vfunc_140's tag refresh) set the symbol line again with them;
/// - GetIcon's rules: a level symbol shows nametag_mark_level50 / level60 by the level, a trophy symbol the step of the player's
///   proxy tally (nametag_mark_trophy2000 / 3000), and without a proxy no mark;
/// - the Display Player Symbol option turned off hides m_symbol on the next refresh, and turned on shows it again;
/// - the field's property 5 (team 1 / 2 its names) and a PvP mode 3 team (red_team / blue_team) show before the insignia and
///   without its shown flag; property 5 applied sets the lines again;
/// - an npc's tag and a root with no tag are not changed (false).
/// The two symbols are the first two of the table that are not enchant symbols and have an icon; their classes are commonNameTag's. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NameTagSymbolCheck : Node3D
{
    public override void _Ready()
    {
        Settings.OriginalInventory = true;   // the clip of the original signs is what this check reads
        var packs = PackSet.Shared(Settings.DataDir);
        var tags = new LiveNameTags(packs);
        AddChild(tags);
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var table = Ms2.Ui.GameTables.Shared(packs, Ms2Godot.GameOptions.StringLanguage).NametagSymbols;
        var player = new Ms2.Ui.NametagSymbols.Player(50, 10, 0, System.Array.Empty<uint>(), 0);
        var ids = new System.Collections.Generic.List<ushort>();
        for (int id = 1; id < 1000 && ids.Count < 2; id++)
            if (table.Get((ushort)id) is { } s && s.Condition != Ms2.Ui.NametagSymbols.Condition.Enchant
                && !string.IsNullOrEmpty(table.IconRanked((ushort)id, player)))
                ids.Add((ushort)id);
        Check(ids.Count == 2, $"symbols with an icon: {ids.Count}");
        var root = new Node3D { Name = "Pc" }; var model = new Node3D { Name = "Model" };
        AddChild(root); root.AddChild(model);
        var add = new FieldAddUser
        {
            ObjectId = 7,
            User = new UserBlock { CharacterId = 70, Name = "Pc", Level = 50, PrestigeLevel = 10 },
            Insignia = 0, InsigniaShown = false,
        };
        tags.AddPc(root, model, "Model", add, false);
        Check(tags.Count == 1, "no tag for the player");
        Check(tags.ShownSymbol(root) == 0, "a symbol shown before any was set");
        if (ids.Count == 2)
        {
            Check(tags.SetSymbol(root, ids[0], true) && tags.ShownSymbol(root) == ids[0], $"symbol {ids[0]} not shown: {tags.ShownSymbol(root)}");
            Check(tags.SetSymbol(root, ids[1], true) && tags.ShownSymbol(root) == ids[1], $"symbol {ids[1]} not shown: {tags.ShownSymbol(root)}");
            Check(tags.MarkCount(root) == 1, $"marks after a second symbol: {tags.MarkCount(root)}");
            Check(tags.SetSymbol(root, ids[1], false) && tags.ShownSymbol(root) == 0, "the hidden symbol still shown");
            Check(tags.MarkCount(root) == 1, $"setSymbol with no symbol only hides m_symbol, the mark stays: {tags.MarkCount(root)}");
            Check(tags.SetSymbol(root, ids[1], true) && tags.ShownSymbol(root) == ids[1] && tags.MarkCount(root) == 1, "the same symbol again");
        }
        // the player's level and adventure level changes set the symbol line again with them (PC::vfunc_131 / vfunc_140 refresh
        // the tag)
        if (ids.Count > 0) tags.SetSymbol(root, ids[0], true);
        Check(tags.SymbolLevels(root) == (50, 10), $"the line's levels before: {tags.SymbolLevels(root)}");
        Check(tags.SetLevels(root, 51, 12) && tags.SymbolLevels(root) == (51, 12), $"the line's levels after the level up: {tags.SymbolLevels(root)}, want (51, 12)");
        ushort levelId = 0, trophyId = 0;
        for (int id = 1; id < 1000; id++)
        {
            if (levelId == 0 && table.Get((ushort)id) is { Condition: Ms2.Ui.NametagSymbols.Condition.Level }) levelId = (ushort)id;
            if (trophyId == 0 && table.Get((ushort)id) is { Condition: Ms2.Ui.NametagSymbols.Condition.TrophyPoint }) trophyId = (ushort)id;
        }
        // GetIcon (@0x1406c6360): a level symbol shows level50..level90 by the level, a trophy symbol the step of the player's
        // proxy tally; without the proxy its bare icon has no class and setSymbol leaves the mark as it is
        Check(levelId != 0 && trophyId != 0, $"level symbol {levelId}, trophy symbol {trophyId}");
        if (levelId != 0)
        {
            tags.SetSymbol(root, levelId, true);
            Check(tags.ShownMark(root) == "nametag_mark_level50", $"the level 51 player's level symbol shows {tags.ShownMark(root)}");
            tags.SetLevels(root, 64, 12);
            Check(tags.ShownMark(root) == "nametag_mark_level60", $"the level 64 player's level symbol shows {tags.ShownMark(root)}");
            tags.SetLevels(root, 51, 12);
        }
        if (trophyId != 0)
        {
            var trophy = new System.Collections.Generic.Dictionary<int, int> { [7] = 2400 };
            tags.ProxyTrophy = id => trophy.TryGetValue(id, out var v) ? v : null;
            var bare = new Node3D { Name = "Bare" }; var bareModel = new Node3D { Name = "Model" };
            AddChild(bare); bare.AddChild(bareModel);
            tags.AddPc(bare, bareModel, "Model", new FieldAddUser
            {
                ObjectId = 11, User = new UserBlock { CharacterId = 110, Name = "Bare", Level = 50, PrestigeLevel = 10 },
                Insignia = (short)trophyId, InsigniaShown = true,
            }, false);
            Check(tags.ShownMark(bare) == null, $"a trophy symbol without a proxy shows {tags.ShownMark(bare)}");
            tags.SetSymbol(root, trophyId, true);
            Check(tags.ShownMark(root) == "nametag_mark_trophy2000", $"a tally of 2400 shows {tags.ShownMark(root)}");
            trophy[7] = 3000;
            tags.SetSymbol(root, ids.Count > 0 ? ids[0] : (ushort)0, true);
            tags.SetSymbol(root, trophyId, true);
            Check(tags.ShownMark(root) == "nametag_mark_trophy3000", $"a tally of 3000 shows {tags.ShownMark(root)}");
            tags.ProxyTrophy = null;
        }
        // an enchant symbol (uinametag.cpp:517-525): the best shown enchanted item gives the mark by its rarity (rank 4 excellent,
        // 5 legendary, 6 artifact) and its level as the text; without such an item the line hides
        ushort enchantId = 0;
        for (int id = 1; id < 1000 && enchantId == 0; id++)
            if (table.Get((ushort)id) is { Condition: Ms2.Ui.NametagSymbols.Condition.Enchant }) enchantId = (ushort)id;
        if (enchantId != 0)
        {
            System.Func<int, bool> shownItem = _ => true;
            tags.BestEnchant = (worn, sym) => sym.BestEnchant(worn, shownItem);
            var eRoot = new Node3D { Name = "Ench" }; var eModel = new Node3D { Name = "Model" };
            AddChild(eRoot); eRoot.AddChild(eModel);
            tags.AddPc(eRoot, eModel, "Model", new FieldAddUser
            {
                ObjectId = 12, User = new UserBlock { CharacterId = 120, Name = "Ench", Level = 50, PrestigeLevel = 10 },
                Insignia = (short)enchantId, InsigniaShown = false,
                Equips = { new EquipItem { Id = 1, Slot = (EquipSlot)1, Rarity = 5, Enchant = new ItemEnchant { Level = 12 } },
                           new EquipItem { Id = 2, Slot = (EquipSlot)2, Rarity = 6, Enchant = new ItemEnchant { Level = 9 } } },
            }, false);
            Check(tags.ShownMark(eRoot) == "nametag_mark_legendary", $"an enchant symbol with a +12 rarity 5 item shows {tags.ShownMark(eRoot)}");
            // PC::vfunc_127 / vfunc_128 -> FUN_141656710 -> FUN_141a60f00 (pc.cpp:1458): later equip/unequip updates the enchant mark
            Check(tags.SetGear(eRoot, new[] { new EquipItem { Id = 3, Slot = (EquipSlot)1, Rarity = 6, Enchant = new ItemEnchant { Level = 15 } } })
                && tags.ShownMark(eRoot) == "nametag_mark_artifact",
                $"SetGear to +15 rarity 6 shows {tags.ShownMark(eRoot)}");
            Check(tags.SetGear(eRoot, System.Array.Empty<EquipItem>()) && tags.ShownMark(eRoot) == null,
                $"SetGear to empty equips shows {tags.ShownMark(eRoot)}");
            Check(!tags.SetGear(new Node3D(), System.Array.Empty<EquipItem>()), "a root with no tag took gear");
            var bareEnchant = new Node3D { Name = "Plain" }; var bareEnchantModel = new Node3D { Name = "Model" };
            AddChild(bareEnchant); bareEnchant.AddChild(bareEnchantModel);
            tags.AddPc(bareEnchant, bareEnchantModel, "Model", new FieldAddUser
            {
                ObjectId = 13, User = new UserBlock { CharacterId = 130, Name = "Plain", Level = 50, PrestigeLevel = 10 },
                Insignia = (short)enchantId, InsigniaShown = true,
            }, false);
            Check(tags.ShownMark(bareEnchant) == null, $"an enchant symbol without an enchanted item shows {tags.ShownMark(bareEnchant)}");
            tags.BestEnchant = null;
        }
        // the Display Player Symbol option
        var status = GameOptions.Current?.StatusOption;
        Check(status != null, "no option store");
        if (status != null && ids.Count == 2)
        {
            bool was = status.DisplayPlayerSymbol;
            tags.SetSymbol(root, ids[0], true);
            status.DisplayPlayerSymbol = false;
            tags.RefreshSymbols();
            Check(tags.ShownSymbol(root) == 0, $"the option off still shows symbol {tags.ShownSymbol(root)}");
            status.DisplayPlayerSymbol = true;
            tags.RefreshSymbols();
            Check(tags.ShownSymbol(root) == ids[0], $"the option on again shows {tags.ShownSymbol(root)}, want {ids[0]}");
            status.DisplayPlayerSymbol = was;
            tags.RefreshSymbols();
        }
        // the field's property 5 and the PvP mode 3 team symbols come before the insignia, without its shown flag
        // (FUN_141a5ff60, uinametag.cpp:480-511); property 5 applied sets every player's line again (FUN_141bcabf0)
        (string, string)? field = null;
        tags.FieldSymbol = () => field;
        var red = new Node3D { Name = "Red" }; var redModel = new Node3D { Name = "Model" };
        AddChild(red); red.AddChild(redModel);
        tags.AddPc(red, redModel, "Model", new FieldAddUser
        {
            ObjectId = 8, User = new UserBlock { CharacterId = 80, Name = "Red", Level = 50, PrestigeLevel = 10 },
            Insignia = (short)(ids.Count > 0 ? ids[0] : 0), InsigniaShown = false, Team = 1, PvpPoint = 0xc9, PvpMode = 3,
        }, false);
        var blue = new Node3D { Name = "Blue" }; var blueModel = new Node3D { Name = "Model" };
        AddChild(blue); blue.AddChild(blueModel);
        tags.AddPc(blue, blueModel, "Model", new FieldAddUser
        {
            ObjectId = 9, User = new UserBlock { CharacterId = 90, Name = "Blue", Level = 50, PrestigeLevel = 10 },
            Insignia = 0, InsigniaShown = false, Team = 2, PvpPoint = 0xca, PvpMode = 3,
        }, false);
        var other = new Node3D { Name = "Other" }; var otherModel = new Node3D { Name = "Model" };
        AddChild(other); other.AddChild(otherModel);
        tags.AddPc(other, otherModel, "Model", new FieldAddUser
        {
            ObjectId = 10, User = new UserBlock { CharacterId = 100, Name = "Other", Level = 50, PrestigeLevel = 10 },
            Insignia = 0, InsigniaShown = false, Team = 1, PvpPoint = 0xc9, PvpMode = 2,
        }, false);
        Check(tags.ShownMark(red) == "nametag_mark_red_team", $"the mode 3 point 0xc9 player shows {tags.ShownMark(red)}");
        Check(tags.ShownMark(blue) == "nametag_mark_blue_team", $"the mode 3 point 0xca player shows {tags.ShownMark(blue)}");
        Check(tags.ShownMark(other) == null, $"a mode 2 player shows {tags.ShownMark(other)}");
        Check(tags.ShownSymbol(red) == 0, $"a team symbol counted as the insignia {tags.ShownSymbol(red)}");
        field = ("blue_team", "red_team");
        Check(tags.ShownMark(red) == "nametag_mark_red_team", "the line changed before the property applied");
        tags.RefreshFieldSymbols();
        Check(tags.ShownMark(red) == "nametag_mark_blue_team", $"team 1 with property 5 shows {tags.ShownMark(red)}, want its first name");
        Check(tags.ShownMark(blue) == "nametag_mark_red_team", $"team 2 with property 5 shows {tags.ShownMark(blue)}, want its second name");
        Check(tags.ShownMark(other) == "nametag_mark_blue_team", $"team 1 outside the PvP with property 5 shows {tags.ShownMark(other)}");
        if (ids.Count > 0) Check(tags.ShownSymbol(root) == ids[0], $"the team 0 player's insignia changed: {tags.ShownSymbol(root)}");
        Check(NameTagSymbolLine.FieldOrTeam(("a", "b"), 0, 0xc9, 3) == "red_team", "team 0 with property 5 skips to the PvP team");
        Check(NameTagSymbolLine.FieldOrTeam(null, 1, 0xcb, 3) == null, "a mode 3 point other than 0xc9/0xca has a team symbol");
        field = null;
        tags.RefreshFieldSymbols();
        // the own tag (the MyPC's UINameTag entity) takes the same line
        var own = new PlayerNameTag(new UiAssets(packs), Ms2.Ui.FeatureElements.Constants(packs), "Me", new Vector2(1280, 720));
        AddChild(own);
        own.SetSymbol(0, false, 50, 10, NameTagSymbolLine.FieldOrTeam(("blue_team", "red_team"), 2, 0, 0));
        Check(own.ShownMark == "nametag_mark_red_team", $"the own tag of team 2 with property 5 shows {own.ShownMark}");
        own.SetSymbol(0, false, 50, 10, null);
        Check(own.ShownMark == null, $"the own tag without a team symbol or insignia shows {own.ShownMark}");
        // steady-state SetSymbol (stat ticks) allocates 0 bytes for both non-enchant and enchant insignias
        if (enchantId != 0)
        {
            own.SetSymbol(enchantId, false, 50, 10, null, null, (12, 5));
            Check(own.ShownMark == "nametag_mark_legendary", $"own tag enchant symbol shows {own.ShownMark}");
            long ownBytes = long.MaxValue;
            for (int w = 0; w < 5 && ownBytes > 0; w++)
            {
                long b0 = System.GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++) own.SetSymbol(enchantId, false, 50, 10, null, null, (12, 5));
                ownBytes = System.Math.Min(ownBytes, System.GC.GetAllocatedBytesForCurrentThread() - b0);
            }
            Check(ownBytes == 0, $"steady-state own.SetSymbol allocated {ownBytes} B");
        }
        Check(tags.ShownMark(red) == "nametag_mark_red_team" && tags.ShownMark(other) == null, "without property 5 the PvP team again");
        Check(!tags.SetSymbol(new Node3D(), 1, true), "a root with no tag was changed");
        Check(!tags.SetLevels(new Node3D(), 1, 1), "a root with no tag took a level");
        GD.Print($"name tag symbol: symbols {string.Join(",", ids)}, level symbol {levelId}, trophy symbol {trophyId}");
        GD.Print($"name tag symbol: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
