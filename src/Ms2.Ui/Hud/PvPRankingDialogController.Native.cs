using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The ranking beside a battle in the window drawn by the engine.</summary>
public sealed partial class PvPRankingDialogController
{
    PvpRankingView native;
    /// <summary>What the engine draws; null while the movie shows the ranking.</summary>
    public PvpRankingView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Results = () => ShowResult?.Invoke();
        }
    }

    /// <summary>What <see cref="Refresh"/> gives the movie, given to the engine's window.</summary>
    void ShowNative(long own)
    {
        for (int rank = 1; rank <= Math.Min(TopRanks, Ranking.Count); rank++) memberRows.Add(Row(rank, Ranking.At(rank)));
        int mine = Ranking.RankOf(own);
        MeRow = Row(mine, Ranking.At(mine));
        Native.Show(memberRows, MeRow);
    }

    public override AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
}
