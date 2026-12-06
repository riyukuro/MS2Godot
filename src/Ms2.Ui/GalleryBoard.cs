using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui;

/// <summary>
/// What UIGalleryEventDialog (0x4f59, client/ms2/uigalleryeventdialog.cpp) reads outside its movie: the held gallery event (CGameRule::GetGallery),
/// the character's quest records of its cards and the attend table values of the event (list 0, DAT_143ab2fc0, under the event id): 0x640 how many
/// cards were opened, 0x641 whether the board reward was received. The three requests keep the client's guards (SendEventRewardMode7 @0x140c184c0,
/// Mode8 @0x140c18610, Mode9 @0x140c18760).
/// STILL-OPEN: the card item preview (OnPreviewItem, ItemPreviewMgr::OpenPreview of the hud) is not in the game.
/// </summary>
public sealed class GalleryBoard
{
    /// <summary>The attend table value types: the opened card count and the received board reward flag; the list they are in.</summary>
    public const int OpenedType = 1600, ReceivedType = 1601, ValueList = 0;

    /// <summary>CGameRule::GetGallery.</summary>
    public Func<GalleryEvent> Event = () => null;
    public GameEventUserValues Values;
    /// <summary>CQuestManager's record of a quest, null when the character has none.</summary>
    public Func<int, Ms2.Quest.QuestRecord> Quest = _ => null;
    public Action<IOutPacket> Send = _ => { };

    /// <summary>UpdateOpenCount (@0x140c18330): the value 1600 of the event.</summary>
    public int OpenedCount(GalleryEvent e) => Values?.GetInt(ValueList, OpenedType, e.Id) ?? 0;

    /// <summary>The value 1601 of the event: the board reward was received.</summary>
    public bool Received(GalleryEvent e) => (Values?.GetInt(ValueList, ReceivedType, e.Id) ?? 0) != 0;

    bool IsRewarded(int quest) => Quest(quest) is { IsRewarded: true };

    /// <summary>FUN_140c187e0 (@0x140c187e0): 0 once the board reward was received, else whether every card's quest is rewarded.</summary>
    public bool AllRewarded()
    {
        if (Event() is not { } e || Received(e)) return false;
        foreach (int card in e.Cards)
            if (!IsRewarded(card)) return false;
        return true;
    }

    /// <summary>GetCard: the card quest of an index, null out of range.</summary>
    int? CardAt(GalleryEvent e, int index) => index >= 0 && index < e.Cards.Count ? e.Cards[index] : null;

    /// <summary>GetCardState (@0x140c18ab0): 1 the card's quest is active, 2 rewarded, else 0.</summary>
    public int CardState(int index)
    {
        if (Event() is not { } e || CardAt(e, index) is not { } card) return 0;
        var q = Quest(card);
        return q is { IsActive: true } ? 1 : q is { IsRewarded: true } ? 2 : 0;
    }

    /// <summary>GetQuestState (@0x140c18c60): 2 rewarded, 1 when the quest can be completed (a record that is not expired, active and complete,
    /// FUN_140746ba0 returning 0), else 0.</summary>
    public int QuestState(int index)
    {
        if (Event() is not { } e || CardAt(e, index) is not { } card) return 0;
        var q = Quest(card);
        if (q is { IsRewarded: true }) return 2;
        return q is { Expired: false, IsActive: true, Complete: true } ? 1 : 0;
    }

    /// <summary>GetCompletedCardCount (@0x140c17560), the game menu's count: the cards whose quest has every condition met.</summary>
    public int CompletedCardCount()
    {
        if (Event() is not { } e) return 0;
        int n = 0;
        foreach (int card in e.Cards)
            if (Quest(card) is { Complete: true }) n++;
        return n;
    }

    /// <summary>CheckEventContext (@0x140c18f10): false without an event; the caller shows the s_galleryevent_invalid_event notice.</summary>
    public bool HasEvent => Event() != null;

    /// <summary>The onCardOpen check (vfunc_28 @0x140c16be0): the limit of opened cards is reached (the box s_galleryevent_cannot_open_card).</summary>
    public bool LimitReached() => Event() is { } e && OpenedCount(e) >= e.OpenLimit;

    /// <summary>SendEventRewardMode7: a card of the event.</summary>
    public bool SendCardOpen(int index)
    {
        if (Event() is not { } e || CardAt(e, index) == null) return false;
        Send(new GalleryCardOpenRequest((byte)index));
        return true;
    }

    /// <summary>SendEventRewardMode8: a card of the event.</summary>
    public bool SendQuestReward(int index)
    {
        if (Event() is not { } e || CardAt(e, index) == null) return false;
        Send(new GalleryQuestRewardRequest((byte)index));
        return true;
    }

    /// <summary>SendEventRewardMode9: only once the board reward can be received (<see cref="AllRewarded"/>).</summary>
    public bool SendBoardReward()
    {
        if (Event() == null || !AllRewarded()) return false;
        Send(new GalleryBoardRewardRequest());
        return true;
    }
}
