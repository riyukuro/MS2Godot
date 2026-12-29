using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class PvPRankDuelResultDialogController
{
    DuelResultView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public DuelResultView Native
    {
        get => native;
        set { native = value; if (value != null) value.Leave = Close; }
    }

    DuelSideView SideOf(PvpRankDuelResult r, PvpDuelSide s, long me, string rating) =>
        new(s.CharacterId == r.WinnerId, s.CharacterId == me, s.Score, ShownName(s.Name), rating, s.CharacterId == 0 ? "" : ProfileUrl(s.CharacterId) ?? "");

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
