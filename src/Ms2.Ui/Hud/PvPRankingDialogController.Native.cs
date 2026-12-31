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
        var first = new PvpRowView[TopRanks];
        for (int rank = 1; rank <= TopRanks; rank++)
        {
            if (Row(rank, Ranking.At(rank)) is not { } row) continue;
            memberRows.Add(row);
            first[rank - 1] = PvpRowView.Of(row);
        }
        int mine = Ranking.RankOf(own);
        MeRow = Row(mine, Ranking.At(mine));
        Native.Show(first, MeRow == null ? null : PvpRowView.Of(MeRow));
    }

    public override AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
}
