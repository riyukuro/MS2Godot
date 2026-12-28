using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The skill window over a book with skills in every state, two saved tabs and both ranks.</summary>
public sealed class SkillBehaviour : BehaviourWindow
{
    const int SubJob = 100, Level = 45;
    SkillBookTreeController Book => Field<SkillBookTreeController>("skillBook");

    public override MovieDialog Dialog => Field<MovieDialog>("skillBookMovie");
    public override IEnumerable<object> Askers => new object[] { Book };
    public override ICollection<string> Ignored => new[] { "Unloaded" };

    public override async Task Prepare()
    {
        await Driver.Seconds(2);
        var player = Field<UiModel>("hudModel").Player;
        (player.SubJob, player.Level) = (SubJob, Level);
        await Driver.Frames(30);
    }

    public override void Fresh() { }

    public override void Open()
    {
        Call("OpenSkillBook");
        var c = Book;
        if (!c.Points.BySource.TryGetValue(0, out var points)) c.Points.BySource[0] = points = new();
        for (int r = 1; r <= 3; r++) points[r] = c.Points.ByRank[r] = 90;
        c.OnJob(1, Mixed(2, false));
        c.OnSkillBookTree(SkillBookTreePacket.Read(new ByteReader(SkillBookTreePacket.WriteTabs(3, 1,
            new[] { new SkillTreeTab(1, "Boss", new List<(int, int)>()), new SkillTreeTab(2, "Field 2", new List<(int, int)>()) }))));
    }

    /// <param name="news">Every fifth skill has the badge of a new one, whose light runs without an end.</param>
    SkillBook Mixed(int rank, bool news)
    {
        var jobs = Field<UiModel>("hudModel").Tables.Skills.Jobs;
        return new SkillBook
        {
            Rank = rank, JobGroup = SubJob / 10,
            Skills = jobs.GetJobData(SubJob / 10).Skills.Select((r, i) =>
            {
                int max = Math.Max(1, (int)jobs.GetSkillMaxLevel(r.SkillId));
                bool learnt = r.IsLearn || r.GetRequireLevel(1) <= Level && i % 3 != 2;
                return new BookSkill((int)r.SkillId, learnt ? Math.Min(max, (i % 4) switch { 3 => max, 0 => 3, _ => 1 }) : 1, news && i % 5 == 4, learnt, false);
            }).ToList(),
        };
    }

    public override void CloseAtOnce() { if (Dialog != null) Book.CloseAtOnce(); }

