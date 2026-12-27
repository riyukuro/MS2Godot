using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The sets of skills in the window drawn by the engine: the same tabs, skills and key as the movie gets, and the same callbacks.</summary>
public sealed partial class SkillCompactControlController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public SkillSetView Native { get; set; }

    /// <summary>Another window takes the place of the open one: what was changed in it stays, a key that was asked for is asked no more.</summary>
    public void ShowAgain()
    {
        again = loaded;
        if (!cur.HasTab) return;
        if (cur.State == 0) BindKeyToTab(prev.Key, GetTabKeyId(prev.Tab));
        cur.Clear();
        heldPrefix = 0;
        HotKeyCapture?.Invoke(false);
    }
    bool again;

    /// <summary>The new window takes over the sets of the one before instead of asking the server.</summary>
    bool FillAgain()
    {
        if (!again) return false;
        again = false;
        RefillTabBar();
        BuildSkillList(current);
        ShowHotKey(current);
        return true;
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void ShowTabs()
    {
        Native.TipOfSkill = id => GetTooltip(["compactSkill", (double)id]);
        Native.SetTabs(tabs.Select(t => t.Name));
    }

    void SelectTab(string name) { if (Native != null) Native.Select(name); else Host.Invoke("selectTab", (object)name); }

    void ShowSkills(SortedSet<uint> learned, SortedSet<uint> other, Tab tab)
    {
        var rows = new List<SetSkill>(learned.Count + other.Count);
        void Add(SortedSet<uint> ids, bool learnt)
        {
            foreach (uint id in ids) if (Model.Tables.Skills.GetSkillData(id) is { } d) rows.Add(new(id, Model.Tables.SkillName(id), d.Icon, learnt, tab.Skills.Contains(id)));
        }
        Add(learned, true);
        Add(other, false);
        Native.SetSkills(rows);
    }
}
