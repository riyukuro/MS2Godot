using System.Xml;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// The rock paper scissors event's game data (RpsGameData, gameeventcontext.cpp): the play's action names (the emotions of
/// rock, paper and scissors) and chat lines, and for each result (0 draw, 1 win, 2 lose, GetResultName @0x140223380) its
/// actions and chat lines. The lines are string keys (GetStringByKey).
/// </summary>
public sealed class RpsGameData
{
    public const int Draw = 0, Win = 1, Lose = 2;
    static readonly string[] ResultNames = { "draw", "win", "lose" };

    /// <summary>m_play.m_actionNames: the rock, paper and scissors emotions.</summary>
    public readonly string[] ActionNames = { "", "", "" };
    /// <summary>m_play.m_messages.</summary>
    public readonly List<string> PlayMessages = new();
    /// <summary>m_results[3]: each result's actions and messages.</summary>
    public readonly (List<string> Actions, List<string> Messages)[] Results =
        { (new(), new()), (new(), new()), (new(), new()) };

    /// <summary>
    /// GameEventRpsCli::OnStart's load of the event's text (LoadXmlFromString, the document's root element), then
    /// RpsGameData::Load @0x1404000c0 (gameeventcontext.cpp:1201-1270) on it: its first child element holds play
    /// (actions rock / paper / scissors, messages/*@value) and result/{draw,win,lose} (actions/*@value, messages/*@value).
    /// A missing play, play actions, play messages or result fails the load (null); a missing result entry is skipped;
    /// a result entry without actions or messages fails it.
    /// </summary>
    public static RpsGameData Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var doc = new XmlDocument();
        try { doc.LoadXml(text); }
        catch (XmlException) { return null; }
        var root = FirstElement(doc.DocumentElement);
        if (root == null) return null;
        var play = Child(root, "play");
        var actions = play != null ? Child(play, "actions") : null;
        if (actions == null) return null;
        var g = new RpsGameData();
        g.ActionNames[0] = actions.GetAttribute("rock");
        g.ActionNames[1] = actions.GetAttribute("paper");
        g.ActionNames[2] = actions.GetAttribute("scissors");
        var messages = Child(play, "messages");
        if (messages == null) return null;
        Values(messages, g.PlayMessages);
        var results = Child(root, "result");
        if (results == null) return null;
        for (int i = 0; i < 3; i++)
        {
            var r = Child(results, ResultNames[i]);
            if (r == null) continue;
            var ra = Child(r, "actions");
            if (ra == null) return null;
            Values(ra, g.Results[i].Actions);
            var rm = Child(r, "messages");
            if (rm == null) return null;
            Values(rm, g.Results[i].Messages);
        }
        return g;
    }

    static XmlElement FirstElement(XmlNode n)
    {
        if (n == null) return null;
        for (var c = n.FirstChild; c != null; c = c.NextSibling)
            if (c is XmlElement e) return e;
        return null;
    }

    static XmlElement Child(XmlElement n, string name)
    {
        for (var c = n.FirstChild; c != null; c = c.NextSibling)
            if (c is XmlElement e && e.Name == name) return e;
        return null;
    }

    static void Values(XmlElement n, List<string> into)
    {
        for (var c = n.FirstChild; c != null; c = c.NextSibling)
            if (c is XmlElement e) into.Add(e.GetAttribute("value"));
    }
}

/// <summary>What <see cref="MicroGameRpsState.Result"/> shows: the own card and the chat line key (null for none), the notice.</summary>
public readonly record struct RpsOutcome(int Card, string MessageKey, int NoticeId);

/// <summary>
/// The own PC's StateMicroGameRps (state 0x3c, statemicrogame.cpp) data and sub state: StateMicroGameRpsData (state.cpp:
/// 2166-2208: m_n18 the partner's object id, m_n1c the played card, m_n20 the mode, m_str the action) and m_n10 (0x99 the
/// request waiting, 0x9a a round open, 0x9b the card's emotion, 0x9c the result's emotion, 0x9d the end). The PC's
/// animation, facing and emoticons are the owner's.
/// </summary>
public sealed class MicroGameRpsState
{
    public const int StateId = 0x3c;
    public const int SubWaiting = 0x99, SubRound = 0x9a, SubCard = 0x9b, SubResult = 0x9c, SubEnd = 0x9d;
    /// <summary>The notices: the partner left the round (0xd05), and the results (draw 0xd14, win 0xd12, lose 0xd13).</summary>
    public const int NoticePartnerLeft = 0xd05, NoticeDraw = 0xd14, NoticeWin = 0xd12, NoticeLose = 0xd13;
    /// <summary>UIEmoticon::Entity's kind (FUN_14192f8b0(3)) of the card emoticons.</summary>
    public const int EmoticonKind = 3;
    /// <summary>The chat kind of the state's lines (Unk_CommandChat kind 0x17, sent through UserChat).</summary>
    public const int ChatKind = 0x17;

    public bool Active { get; private set; }
    public int Partner { get; private set; }
    public int Sub { get; private set; }
    public int Card { get; private set; } = -1;
    public int Mode { get; private set; } = -1;
    public string Action { get; private set; } = "";

    /// <summary>vfunc_59(0x3c, new StateMicroGameRpsData(partner), sub, 0), then vfunc_4 (@0x140b86770): the data (card and
    /// mode -1, no action) and the sub.</summary>
    public void Enter(int partner, int sub)
    {
        Active = true;
        Partner = partner;
        Sub = sub;
        Card = Mode = -1;
        Action = "";
    }

