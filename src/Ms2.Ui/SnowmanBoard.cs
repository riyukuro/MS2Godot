using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui;

/// <summary>
/// What UISnowmanEventDialog (0x4f5d, client/ms2/uisnowmaneventdialog.cpp) reads outside its movie: the held snowman event (CGameRule::GetSnowman)
/// and the character's attend table values of it (list 0, DAT_143ab2fc0, under the context's event id): the comma separated counts per snowman,
/// 0x6a4 snowflakes, 0x6a5 daily completes, 0x6a6 accumulated completes, and 0x6a7 the indexes whose accumulated reward was received. The two
/// requests keep the client's guards (SendEventRewardMode12 @0x140e95be0, Mode13 @0x140e95d90).
/// </summary>
public sealed class SnowmanBoard
{
    /// <summary>The user value types and the list they are in.</summary>
    public const int SnowflakeType = 0x6a4, DailyType = 0x6a5, AccumType = 0x6a6, ReceivedType = 0x6a7, ValueList = 0;

    /// <summary>CGameRule::GetSnowman.</summary>
    public Func<SnowmanEvent> Event = () => null;
    public GameEventUserValues Values;
    public Func<long> ServerNow = () => 0;
    public Action<IOutPacket> Send = _ => { };

    /// <summary>ParseIntArray: a comma separated list read with atoi (an empty part is 0).</summary>
    public static List<int> ParseIntArray(string s)
    {
        var list = new List<int>();
        if (string.IsNullOrEmpty(s)) return list;
        foreach (var part in s.Split(',')) list.Add(ReservedWords.Atoi(part));
        return list;
    }

    List<int> Ints(int type) =>
        Event() is { } e && Values != null ? ParseIntArray(Values.GetString(ValueList, type, e.EventId)) : new List<int>();

    int At(int type, int index) { var l = Ints(type); return index >= 0 && index < l.Count ? l[index] : 0; }

    /// <summary>GetCurSnowflakeCount, GetCurDailyCompleteCount, GetCurAccumCompleteCount: the snowman's count, 0 out of range or without an event.</summary>
    public int CurSnowflake(int index) => At(SnowflakeType, index);
    public int CurDaily(int index) => At(DailyType, index);
    public int CurAccum(int index) => At(AccumType, index);

    /// <summary>IsAccumRewardReceived: the index is in the list of the value 0x6a7.</summary>
    public bool AccumReceived(int index) => Ints(ReceivedType).Contains(index);

    /// <summary>OnDailyCompleteReward (@0x140e94cb0) to SendEventRewardMode12: sent for an index of the running event.</summary>
    public bool SendDaily(int index)
    {
        if (Event() is not { } e || index < 0 || index >= e.Snowmen.Count) return false;
        Send(new SnowmanDailyRewardRequest((byte)index));
        return true;
    }

    /// <summary>OnAccumCompleteReward to SendEventRewardMode13.</summary>
    public bool SendAccum(int index)
    {
        if (Event() is not { } e || index < 0 || index >= e.Snowmen.Count) return false;
        Send(new SnowmanAccumRewardRequest((byte)index));
        return true;
    }
}
