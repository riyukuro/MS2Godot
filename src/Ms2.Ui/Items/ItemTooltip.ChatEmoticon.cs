using System.Text;
using Ms2.Formats.World;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Items;

public sealed partial class ItemTooltip
{
    /// <summary>
    /// ASTooltip::FUN_1409daff0 (@0x1409daff0, astooltip.cpp:3777-3810): statDescription text for a ChatEmoticonAdd
    /// sticker pack item. Counts all emoticons across the comma-separated group IDs in <c>function.xml</c> "id",
    /// formats <c>s_tooltip_chat_emoticon_description</c> with that count plus a newline, then appends either
    /// <c>s_tooltip_chat_emoticon_description_enddate</c> (when "endDate" is present; invalid date returns "") or
    /// <c>s_tooltip_chat_emoticon_description_duration</c> (when "durationSec" is present, via
    /// <see cref="BuffTooltip.FormatTimeSpan(GameTables, long, bool, bool, bool, bool)"/>).
    /// </summary>
    internal string ChatEmoticonStatText(ItemData d)
    {
        if (d == null) return "";
        var groups = ParseGroupIds(d);
        int count = 0;
        var table = Tables.ChatEmoticonData;
        for (int i = 0; i < groups.Count; i++)
            count += table.GetEmoticonsByGroup(groups[i]).Count;
        string text = CommonF("s_tooltip_chat_emoticon_description", count) + "\n";
        if (d.HasFunctionXmlKey("endDate"))
        {
            if (InventoryController.ParseDate(d.FunctionXmlString("endDate")) is not { } end)
                return "";
            text += CommonF("s_tooltip_chat_emoticon_description_enddate", end.Year, end.Month, end.Day, end.Hour, end.Minute);
        }
        else if (d.HasFunctionXmlKey("durationSec"))
        {
            long seconds = long.TryParse(d.FunctionXmlString("durationSec").Trim(), out long v) ? v : 0;
            string duration = BuffTooltip.FormatTimeSpan(Tables, seconds, true, true, true, true);
            text += CommonF("s_tooltip_chat_emoticon_description_duration", duration);
        }
        return text;
    }

    /// <summary>
    /// ASTooltip::FUN_1409daa30 (@0x1409daa30, astooltip.cpp:3730-3774): extraComment image grid for a ChatEmoticonAdd
    /// sticker pack item. Collects all emoticons across the group IDs in <c>function.xml</c> "id", formats each
    /// <c>img://icon:{imagePath}</c> with <c>s_tooltip_chat_emoticon_extra_comment_image_tag</c>, inserts
    /// <c>s_tooltip_chat_emoticon_extra_comment_image_gap</c> between entries or <c>\n</c> after every 4th entry,
    /// and sets <c>extraCommentAlign = "center"</c>.
    /// </summary>
    internal string ChatEmoticonExtraComment(ItemData d)
    {
        if (d == null || d.FunctionName != "ChatEmoticonAdd") return "";
        var groups = ParseGroupIds(d);
        var table = Tables.ChatEmoticonData;
        const int perRow = 4;
        string gap = Common("s_tooltip_chat_emoticon_extra_comment_image_gap");
        int count = 0;
        var sb = new StringBuilder();
        for (int i = 0; i < groups.Count; i++)
        {
            var list = table.GetEmoticonsByGroup(groups[i]);
            for (int j = 0; j < list.Count; j++)
            {
                var emoticon = list[j];
                if (emoticon == null) continue;
                string icon = "img://icon:" + emoticon.ImagePath;
                sb.Append(CommonF("s_tooltip_chat_emoticon_extra_comment_image_tag", icon));
                count++;
                sb.Append(count % perRow != 0 ? gap : "\n");
            }
        }
        Data["extraCommentAlign"] = "center";
        return sb.ToString();
    }

    static List<uint> ParseGroupIds(ItemData d)
    {
        var result = new List<uint>();
        string raw = d.FunctionXmlString("id");
        if (string.IsNullOrEmpty(raw)) return result;
        foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            result.Add(unchecked((uint)ReservedWords.Atoi(token)));
        return result;
    }
}
