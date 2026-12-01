using Ms2.Formats.World;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// ShowEnterLimitMessage(room id, reason) (@0x1412b9870, uidungeonroomdialog.cpp:2226): the system notice the dungeon enter answer
/// (FieldEntrance result 2) shows. A room the table lacks gets common string 0x99a whatever the reason; then reason 12 is the level
/// limit (0x99b with the room's limit), 13 the achievement (0x99c with the limit achievement's name, FUN_14093b970), 14 to 16 and 18
/// plain keyed strings, 17 the limit effects' names as "[name] " each in s_field_limit_additionalEffect. Any other reason shows nothing.
/// </summary>
public static class EnterLimitNotice
{
    /// <summary>The notice text; "" when the client shows none for the reason.</summary>
    /// <param name="room">DungeonRoomTable::GetRoom(room id), null when the table has no such row.</param>
    /// <param name="common">GetStringCommon(id).</param>
    /// <param name="commonByKey">GetStringByKey(key).</param>
    /// <param name="achieveName">FUN_14093b970(achievement id): the achievement's name (empty where no trophy texts are read).</param>
    /// <param name="effectName">FUN_141812290(effect id, 1, "name"): the additional effect's level 1 name.</param>
    public static string Text(int reason, DungeonRoomData room, Func<int, string> common, Func<string, string> commonByKey,
                              Func<int, string> achieveName = null, Func<uint, string> effectName = null)
    {
        if (room == null) return common(0x99a);
        switch (reason)
        {
            case 12: return ClientFormat.Format(common(0x99b), room.LimitPlayerLevel);
            case 13: return ClientFormat.Format(common(0x99c), achieveName?.Invoke(room.LimitAchieveId) ?? "");
            case 14: return commonByKey("s_field_limit_disable_vip");
            case 15: return commonByKey("s_field_limit_gearScore");
            case 16: return commonByKey("s_field_limit_clear_dungeon");
            case 17:
            {
                var names = new System.Text.StringBuilder();
                if (room.LimitAdditionalEffects != null)
                    foreach (uint id in room.LimitAdditionalEffects) names.Append('[').Append(effectName?.Invoke(id) ?? "").Append("] ");
                return ClientFormat.Format(commonByKey("s_field_limit_additionalEffect"), names.ToString());
            }
            case 18: return commonByKey("s_dungeon_enter_limit_recommend_weapon");
            default: return "";
        }
    }
}