    /// <summary>The skills the shown rank has, as the controller lists them: the same in both forms.</summary>
    List<JobSkill> Shown => Book is not { } c ? new() :
        c.Jobs.GetSkills(false, true).Where(s => s.Data != null && !s.IsSubSkill && s.JobLevel == c.JobLevel && s.Data.UiX >= 0).ToList();

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);
    static Vector2 Corner(JobSkill s) => At(SkillWindow.TreeX + s.Data.UiX * SkillWindow.ColumnStep, SkillWindow.TreeY + s.Data.UiY * SkillWindow.RowStep);

    public override Rect2 Area => Box(0, 0, SkillWindow.FrameWidth, SkillWindow.FrameHeight);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            yield return new("close", -1, Box(SkillWindow.CloseX, SkillWindow.CloseY, SkillWindow.CloseWidth, SkillWindow.CloseHeight));
            yield return new("title", -1, Box(0, 0, SkillWindow.Width, SkillWindow.TabY), Runs: true);   // a light runs along it
            for (int i = 0; i < 4; i++) yield return new("tab", i, Box(SkillWindow.TabX + i * SkillWindow.TabStep, SkillWindow.TabY, SkillWindow.TabWidth, SkillWindow.TabHeight));
            for (int i = 0; i < 2; i++) yield return new("rank", i, Box(SkillWindow.RankX, SkillWindow.RankTop(i), SkillWindow.RankWidth, SkillWindow.RankHeight));
            yield return new("lapenshard", -1, Box(SkillWindow.RankX, SkillWindow.LapenshardY, SkillWindow.RankWidth, SkillWindow.RankHeight));
            var all = Shown;
            // a raised skill shines for a while
            for (int i = 0; i < all.Count; i++) yield return new("skill", i, new Rect2(Corner(all[i]) - At(20, 6), At(130, 122)));
            yield return new("points", -1, Box(SkillWindow.PointX, SkillWindow.PointY, SkillWindow.PointWidth, SkillWindow.PointHeight));
            yield return new("buttons", -1, Box(SkillWindow.PointX + SkillWindow.PointWidth, SkillWindow.ButtonY, 640, SkillWindow.ButtonHeight));
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        Vector2 Skill(double x, double y) => Shown is { Count: > 0 } all ? Corner(all[i % all.Count]) + At(x, y) : At(470, 500);
        return kind switch
        {
            "tab" => At(SkillWindow.TabX + i * SkillWindow.TabStep + (i == 2 ? 36 : 85), SkillWindow.TabY + 16),       // the third is the one that adds
            "rank" => At(SkillWindow.RankX + 34, SkillWindow.RankTop(i) + 50),
            "lapenshard" => At(SkillWindow.RankX + 34, SkillWindow.LapenshardY + 50),
            "skill" => Skill(40, 43),
            "plus" => Skill(76, 94),
            "minus" => Skill(-1, 94),
            "points" => At(120, 905),
            "save" => At(584, 902),
            "undo" => At(453, 902),
            "distribute" => At(347, 902),
            "right button" => At(760, 902),
            "close" => At(SkillWindow.CloseX + 12, SkillWindow.CloseY + 12),
            "title" => At(400, 28),
            _ => throw new ArgumentException("no part " + kind),
        };
    }

    public override IEnumerable<(string, string)> State()
    {
        if (Book is not { } c) yield break;
        yield return ("rank", c.JobLevel.ToString());
        yield return ("levels", string.Join(" ", Shown.Select(s => c.Simulator.GetEditSkill(s.Id) is { Learned: true } e ? e.Level : 0)));
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "new book": Book.OnJob(1, Mixed(2, true)); break;
            case "third tab":
                Book.OnSkillBookTree(SkillBookTreePacket.Read(new ByteReader(SkillBookTreePacket.WriteTabs(3, 2,
                    Enumerable.Range(1, 3).Select(i => new SkillTreeTab(i, "Tab " + i, new List<(int, int)>())).ToArray()))));
                break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over skill 0; over skill 1; over skill 2; over skill 3; over skill 4; over plus 2; over minus 3; over rank 0; over lapenshard; over tab 1; over tab 2; over points; over save; over undo; over distribute; over right button; over close; out",
        "click plus 0; click plus 1; click plus 2; click plus 3; click plus 4; click minus 0; click minus 1; click minus 2; click save; out",
        "double plus 1; click undo; click plus 1; click undo; click undo; out",
        "click rank 1; over skill 0; click plus 0; click minus 0; click rank 0; click rank 0; click lapenshard; out",
        "click tab 1; over tab 0; click tab 0; click tab 0; double tab 0; right tab 0; right tab 1; click tab 2; out",
        "click plus 1; click tab 1; click plus 1; click close; reopen",
        "click skill 0; double skill 0; right skill 0; shift-click skill 0; right skill 2; double skill 2",
        "drag skill 0 -> skill 1; drag skill 1 -> outside; drag skill 2 -> title; drag skill 3 -> close; drag plus 1 -> skill 1",
        "press plus 1; out; release; press plus 1; over minus 1; release; press tab 1; over tab 0; release; press rank 1; out; release; press save; out; release; press close; out; release",
        "click plus 1; server new book; over plus 1; server third tab; click tab 2; click tab 1; click right button; click distribute; out",
        "wheel skill 0 1; wheel title 1; pull title by 60,40; pull title by -900,0; key Escape; reopen; key Escape",
    };

    public override string Wander(Random r)
    {
        string on = Pick(r, "skill ", "plus ", "minus ", "plus ") + r.Next(12), tab = "tab " + r.Next(3), rank = "rank " + r.Next(2);
        string button = Pick(r, "save", "undo", "distribute", "right button", "lapenshard", "points");
        return r.Next(18) switch
        {
            0 or 1 or 2 or 3 => "click " + on,
            4 or 5 => "over " + on,
            6 => "over " + Pick(r, tab, rank, button, "close"),
            7 or 8 => "click " + tab,
            9 or 10 => "click " + rank,
            11 => "click " + button,
            12 => Pick(r, "double ", "right ", "shift-click ") + Pick(r, on, tab),
            13 => $"drag {on} -> {Pick(r, "outside", "title", "skill 1", tab)}",
            14 => "press " + Pick(r, on, tab, rank, button),
            15 => "release",
            16 => Pick(r, "out", "click title", "wheel " + on + " 1"),
            _ => Pick(r, "reopen", "server new book", "server third tab"),
        };
    }
}
