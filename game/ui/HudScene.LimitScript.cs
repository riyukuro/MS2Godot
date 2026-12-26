namespace Ms2Godot.Ui;

/// <summary>The scripted live run's hooks for the field limit checks and the status options (MS2_LIVE_CHAT lines "@skillapply",
/// "@lapenunmount:N", "@statplus:N", "@statusoptions", "@boxclose"): the dialogs opened and their buttons pressed through the dialogs' own
/// callbacks, as the movie calls them on a click.</summary>
public partial class HudScene
{
    /// <summary>Opens the skill book when it is closed (ToggleDialog(0x4f2d)'s open). True when it is open.</summary>
    public bool OpenSkillBookScripted()
    {
        if (skillBook == null || skillBook.IsClosed) OpenSkillBook();
        return skillBook is { IsClosed: false };
    }

    /// <summary>The skill book's apply button: the movie's onApplySkill callback (vfunc_28 :2118). False when it is not open or
    /// the callback is not taken (waiting for the server).</summary>
    public bool PressSkillApplyScripted() => skillBook is { IsClosed: false } && skillBook.OnCallback("onApplySkill", System.Array.Empty<object>());

    /// <summary>Opens the lapenshard window when it is closed (ToggleDialog(0x4f6d)'s open; nothing without feature 0xd3). True
    /// when it is open.</summary>
    public bool OpenLapenshardScripted()
    {
        if (lapenshardMovie == null || lapenshard == null || lapenshard.IsClosed) OpenLapenshard();
        return lapenshard is { IsClosed: false };
    }

    /// <summary>The equip page's unmount of a slot: the movie's OnUnmountEquipSlot callback with the slot number.</summary>
    public bool UnmountLapenshardScripted(int slot) =>
        lapenshard is { IsClosed: false } && lapenshard.OnCallback("OnUnmountEquipSlot", new object[] { (double)slot });

    /// <summary>The equip page's bag cell of the lapenshard <paramref name="uid"/> right clicked: the movie's notifySlotUse with
    /// the cell's binding and button 1. False when the window or the page is shut or the bag does not list it.</summary>
    public bool EquipLapenshardScripted(long uid)
    {
        if (lapenshard is not { IsClosed: false } || lapenshard.Page is not Ms2.Ui.Hud.LapenshardEquipTabPage page) return false;
        int i = -1;
        for (int k = 0; k < page.BagItems.Count; k++) if (page.BagItems[k]?.Uid == uid) { i = k; break; }
        return i >= 0 && lapenshard.OnCallback("notifySlotUse", new object[] { Ms2.Ui.Hud.LapenshardEquipTabPage.ItemSlotName(i), 1.0 });
    }

