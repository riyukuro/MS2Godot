using System;
using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>What the job advancement window (UIChangeJobDialog, unit_140bd7e10_uichangejobdialog.cpp:78) shows: the job the player becomes and the
/// skills it brings. The computer's window and the phone's page both draw this.</summary>
public sealed class ChangeJobView : WindowView
{
    /// <summary>The press that takes the new job.</summary>
    public const string Change = "onChangeJob";
    /// <summary>A row holds four skills (UIChangeJobDialog_SkillSlot, two rows).</summary>
    public const int Across = 4;

    public Action Moved = static () => { };
    /// <summary>The code of the job to come: the number its pictures carry.</summary>
    public int Job { get; private set; }
    public string Name { get; private set; } = "";
    public string Desc { get; private set; } = "";
    /// <summary>The words over each row of skills.</summary>
    public string First { get; private set; } = "";
    public string Second { get; private set; } = "";
    public string Film { get; private set; } = "";
    /// <summary>The skills; the place counts four to a row, a short row leaves its last places empty.</summary>
    public IReadOnlyList<PreviewSkill> Skills { get; private set; } = Array.Empty<PreviewSkill>();
    public Func<int, IDictionary<string, object>> TipOfSkill = static _ => null;
    /// <summary>Counts the jobs shown, so that a new one comes in anew.</summary>
    public int Shows { get; private set; }

    public void Press() => Tell(Change);

    public void SetJob(int job, string name, string desc, string first, string second, string film, IReadOnlyList<PreviewSkill> skills)
    {
        (Job, Name, Desc, First, Second, Film, Skills) = (job, name ?? "", desc ?? "", first ?? "", second ?? "", film ?? "", skills ?? Array.Empty<PreviewSkill>());
        Shows++;
        Moved();
    }
}
