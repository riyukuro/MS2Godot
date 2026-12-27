using System;
using System.Collections.Generic;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Which of the reward movie's three pages shows: a dungeon's result, a round of a minigame with its number, a minigame.</summary>
public enum ResultPage { Dungeon, Round, Minigame }

/// <summary>The numbers of the reward window, as they are written.</summary>
/// <param name="Time">The time the dungeon took, null on the other pages.</param>
/// <param name="GuildFund">What the guild gets, null for a room that is no guild raid.</param>
/// <param name="GuildExp">The same.</param>
public readonly record struct ResultTexts(string Meso, string Exp, string Time, string GuildFund, string GuildExp);

/// <summary>The rank a dungeon run reached.</summary>
/// <param name="Rank">From 0, below 0 for none.</param>
/// <param name="Gauge">How much of the gauge is filled, in its pixels (<see cref="DungeonRewardDialogController.GaugeWidth"/> is all of it).</param>
/// <param name="Record">This run beat the best one.</param>
public sealed record ResultRank(int Rank, int Gauge, string Total, (string Name, string Score)[] Missions, bool Record);

/// <summary>What stands between <see cref="DungeonRewardDialogController"/> and the reward window the engine draws.</summary>
public sealed class DungeonResultView : WindowView
{
    static readonly ItemInfoSlot[] noItems = [];

    /// <summary>The title, a text with marks; empty for the window's own (a round's and a minigame's result, whose packets set none).</summary>
    public string Title = "";
    public ResultPage Page;
    public int Round, Stages;
    public ResultTexts Texts;
    /// <summary>The line that says what the bonus is, with the mark that explains it; only a dungeon's result has it.</summary>
    public bool Bonus;
    public ResultRank Rank;
    public string Name = "";
    public int Job = -1;
    public bool Avatar, CanLeaveParty;
    /// <summary>The key of the close button's word.</summary>
    public string CloseWord = "$s_common_close";

    public ItemInfoSlot[] Items { get; private set; } = noItems;
    /// <summary>Counted up when the bonus is added: the sparks over the mesos and the experience start.</summary>
    public int Sparks { get; private set; }
    public bool MesoSparks { get; private set; }
    public bool ExpSparks { get; private set; }
    /// <summary>The party was left or the room was asked to let the player out: those buttons do nothing more.</summary>
    public bool Asked;
    /// <summary>The window plays its end.</summary>
    public bool Closing { get; private set; }

    public (double Width, double Height) Stage { get; private set; } = (DungeonResultLayout.Width, DungeonResultLayout.Height);

    /// <summary>Something of it is another now.</summary>
    public Action Changed = static () => { };

    public void SetItems(List<ItemInfoSlot> items) => Items = items.Count == 0 ? noItems : items.ToArray();

    public void ShowSparks(bool meso, bool exp)
    {
        (MesoSparks, ExpSparks) = (meso, exp);
        if (meso || exp) Sparks++;
    }

    /// <summary>The end begins; false when it runs already.</summary>
    public bool Close()
    {
        if (Closing) return false;
        Closing = true;
        Changed();
        return true;
    }

    public void PressClose() => Tell("onCloseButton");
    public void PressLeave() => Tell("onPartyLeaveButton");
    /// <summary>The end has been played: the window goes.</summary>
    public void Ended() => Tell("onCloseDialog");

    /// <summary>The window stands in the middle of the stage, its ground covers all of it.</summary>
    public bool Fit(UiHost host, double stageW, double stageH)
    {
        if (Stage != (stageW, stageH))
        {
            Stage = (stageW, stageH);
            Changed();
        }
        return Align(host, stageW, stageH);
    }
}
