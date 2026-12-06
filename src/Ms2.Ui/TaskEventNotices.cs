using System;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The reward notify lines of a TaskEvent packet (CSceneStateGame::FUN_141736240 @0x141736240, scenestategame.cpp:9280): type 0 lists each
/// item through FUN_141abf6e0 (<see cref="IAchieveToasts.ShowItemReward"/>); types 1-4 name an NPC portrait and a string key and list each
/// item as an icon notice (FUN_141ac1580, effect 1) of that key formatted with the item's name; a notice flag adds one more icon notice of
/// the bare key and a system notice of it. Type 4 takes the portrait and key from the running snowman event's title; without that event
/// the lines still show, with an empty key and portrait. STILL-OPEN: the extra icon notice of an id other than 0 (the client formats a string it has not yet built: the
/// shadowed local key, scenestategame.cpp:9330) is not shown.
/// </summary>
public static class TaskEventNotices
{
    public const string GoldusImage = "./Data/Resource/Image/Portrait/Npc/11000252_Goldus_P.png";
    public const string StefanImage = "./Data/Resource/Image/Portrait/Npc/11000765_Musician4_P.png";
    public const string PescaImage = "./Data/Resource/Image/Portrait/Npc/11000781_ToolMan1_P.png";

    /// <summary>The portrait and key of a promotion type; null for a type that has none (0, or a snowman event that is not running).</summary>
    public static (string Image, string Key)? Promotion(byte type, string snowmanTitle) => type switch
    {
        TaskEventMessage.Goldus => (GoldusImage, "s_goldus_promotion_reward"),
        TaskEventMessage.Stefan => (StefanImage, "s_stefan_promotion_reward"),
        TaskEventMessage.Pesca => (PescaImage, "s_pesca_promotion_reward"),
        TaskEventMessage.Snowman when snowmanTitle != null =>
            ($"./Data/Resource/Image/ETC/snow_{snowmanTitle}.png", $"s_snowman_{snowmanTitle}_promotion_reward"),
        _ => null,
    };

    /// <summary>Shows the lines (the item toast is passed the amount where the reactor passes the grade, as the client does).
    /// <paramref name="common"/> is the common string by key, <paramref name="itemName"/> the item's name. <paramref name="toasts"/> null is no reward notify on screen (nothing happens);
    /// <paramref name="snowmanTitle"/> is the running snowman event's title or null.</summary>
    public static void Show(TaskEventMessage m, string snowmanTitle, IAchieveToasts toasts, Func<string, string> common, Func<int, string> itemName, Action<string> systemNotice)
    {
        if (toasts == null) return;
        var promo = Promotion(m.Type, snowmanTitle);
        foreach (var it in m.Items)
        {
            if (m.Type != 0)
            {
                // Type 0 is the plain list; every other type is the key formatted with the item's name (a missing portrait, the snowman case without its event, is an empty path and key).
                toasts.ShowIconNotice(promo?.Image ?? "", Ms2.Quest.ClientFormat.Format(common(promo?.Key ?? "") ?? "", itemName(it.ItemId)), 1);
            }
            else toasts.ShowItemReward(it.ItemId, it.Amount);
        }
        if (m.Notice)
        {
            string text = common(promo?.Key ?? "") ?? "";
            toasts.ShowIconNotice(promo?.Image ?? "", text, 1);
            systemNotice?.Invoke(text);
        }
    }
}
