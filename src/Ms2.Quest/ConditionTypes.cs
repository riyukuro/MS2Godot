namespace Ms2.Quest;

/// <summary>
/// The condition type names the client knows (RegisterConditionTypes, conditionutil.cpp @0x14029f3f0: AddCondition /
/// AddTargetCondition) by their ids. ConditionTypeFromName (@0x14029f210) looks a name up in any case
/// (CStringElementTraitsI); an unknown name is 0 and CConditionCommonData::Load drops the condition.
/// </summary>
public static class ConditionTypes
{
    static readonly Dictionary<string, int> byName = new(System.StringComparer.OrdinalIgnoreCase)
    {
        ["level"] = 41, ["playtime"] = 65, ["job"] = 70, ["interior_level"] = 164, ["item_gear_score"] = 9,
        ["mastery_grade"] = 248, ["set_mastery_grade"] = 249, ["exp"] = 43, ["exp_rate"] = 44, ["quest"] = 48,
        ["trophy_point"] = 95, ["guild_join_req"] = 134, ["guild_join"] = 133, ["club_join"] = 261,
        ["quest_revise_achieve"] = 49, ["empty"] = 1, ["npc"] = 12, ["npc_lasthit"] = 15, ["npc_lasthit_buff"] = 16,
        ["npc_lasthit_time"] = 17, ["npc_no_damage"] = 13, ["npc_timeattack"] = 14, ["npc_race"] = 19,
        ["spawner"] = 18, ["npc_field_boss"] = 21, ["npc_field_elite"] = 22, ["npc_dungeon_boss"] = 23,
        ["npc_event_tag"] = 25, ["dialogue"] = 26, ["talk_in"] = 27, ["interact_npc"] = 28, ["interact_object"] = 29,
        ["interact_object_rep"] = 30, ["breakable_object"] = 31, ["map"] = 37, ["explore"] = 38, ["continent"] = 39,
        ["explore_continent"] = 40, ["item_pickup"] = 2, ["item_exist"] = 3, ["item_inven"] = 4, ["item_break"] = 5,
        ["item_add"] = 6, ["item_destroy"] = 7, ["item_collect"] = 8, ["item_collect_revise"] = 10,
        ["item_collect_script_function"] = 11, ["donation_item"] = 281, ["donation_type"] = 282, ["run"] = 140,
        ["swim"] = 141, ["climb"] = 142, ["glide"] = 143, ["riding"] = 144, ["crawl"] = 145, ["fall"] = 146,
        ["holdtime"] = 147, ["ropetime"] = 148, ["laddertime"] = 149, ["emotiontime"] = 150, ["swimtime"] = 151,
        ["playinstrument_time"] = 152, ["play_ensenble_time"] = 153, ["level_up"] = 42, ["quest_clear"] = 47,
        ["repeat_quest_clear"] = 64, ["quest_clear_by_chapter"] = 50, ["quest_daily"] = 51, ["quest_guide"] = 52,
        ["quest_field"] = 58, ["quest_field_first_clear"] = 59, ["quest_alliance"] = 60,
        ["quest_alliance_by_grade"] = 61, ["mission_attack_system"] = 62, ["skyfortress_system"] = 63,
        ["field_mission"] = 54, ["stay_map"] = 66, ["survive_map"] = 67, ["job_change"] = 71, ["subjob_change"] = 72,
        ["meso"] = 74, ["meso_donation"] = 73, ["skill"] = 85, ["taxifind"] = 89, ["taxiuse"] = 90, ["taxifee"] = 91,
        ["best_taxi_use"] = 92, ["best_taxi_fee"] = 93, ["hero_achieve_grade"] = 96, ["hero_achieve"] = 94,
        ["revise_achieve_single_grade"] = 97, ["revise_achieve_multi_grade"] = 98, ["revival"] = 99,
        ["hit_tombstone"] = 100, ["limited_bundle_buy"] = 111, ["shop_buy"] = 101, ["shop_sell"] = 104,
        ["pvp_win"] = 112, ["pvp_kill"] = 113, ["pvp_die"] = 114, ["guildpvp_win"] = 115, ["guildpvp_die"] = 117,
        ["guildpvp_kill"] = 116, ["shadow_world_kill"] = 121, ["shadow_world_die"] = 122, ["enchant_result"] = 123,
        ["beauty_add"] = 124, ["beauty_change"] = 125, ["beauty_change_color"] = 126, ["beauty_random"] = 127,
        ["beauty_style_add"] = 128, ["beauty_style_apply"] = 129, ["trigger"] = 130, ["minigame_clear"] = 131,
        ["useropen_minigame_clear"] = 132, ["emotion"] = 154, ["couple_dance_event"] = 155, ["item_move"] = 156,
        ["buy_house"] = 157, ["buy_cube"] = 167, ["create_blueprint"] = 168, ["send_mail"] = 169,
        ["resolve_panelty"] = 170, ["equip_exist"] = 173, ["change_equip"] = 171, ["change_ugc_equip"] = 172,
        ["change_profile"] = 174, ["fall_survive"] = 181, ["fall_die"] = 182, ["fall_damage"] = 183,
        ["attendance"] = 184, ["dungeon_key_use"] = 185, ["dungeon_reward"] = 186, ["dungeon_reward_group"] = 187,
        ["dungeon_random_bonus"] = 188, ["dungeon_help_beginner"] = 189, ["dungeon_help_beginner_helper"] = 190,
        ["dungeon_help_beginner_helpee"] = 191, ["dungeon_rank"] = 194, ["dungeon_rank_clear"] = 193,
        ["dungeon_rank_clear_group"] = 192, ["dungeon_clear"] = 195, ["dungeon_clear_group"] = 196,
        ["dungeon_first_clear"] = 197, ["dungeon_round_clear"] = 198, ["extend_house"] = 158, ["install_item"] = 159,
        ["uninstall_item"] = 160, ["vibrate_object"] = 32, ["buff"] = 88, ["skill_die"] = 86,
        ["skill_damage_npc"] = 87, ["banner"] = 175, ["controller"] = 33, ["controller_mine"] = 34,
        ["controller_other"] = 35, ["splash_plant"] = 36, ["killcount"] = 20, ["maid_get_item"] = 199,
        ["maid_salary"] = 200, ["maid_jackpot"] = 201, ["maid_affinity"] = 202, ["maid_profile"] = 203,
        ["jump"] = 204, ["stay_cube"] = 68, ["survive_cube"] = 69, ["npc_assist_bonus"] = 24,
        ["get_karma_token"] = 75, ["get_honor_token"] = 76, ["get_lu_token"] = 77, ["get_habi_token"] = 78,
        ["get_reverse_coin"] = 80, ["get_mentor_token"] = 81, ["get_mentee_token"] = 82, ["get_star_point"] = 83,
        ["use_merat"] = 84, ["shop_buy_karma_token"] = 102, ["shop_buy_honor_token"] = 103,
        ["shop_buy_lu_token"] = 105, ["shop_buy_habi_token"] = 106, ["shop_buy_reverse_coin"] = 107,
        ["shop_buy_mentro_token"] = 108, ["shop_buy_mentee_token"] = 109, ["shop_buy_star_point"] = 110,
        ["guild_championship"] = 135, ["pvp_win_score"] = 118, ["pvp_win_time"] = 119, ["commend_home"] = 176,
        ["pvp_participation"] = 120, ["fish"] = 205, ["fish_success_bait"] = 206, ["fish_fail"] = 207,
        ["fish_big"] = 208, ["fish_goldmedal"] = 210, ["fish_collect"] = 209, ["music_play_score"] = 212,
        ["music_play_score_by_name"] = 213, ["music_play_score_time"] = 214, ["music_play_ensemble"] = 217,
        ["music_play_ensemble_in"] = 218, ["openStoryBook"] = 221, ["openItemBox"] = 220, ["festival_event"] = 222,
        ["install_billboard"] = 223, ["auto_fishing"] = 211, ["smart_push"] = 224, ["item_remake_option"] = 225,
        ["pet_remake_option"] = 227, ["pet_remake_option_record"] = 228, ["pvp_win_with_buff"] = 229,
        ["pvp_win_with_grade"] = 230, ["pvp_win_perfect"] = 231, ["guild_exp"] = 136, ["guild_attendance"] = 138,
        ["guild_donate"] = 139, ["gemstone_upgrade"] = 232, ["gemstone_upgrade_try"] = 235, ["gemstone_puton"] = 236,
        ["gemstone_putoff"] = 237, ["socket_unlock"] = 242, ["socket_unlock_fail"] = 244, ["socket_unlock_try"] = 245,
        ["home_doctor"] = 177, ["home_bank"] = 178, ["home_goto"] = 179, ["item_design"] = 180,
        ["fisher_grade"] = 251, ["music_play_grade"] = 250, ["mastery_harvest"] = 252, ["mastery_harvest_try"] = 253,
        ["mastery_manufacturing"] = 256, ["mastery_farming"] = 257, ["mastery_farming_try"] = 258,
        ["mastery_gathering"] = 259, ["mastery_gathering_try"] = 260, ["mastery_harvest_otherhouse"] = 254,
        ["mastery_harvest_guildhouse"] = 255, ["rotate_cube"] = 161, ["quest_accept"] = 53, ["interior_exp"] = 162,
        ["interior_exp_offset"] = 163, ["interior_point"] = 165, ["enter_otherhouse"] = 166, ["guild_trophy"] = 137,
        ["skin_gemstone_puton"] = 238, ["skin_gemstone_putoff"] = 239, ["equip_gemstone_puton"] = 240,
        ["equip_gemstone_putoff"] = 241, ["guild_trigger"] = 264, ["pet_collect"] = 265, ["pet_first_collect"] = 266,
        ["pet_enchant"] = 267, ["pet_enchant_exp"] = 268, ["pet_taming"] = 269, ["pet_catch_id"] = 272,
        ["pet_catch_grade"] = 271, ["pet_catch_category"] = 270, ["pet_evolution_point_by_rank"] = 273,
        ["pet_evolution_by_rank"] = 274, ["buddy_request"] = 262, ["chat"] = 263, ["socket_unlock_success"] = 243,
        ["music_play_instrument_time"] = 215, ["music_play_instrument_mastery"] = 216,
        ["music_concert_cheer_up"] = 219, ["item_remake_option_record"] = 226, ["gemstone_upgrade_success"] = 233,
        ["gemstone_upgrade_fail"] = 234, ["character_ability_learn"] = 246, ["character_ability_reset"] = 247,
        ["game_helper_service"] = 275, ["item_merge_success"] = 280, ["mission_point"] = 55, ["fame_point"] = 56,
        ["fame_grade"] = 57, ["idip_app_attendance"] = 276, ["idip_live_broadcast"] = 277,
        ["idip_adventure_bar"] = 278, ["vipgm"] = 279, ["play_rps"] = 283, ["play_rps_win"] = 284,
        ["play_rps_lose"] = 285, ["play_rps_draw"] = 286, ["user_find"] = 287, ["survival_enter"] = 288,
        ["survival_kill"] = 289, ["survival_kill_outside"] = 290, ["survival_kill_use_skill"] = 291,
        ["survival_double_kill"] = 294, ["survival_win_without_interact"] = 295,
        ["survival_win_without_npckill"] = 296, ["survival_win_use_one_skill"] = 297,
        ["survival_total_kill_use_skill"] = 292, ["survival_total_kill_use_single_skill"] = 293,
        ["survival_rank_with_kill"] = 298, ["survival_breakable_object"] = 299, ["survival_npc_kill"] = 300,
        ["survival_item_get"] = 301, ["survival_buy_gold_pass"] = 302, ["adventure_level"] = 45,
        ["adventure_level_up"] = 46, ["worldchampion_hit"] = 303, ["worldchampion_damage"] = 304,
        ["worldchampion_reward"] = 305, ["nurturing_play"] = 306, ["nurturing_eat"] = 307, ["nurturing_growth"] = 308,
        ["lapenshard_upgrade_try"] = 309, ["lapenshard_upgrade_fail"] = 310, ["lapenshard_upgrade_success"] = 311,
        ["lapenshard_upgrade_result"] = 312, ["wedding_propose"] = 313, ["wedding_propose_decline"] = 314,
        ["wedding_propose_declined"] = 315, ["wedding_hall_reserve"] = 316, ["wedding_hall_change"] = 317,
        ["wedding_hall_cancel"] = 318, ["wedding_guest"] = 319, ["wedding_divorce"] = 320, ["wedding_complete"] = 321,
        ["unlimited_enchant"] = 322,
    };

    /// <summary>ConditionTypeFromName: the id of a type name, 0 when the client does not know it.</summary>
    public static int FromName(string name) => name != null && byName.TryGetValue(name, out int id) ? id : 0;

    /// <summary>
    /// ConditionKindOfType (@0x14029f2b0, conditionutil.cpp:469) is 1: the npc kinds RegisterConditionTypes (:505) gives npc
    /// 0xc, npc_no_damage 0xd, npc_timeattack 0xe, spawner 0x12, npc_race 0x13, npc_field_boss 0x15, npc_field_elite 0x16,
    /// npc_dungeon_boss 0x17 and npc_event_tag 0x19.
    /// </summary>
    public static bool IsNpcKind(int type) => type is 0xc or 0xd or 0xe or 0x12 or 0x13 or 0x15 or 0x16 or 0x17 or 0x19;
}
