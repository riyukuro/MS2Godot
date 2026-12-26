using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The level up package in the window drawn by the engine: the same quests, rewards and packets as the movie gets.</summary>
public sealed partial class LevelUpPackageController
{
    /// <summary>The window drawn by the engine; null while the movie shows the package.</summary>
    public LevelUpPackageView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = Unanswered;
            if (value != null) value.Claiming = claims.Out;
        }
    }
    LevelUpPackageView native;

    /// <summary>The quests whose reward was asked for.</summary>
    internal readonly OnceEach claims = new();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>Each frame: a request the server never answered is given up.</summary>
    public void Update() => claims.Expire();
    void Unanswered(int quest) => Native?.Again();

    /// <summary>The level whose box shows, kept while an open window changes its form.</summary>
    ushort? kept;
    public void Keep() { if (Native is { Chosen: > 0 } v) kept = (ushort)v.Chosen; }

    void FillNativeRows()
    {
        if (!Model.HasLocalPlayer) return;
        Native.Model = Model;
        var list = new List<PathReward>();
        foreach (uint id in Rule.Ids)
        {
            if (Table?.Quest((int)id) is not { Conditions.Count: > 0 } q) continue;
            var state = RowState(q.Id) switch { "active" => PathState.Ready, "inactive" => PathState.Taken, _ => PathState.Locked };
            var slot = RewardOf(q, TypeName);
            list.Add(new(q.Id, state, QuestLevel(q), LevelText(QuestLevel(q)), slot, slot == null ? "" : Model.Tables.ItemName(slot.Item.Data.Id)));
        }
        Native.SetPath(list, (ushort)Pc.Level);
    }

    void FillNativeBox(string title, List<string> bound) =>
        Native.SetBox(title, [.. bound.Select(b => Model.ItemSlots.TryGetValue(b, out var slot) ? slot as ItemInfoSlot : null).Where(s => s != null)]);
}
