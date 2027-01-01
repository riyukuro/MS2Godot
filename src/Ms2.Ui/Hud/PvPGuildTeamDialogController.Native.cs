using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>The guild battle's top window drawn by ourselves: what it shows goes to <see cref="Native"/> instead of the movie.</summary>
public sealed partial class PvPGuildTeamDialogController
{
    /// <summary>The clock is red from this second on, as measured in the original.</summary>
    public const int BusySeconds = 30;

    /// <summary>The round on the screen, its fighters (the left side's three, then the right side's) and whether the own character is
    /// one of them: what a change between our window and the original one has to show again.</summary>
    TeamPvpRound shown;
    readonly GuildBattlePc?[] fighters = new GuildBattlePc?[6];
    bool playing, keeps;

    PvpGuildTeamView native;
    public PvpGuildTeamView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Observe = name => OnCallback("onObserve", new object[] { name });
            value.Menu = (x, y, name) => OnCallback("OnGuildMemberPopupMenu", new object[] { x, y, name });
        }
    }

    /// <summary>The next unload is a change of form: the round, its fighters and who is watched stay.</summary>
    public void Keep() => keeps = true;

    void ShowKept()
    {
        if (shown is not { } r) return;
        ShowRoundText(r);
        ShowTime(EndTime);
        for (int i = 0; i < 6; i++)
        {
            object slot = i < 3 ? leftPlayers[i] : rightPlayers[i - 3];
            if (fighters[i] is { } pc) FillPlayerSlot(slot, pc);
            else HideSlot(slot);
        }
        if (EndTime == 0) ClearTime();
        ShowScores(r);
    }

    void ShowRoundText(TeamPvpRound r)
    {
        string text = "ROUND " + r.Round;
        if (Native != null) Native.ShowRound(text);
        else Host.SetChildText("m_roundText", text);
    }

    void HideSlot(object slot)
    {
        if (slot is PvpGuildFighter fighter) Native.Hide(fighter);
        else if (slot != null) Host.Invoke(slot, "hideInfo");
    }

    void ClearTime()
    {
        if (component == null) return;
        if (Native != null) Native.ShowTime("0000", false);
        else Host.Invoke(component, "clearTime");
        shownOn = null;
    }

    void ShowScores(TeamPvpRound r)
    {
        bool ownA = IsOwnGuildId(r.A.GuildId);
        int left = (ownA ? r.A : r.B).Score, right = (ownA ? r.B : r.A).Score;
        if (Native != null) { Native.ShowScores(left, right); return; }
        Host.SetChildText("m_leftGuildScore", left.ToString());
        Host.SetChildText("m_rightGuildScore", right.ToString());
    }
}
