using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The job advancement: a band that comes in with the job's pictures and film, and the button that begins its quest's talk.</summary>
sealed class ChangeJobCase : TableCase
{
    public override string MovieField => "changeJobMovie";
    public override string ControllerField => "changeJob";
    public override Type Page => typeof(PhoneChangeJobWindow);
    ChangeJobDialogController C => (ChangeJobDialogController)D.Controller;
    ChangeJobTable Table => (ChangeJobTable)D.Call("ChangeJobs");
    int job = 100;

    public override void Prepare() => D.Check(Table.Rows.Count > 1, "the data has jobs to advance to");

    /// <summary>The entrance runs a second and waits for its pictures before.</summary>
    public override double Settles => 2;

    public override void Open()
    {
        var c = (ChangeJobDialogController)D.Call("NewChangeJob");
        c.SubJob = () => job;
        D.Call("ShowChangeJob", c);
    }
    public override void Listen() => C.JobChangeNotice += q => D.Sent.Add(q);

    /// <summary>The movie covers the stage and centres its band itself.</summary>
    public override Vector2 MovieCorner => D.Movie.Host.Child("m_content") is AsDisplayObject b
        ? new((float)(b.x - ChangeJobWindow.ContentX), (float)b.y) : default;

    public override bool MovieRunsOut => C.Native is { Fit: < 1 };

    VideoPlayerNode Film => D.Canvas switch { ChangeJobCanvas c => c.Film, PhonePageCanvas p => p.Film, _ => null };

    async Task Plays()
    {
        for (int i = 0; i < 40 && Film is not { HasFrame: true }; i++) await D.Seconds(0.1);
        double at = Film?.Time ?? 0;
        await D.Seconds(0.5);
        D.Check(Film is { HasFrame: true } p && p.Time != at, $"the job's film runs ({Film?.MovieName}, {Film?.LastWarning})");
        D.Check(Film?.MovieName == C.Native.Film, "it is the film of this job");
    }

    /// <summary>The second line about the skills of job 1000 stays one line; the movie puts its last word on a line of its own.</summary>
    public override IEnumerable<Rect2> OwnParts => job == 1000 ? [new(155, 355, 745, 85)] : [];

    public override async Task Pictures()
    {
        await D.Seconds(1);
        await D.Look("first", measure: ProgressWindowCheck.Phone);      // the film runs in both
        if (!ProgressWindowCheck.Phone)
            foreach (var (name, x, y) in new[] { ("skill", 230.0, 315.0), ("change", 960, 800), ("exit", 1849, 800) })
            {
                await D.On(x + ChangeJobWindow.ContentX, y, false);
                await D.Seconds(1);
                await D.Look(name, measure: false, aside: false);
            }
        int first = job;
        foreach (var row in Table.Rows.Values.Skip(1))
        {
            await Fresh(row.SubJobCode);
            await D.Look("job" + row.SubJobCode, measure: ProgressWindowCheck.Phone);
        }
        await Fresh(first);
    }

    /// <summary>The window opened anew for a job, as the client does it: one open movie adds each job's skills onto those before.</summary>
    async Task Fresh(int subJob)
    {
        job = subJob;
        await D.OpenIt();
        await D.Seconds(Settles);
    }

    public override async Task Mouse(PlacedWindow window)
    {
        await Plays();
        await D.Click(ChangeJobSpot.Skill, 1, 2);
        D.Nothing("a click on a skill asks nothing");
        await D.Click(ChangeJobSpot.Change, 0, 2);
        D.Once<int>("a double click on the button begins one talk");
        await D.Seconds(0.5);
        D.Check(!D.IsOpen, "and the window is gone");
        await OverTheTalk();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneChangeJobWindow)page;
        await Plays();
        await D.Tap(w.Page, "skill 0");
        D.Check(w.PopupName != null, "a tap on a skill tells about it");
        await D.Look("skill", measure: ProgressWindowCheck.Phone);
        D.Check(C.EscapeKey(), "Back is taken");
        await D.Seconds(0.2);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Swipe(w.Page, 600);
        await D.Look("swiped", measure: ProgressWindowCheck.Phone);
        D.Nothing("looking about");
        await D.Tap(w.About, "change");
        D.Once<int>("a tap on the button begins one talk");
        await D.Seconds(0.5);
        D.Check(!D.IsOpen, "and the page is gone");
        await OverTheTalk();
    }

    /// <summary>Ends the talk the button began (where the data has the quest's), which would stand over what is looked at next.</summary>
    async Task OverTheTalk()
    {
        if (World.NpcTalk.Current is { Open: true } talk) { talk.End(); await D.Seconds(1); }
        await Fresh(job);
    }
}
