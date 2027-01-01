using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The preview of a job beside its instructor's talk: a film, texts and skills to look at.</summary>
sealed class JobChangeCase : TableCase
{
    /// <summary>Where the talk's lower part begins.</summary>
    const int Line = 760;
    public override string MovieField => "jobChangeMovie";
    public override string ControllerField => "jobChange";
    public override Type Page => typeof(PhoneJobChangeWindow);
    JobChangeDialogController C => (JobChangeDialogController)D.Controller;
    /// <summary>Escape goes to the talk, which takes the window with it.</summary>
    public override bool EscapeCloses => false;

    int[] Jobs => Model.Tables.JobPreviews.DescriptionJobs.Intersect(Model.Tables.JobPreviews.PreviewJobs).OrderBy(j => j).ToArray();

    public override void Prepare() => D.Check(Jobs.Length > 1, "the data tells about the jobs");

    public override void Open()
    {
        var c = (JobChangeDialogController)D.Call("NewJobChange", Jobs[0]);
        c.LowerCutGlobalY = static () => Line;
        if (!MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.EnterTalk();     // it only opens over a talk, which hides the field's interface
        D.Call("ShowJobChange", c);
    }

    public override void PutBack() { if (MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.LeaveTalk(); }

    /// <summary>Where the window does better than the movie: the job's own symbol instead of the beginner's for all, the diagram's words unbroken,
    /// the stars behind the difficulty's word, and the skills' second line whole.</summary>
    public override IEnumerable<Rect2> OwnParts =>
    [
        new Rect2(40, 25, 70, 75), new Rect2(0, 280, 280, 230), new Rect2(50, 550, 300, 45),
        .. Enumerable.Range(0, JobChangeWindow.Places).Select(i => { var (x, y) = JobChangeWindow.SkillAt(i); return new Rect2((float)x + 60, (float)y + 30, 140, 36); }),
    ];

    public override IEnumerable<Rect2> Behind => [new((float)JobChangeWindow.FilmX, (float)JobChangeWindow.FilmY, (float)JobChangeWindow.FilmWide, (float)JobChangeWindow.FilmHigh)];

    void Turn(int job) { C.Job = job; C.ShowDescription(job); C.ShowPreview(job); }

    async Task Plays(Func<VideoPlayerNode> film)
    {
        for (int i = 0; i < 40 && film() is not { HasFrame: true }; i++) await D.Seconds(0.1);
        double at = film()?.Time ?? 0;
        await D.Seconds(0.5);
        D.Check(film() is { HasFrame: true } p && p.Time != at, $"the job's film runs ({film()?.MovieName}, {film()?.LastWarning})");
        D.Check(film()?.MovieName == C.Native.Film, "it is the film of this job");
    }

    public override async Task Pictures()
    {
        await D.Look("first", measure: ProgressWindowCheck.Phone);      // the film runs in both
        if (!ProgressWindowCheck.Phone)
        {
            await D.On(JobChangeWindow.SkillX + 30, JobChangeWindow.SkillY + 30, false);
            await D.Seconds(0.8);
            await D.Look("skill", measure: false, aside: false);
        }
        foreach (int job in Jobs.Skip(1))
        {
            Turn(job);
            await D.Seconds(1);
            await D.Look("job" + job, measure: ProgressWindowCheck.Phone);
        }
        Turn(Jobs[0]);
    }

    public override async Task Mouse(PlacedWindow window)
    {
        await Plays(() => ((JobChangeCanvas)D.Canvas).Film);
        await D.Click(JobChangeSpot.Skill, 1, 2);
        D.Nothing("a click on a skill asks nothing");
        Turn(Jobs[^1]);
        await Plays(() => ((JobChangeCanvas)D.Canvas).Film);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneJobChangeWindow)page;
        await Plays(() => ((PhonePageCanvas)D.Canvas).Film);
        await D.Tap(w.Page, "skill 0");
        D.Check(w.PopupName != null, "a tap on a skill tells about it");
        await D.Look("skill", measure: ProgressWindowCheck.Phone);
        if (!C.EscapeKey()) C.Close();      // what a phone's Back does with a window over a talk
        await D.Seconds(0.2);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Swipe(w.About, 600);
        await D.Look("swiped", measure: ProgressWindowCheck.Phone);
        D.Nothing("looking about");
    }
}