    /// <summary>The drawn lapenshard window's page, choice and button, as a click on them: "page" with its number, "source" and "fodder"
    /// with the item's uid, "press". False while the movie shows it or the window is shut.</summary>
    public bool LapenshardWindowScripted(string what, long value = 0)
    {
        if (lapenshard is not { IsClosed: false, Native: Ms2.Ui.Hud.LapenshardWindowState w }) return false;
        switch (what)
        {
            case "page": w.ChooseTab((int)value); break;
            case "source": w.ChooseItem(0, value); break;
            case "fodder": w.ChooseItem(1, value); break;
            case "press": w.Press(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>Whether the chosen lapenshard has the fodder it takes.</summary>
    public bool LapenshardFusableScripted() => lapenshard?.Page is Ms2.Ui.Hud.LapenshardUpgradeTabPage { Source: { } from } page && hudModel.Tables.Lapenshards.Get(from.ItemId) is { } row && page.IngredientTotal >= row.MinCount;

    /// <summary>What the fusion page says: its moment, the price and the materials.</summary>
    public string LapenshardBoardScripted() => lapenshard?.Board is { } b ? $"{b.Moment} {b.Name} fee={b.Fee} chance={b.Chance} lines={string.Join(" ", b.Lines)} waits={lapenshard.Waits}" : "";

    /// <summary>The worn lapenshard's item id of slot <paramref name="slot"/> (1 to 6), 0 for none or a shut window.</summary>
    public int WornLapenshardScripted(int slot) => lapenshard?.WornItemId(slot) ?? 0;

    /// <summary>The first red lapenshard whose skill has a row for the lapenshard's own level above 1, with that skill and level; zeros without one.</summary>
    public (int Id, uint Skill, int Level) RedLapenshardScripted()
    {
        foreach (int id in hudModel.Tables.Lapenshards.ItemIds())
            if (hudModel.Tables.Lapenshards.Mask(id) == 1 && hudModel.Tables.Items.Get(id) is { SkillId: not 0, SkillLevel: > 1 } d
                && hudModel.Tables.Skills.Skills.GetSkillLevelData((uint)d.SkillId, (ushort)d.SkillLevel) != null) return (id, (uint)d.SkillId, d.SkillLevel);
        return default;
    }

    /// <summary>The level the own job system has <paramref name="skill"/> at, 0 for a skill not learnt.</summary>
    public int OwnSkillLevelScripted(uint skill) => EnsureSlotJobs()?.LevelData(skill)?.Level ?? 0;

    /// <summary>Opens the character window when it is closed (ToggleDialog(0x2711)'s open). True when it is open.</summary>
    public bool OpenMyInfoScripted()
    {
        if (myInfo == null || myInfo.IsClosed) OpenMyInfo();
        return myInfo is { IsClosed: false };
    }

    /// <summary>Shuts the character window when it is open (its close button's ToggleDialog(0x2711)).</summary>
    public void CloseMyInfoScripted() { if (myInfo is { IsClosed: false }) myInfo.Close(); }

    /// <summary>The plus button of stat row <paramref name="row"/> (1 to 6): the movie's OnAddStatPoint callback.</summary>
    public bool PressStatPlusScripted(int row) =>
        myInfo is { IsClosed: false } && myInfo.OnCallback("onAddStatPoint", new object[] { (double)row });

    /// <summary>The reset button of the stat points: the movie's OnResetStatPoint callback (its box answered by <see cref="BagBoxAnswerScripted"/>).</summary>
    public bool PressStatResetScripted() =>
        myInfo is { IsClosed: false } && myInfo.OnCallback("OnResetStatPoint", System.Array.Empty<object>());

    /// <summary>The own stat points: remaining, used and those put into <paramref name="stat"/>.</summary>
    public (int Remaining, int Used, int Stat) StatPointsScripted(int stat)
    {
        var b = Ms2Godot.Net.LiveSession.Instance?.Me.StatPoints;
        return b == null ? (0, 0, 0) : (b.Remaining, b.Used, b.GetStatPoints(stat));
    }

    /// <summary>Opens the options dialog on its status page (StatusOptionPage). The tab index; 0 when there is none.</summary>
    public int OpenStatusOptionsScripted()
    {
        EnsureOptionHost();
        int index = 0, i = 0;
        foreach (var p in optionDialog.Pages)
        {
            i++;
            if (p is Ms2.Formats.Options.StatusOptionPage) { index = i; break; }
        }
        if (index == 0) return 0;
        OpenGameOption(index);
        return index;
    }

    /// <summary>The status page is open and filled (its movie tab called OnTabInit).</summary>
    public bool StatusOptionsReadyScripted() => optionHost is { IsClosed: false } && optionDialog?.Pages is { } pages
        && System.Linq.Enumerable.Any(System.Linq.Enumerable.OfType<Ms2.Formats.Options.StatusOptionPage>(pages), p => p.Active);

    /// <summary>A check box of the open tab: its state, or null when the movie has no such box.</summary>
    public bool? OptionSelectedScripted(string control) => optionHost?.Tab.IsSelected(control);

    /// <summary>The options dialog closed without a save.</summary>
    public void CloseOptionsScripted() => optionDialog?.OnCloseDialog();
}
