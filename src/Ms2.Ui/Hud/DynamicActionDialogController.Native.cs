using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The emotes in the window drawn by the engine: the same list and packets as the movie gets.</summary>
public partial class DynamicActionDialogController : IQuickSkillOwner
{
    /// <summary>The window drawn by the engine; null while the movie shows the emotes.</summary>
    public EmoteView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.NameOf = ActionName;
            value.WordsOf = ActionKeywords;
            value.Tip = id => GetTooltip([id]);
            value.SetFilter(favoriteOnly, sortFlag, search);
            value.SetWaiting(bindAction);
        }
    }
    EmoteView native;

    /// <summary>Escape ends the wait for a key before it closes the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override float? CountedHeight => Native is { } v ? EmoteWindow.CountedHeight(false, v) : null;
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The emotes of a list as <see cref="Build"/> makes it for the movie, without its empty places.</summary>
    internal static List<Emote> EmotesOf(List<object> actions)
    {
        var list = new List<Emote>(actions.Count);
        foreach (var a in actions)
        {
            if (a is not Dictionary<string, object> d) continue;
            list.Add(new((uint)d["id"], d.GetValueOrDefault("key") as string ?? "", (string)d["iconPath"], d["isNew"] is 1, d.GetValueOrDefault("isLocked") is 1, d["isFavorite"] is true));
        }
        return list;
    }

    // ---- an emote on its way to a quick slot, which does the skill as the window does

    Emote EmoteAt(string slot) => EmoteWindowHost.EmoteOf(slot) is > 0 and var id ? Native?.Find(id) : null;
    public bool IsDragSlot(string slot) => EmoteAt(slot) is { Locked: false };
    public void RefreshSlot(string slot) { }
    public void SlotDropUnresolved(string slot) { }
    public int QuickSlotSkillOf(string slot) => EmoteAt(slot) is { Locked: false } e ? (int)e.Id : 0;
}
