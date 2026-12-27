using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The abilities in the window drawn by the engine: the same rows, boxes and packets as the movie gets.</summary>
public partial class CharacterAbilityController
{
    /// <summary>The window drawn by the engine; null while the movie shows the abilities.</summary>
    public CharacterAbilityView Native
    {
        get => native;
        set
        {
            native = value;
            learning.Gone = GiveUp;
            if (value == null) return;
            value.Learning = learning.Out;
            value.Resetting = () => learning.Out(ResetOut);
            value.Tip = (kind, id) => GetTooltip([kind, (uint)id]);
        }
    }
    CharacterAbilityView native;

    /// <summary>The abilities that were asked for, and the reset.</summary>
    internal readonly OnceEach learning = new();
    const int ResetOut = -1;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The server sent all abilities, as it does after a reset: nothing is out any more.</summary>
    public void OnLoaded() { learning.Clear(); BuildAbilityTable(); }

    void GiveUp(int id) => Native?.Again(TraitChange.List | TraitChange.Reset);

    void FillNative()
    {
        Native.Model = Model;
        var kinds = new List<TraitKind>();
        foreach (var cat in Table.Categories)
        {
            var traits = new List<Trait>();
            foreach (var (a, icon) in Rows(cat)) traits.Add(new(a.Id, icon, a.RequireLevel, IsDisabled(a.Id), Data.IsLearned(a.Id)));
            kinds.Add(new(cat.Id, cat.Name ?? "", traits));
        }
        Native.SetKinds(kinds);
    }
}