    /// <summary>vfunc_5 (@0x140b86810): the data goes (m_spRps = 0).</summary>
    public void Exit()
    {
        Active = false;
        Partner = 0;
        Sub = 0;
        Card = Mode = -1;
        Action = "";
    }

    /// <summary>FUN_14166cc40(sub): the state's m_n10.</summary>
    public void SetSub(int sub) { if (Active) Sub = sub; }

    /// <summary>GetPlayedCard @0x140b871c0: m_n1c, -1 without data.</summary>
    public int PlayedCard => Active ? Card : -1;

    /// <summary>
    /// PlayCard @0x140b87310 (mode, card, pick): only in sub 0x9a with mode 0..3, card and pick 0..2 and the event's game data;
    /// (the owner hides 0x4f60 once the ranges pass) the card, the mode and the card's action name, then sub 0x9b. False when
    /// it stops before the card is kept.
    /// </summary>
    public bool PlayCard(int mode, int card, int pick, RpsGameData game)
    {
        if (!Active || Sub != SubRound) return false;
        if (mode is < 0 or > 3 || card is < 0 or > 2 || pick is < 0 or > 2) return false;
        if (game == null) return false;
        Card = card;
        Mode = mode;
        Action = game.ActionNames[card] ?? "";
        Sub = SubCard;
        return true;
    }

    /// <summary>ResetRound @0x140b876a0: (the owner pops 0x4f60 up) no card, mode or action, sub 0x9a.</summary>
    public bool ResetRound()
    {
        if (!Active) return false;
        Card = Mode = -1;
        Action = "";
        Sub = SubRound;
        return true;
    }

    /// <summary>What FUN_140b88290 (@0x140b88290) does each frame: stay, or leave the state (vfunc_59(1)), with notice 0xd05 first.</summary>
    public enum PartnerCheck { Stay, Leave, LeaveWithNotice }

    /// <summary>
    /// FUN_140b88290: the partner's state id (null: not in the field) and FUN_140b883c0 (the event exists and the own count of
    /// its ticket item is above 0): no partner leaves; a partner in neither 0x3c nor 0x3b leaves, with 0xd05 in sub 0x9a; in
    /// sub 0x9a without a ticket it leaves.
    /// </summary>
    public PartnerCheck CheckPartner(int? partnerState, bool hasTicket)
    {
        if (!Active) return PartnerCheck.Stay;
        if (partnerState is not { } s) return PartnerCheck.Leave;
        if (s != StateId && s != MicrogameManager.StateBanner)
            return Sub == SubRound ? PartnerCheck.LeaveWithNotice : PartnerCheck.Leave;
        if (Sub == SubRound && !hasTicket) return PartnerCheck.Leave;
        return PartnerCheck.Stay;
    }

    /// <summary>
    /// FUN_140b87e00 (@0x140b87e00), the card emotion's end: the mode's result (mode 0..2; the client's 3 indexes past
    /// m_results) takes a random action as m_str, FUN_140b87ad0 shows the cards (the returned outcome's), then a random
    /// message goes to chat 0x17 and the result's notice. The client draws the message index in the actions' count
    /// (GetRandomRange(m_actions.GetCount())), so with more messages than actions only the first ones are shown; that is
    /// kept. With fewer messages than actions its index can read past the list; that index wraps into the messages here.
    /// Null when the result has no action (nothing is shown).
    /// </summary>
    public RpsOutcome? Result(RpsGameData game, Func<int, int> random)
    {
        if (!Active || game == null || Mode is < 0 or > 2) return null;
        var (actions, messages) = game.Results[Mode];
        if (actions.Count == 0) return null;
        Action = actions[random(actions.Count)] ?? "";
        if (messages.Count == 0) return new RpsOutcome(Card, null, 0);
        int m = random(actions.Count);
        string message = messages[m < messages.Count ? m : m % messages.Count];
        int notice = Mode switch { RpsGameData.Draw => NoticeDraw, RpsGameData.Win => NoticeWin, _ => NoticeLose };
        return new RpsOutcome(Card, message, notice);
    }

    /// <summary>FUN_140b877c0 (@0x140b877c0), UIMicroGameRps's onRandChat: a random play message key for chat 0x17, null with none.</summary>
    public static string RandomPlayMessage(RpsGameData game, Func<int, int> random) =>
        game == null || game.PlayMessages.Count == 0 ? null : game.PlayMessages[random(game.PlayMessages.Count)];

    /// <summary>FUN_140b8b470 (@0x140b8b470): the emoticon movie of a card, "" for none.</summary>
    public static string MovieOf(int card) => card switch
    {
        0 => "Emo_rpsgame_rock.swf",
        1 => "Emo_rpsgame_paper.swf",
        2 => "Emo_rpsgame_scissors.swf",
        _ => "",
    };

    /// <summary>The sync record's fields (StateMicroGameRpsData::vfunc_1).</summary>
    public RpsSyncTail Tail => new(Partner, (sbyte)Card, (sbyte)Mode, Action);

    /// <summary>vfunc_22 / vfunc_28 (@0x140b869c0, @0x140b87100): a new record when the record's sub is another or its data
    /// differs (FUN_1417c16b0: card, mode or action).</summary>
    public bool RecordDiffers(int recordSub, RpsSyncTail record) =>
        recordSub != Sub || record.Card != (sbyte)Card || record.Mode != (sbyte)Mode || (record.Action ?? "") != Action;
}
