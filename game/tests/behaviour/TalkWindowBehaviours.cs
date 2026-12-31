using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The appraise of a treasure map. "server costs" answers what the picked map costs and "server cannot" that it has no price;
/// "server gives" is the item the map became and "server fails" a refusal.</summary>
public sealed class TreasureBehaviour : PlacedBehaviour
{
    /// <summary>As many as the list shows at once: the movie's scroll bar never works, ours does.</summary>
    const int Many = 35;
    TreasureStock stock;
    ItemTreasureMapDialogController C => Field<ItemTreasureMapDialogController>("treasureMap");
    public override MovieDialog Dialog => Field<MovieDialog>("treasureMapMovie");
    public override IEnumerable<object> Askers => new object[] { stock.Window };
    public override ICollection<string> Done => new[] { "RequestUse", "Send", "CommonNotice" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "LowerCutGlobalY", "IllustGlobalX", "CategoryItems", "FindByUid", "Mesos" };
    protected override Type Spots => typeof(TreasureMapSpot);
    public override Vector2 Corner => new((float)ItemTreasureMapWindow.OriginX, (float)ItemTreasureMapWindow.OriginY);
    protected override IEnumerable<Rect2> Holders()
    {
        yield return new((float)ItemTreasureMapWindow.SlotX, (float)ItemTreasureMapWindow.SlotY, 86, 86);
    }

    public override void Fresh() => stock = new TreasureStock(Tables, Many, static _ => { });
    public override void Open() => Call("ShowTreasureMap", stock.Make());
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("state", C.State.ToString());
        yield return ("target", C.TargetUid.ToString());
        yield return ("maps", C.Items.Count.ToString());
    }

    public override void Server(string what)
    {
        long uid = C.TargetUid;
        switch (what)
        {
            case "costs": stock.Cost(uid); break;
            case "cannot": stock.Cost(uid, -1); break;
            case "gives": stock.Result(uid); break;
            case "fails": stock.Result(uid, ok: false); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over item 0; over item 6; over item 34; out; over submit 0; out; click submit 0; press submit 0; out; release; reopen",
        "click item 6; server costs; over submit 0; press submit 0; out; release; click submit 0; server gives; out; over shown 0; out; click submit 0; out",
        "click item 2; server cannot; click item 3; server costs; click item 4; server costs; out; click submit 0; server fails; out",
        "press item 1; release; server costs; over any shown 0; out; double item 5; server costs; out; key Escape",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "over any item " + r.Next(Many),
        2 or 3 => "click any item " + r.Next(Many),
        4 => "server " + Pick(r, "costs", "costs", "cannot"),
        5 => "click submit 0",
        6 => Pick(r, "out", "over submit 0", "over any shown 0"),
        _ => Pick(r, "server gives", "server fails", "reopen"),
    };
}

/// <summary>The preview of a job beside its instructor's talk. "server job 3" shows the fourth of them.</summary>
public sealed class JobChangeBehaviour : PlacedBehaviour
{
    JobChangeDialogController C => Field<JobChangeDialogController>("jobChange");
    JobChangeDialogController made;
    int[] jobs;
    public override MovieDialog Dialog => Field<MovieDialog>("jobChangeMovie");
    public override IEnumerable<object> Askers => new object[] { made };
    public override ICollection<string> Ignored => new[] { "Unloaded", "SkillData", "SkillName", "Common", "SkillTooltip", "LowerCutGlobalY", "ClientSize" };
    protected override Type Spots => typeof(JobChangeSpot);

    /// <summary>The film runs all the time.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Prepend(new("film", -1, new Rect2((float)JobChangeWindow.FilmX, (float)JobChangeWindow.FilmY,
        (float)JobChangeWindow.FilmWide, (float)JobChangeWindow.FilmHigh), Runs: true));

    public override void Fresh()
    {
        jobs ??= Tables.JobPreviews.DescriptionJobs.Intersect(Tables.JobPreviews.PreviewJobs).OrderBy(j => j).ToArray();
        made = null;
    }

    public override void Open()
    {
        made = (JobChangeDialogController)Call("NewJobChange", jobs[0]);
        made.LowerCutGlobalY = static () => 760;
        Call("ShowJobChange", made);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State() { yield return ("job", C.Job.ToString()); }

    public override void Server(string what)
    {
        if (what.Split(' ') is not ["job", var n]) { base.Server(what); return; }
        int job = jobs[int.Parse(n) % jobs.Length];
        C.Job = job;
        C.ShowDescription(job);
        C.ShowPreview(job);
    }

    public override string[] Script => new[]
    {
        "over skill 0; over skill 1; over skill 2; over skill 3; out; click skill 0; out; reopen",
        "over skill 4; over skill 5; over skill 6; over skill 7; out; press skill 1; out; release; double skill 2; key Escape",
        "server job 1; server job 2; over skill 0; out; server job 3; server job 4; server job 5",
        "server job 6; server job 7; server job 8; server job 9; server job 10; over skill 3; out",
    };

    public override string Wander(Random r) => r.Next(5) switch
    {
        0 or 1 => "over any skill " + r.Next(8),
        2 => "click any skill " + r.Next(8),
        3 => "out",
        _ => Pick(r, "reopen", "server job " + r.Next(jobs.Length)),
    };
}

/// <summary>The job advancement. "server job 3" opens it anew for another job.</summary>
public sealed class ChangeJobBehaviour : PlacedBehaviour
{
    ChangeJobDialogController C => Field<ChangeJobDialogController>("changeJob");
    ChangeJobDialogController made;
    int[] jobs;
    int job;
    public override MovieDialog Dialog => Field<MovieDialog>("changeJobMovie");
    public override IEnumerable<object> Askers => new object[] { made };
    public override ICollection<string> Ignored => new[] { "Unloaded", "SkillData", "SkillName", "SubJob", "SkillTooltip" };
    protected override Type Spots => typeof(ChangeJobSpot);
    /// <summary>The movie covers the stage and centres its band itself.</summary>
    public override bool MovieCovers => true;

    /// <summary>The film runs all the time.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Prepend(new("film", -1, new Rect2((float)(179 + ChangeJobWindow.ContentX), 522, 510, 322), Runs: true));

    /// <summary>The window comes in for a second, and the job's picture glides on behind the two buttons: looked at when that is over.</summary>
    public override bool Ready => Dialog == null || Engine.GetProcessFrames() - opened >= 75;
    ulong opened;

    public override void Fresh()
    {
        jobs ??= ((Ms2.Ui.Skills.ChangeJobTable)Call("ChangeJobs")).Rows.Values.Select(r => r.SubJobCode).ToArray();
        (made, job) = (null, 0);
        Call("AskChangeJobPictures", jobs[0]);      // as the menu does when it offers the window
    }

    public override void Open()
    {
        made = (ChangeJobDialogController)Call("NewChangeJob");
        made.SubJob = () => jobs[job];
        Call("ShowChangeJob", made);
        opened = Engine.GetProcessFrames();
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State() { yield return ("job", C.JobCode.ToString()); }

    public override void Server(string what)
    {
        if (what.Split(' ') is not ["job", var n]) { base.Server(what); return; }
        job = int.Parse(n) % jobs.Length;
        CloseAtOnce();
        Open();
    }

    public override string[] Script => new[]
    {
        "wait 2; over skill 0; over skill 1; over skill 2; over skill 3; out; click skill 0; out; reopen",
        "wait 2; over skill 4; over skill 5; over skill 6; over skill 7; out; press skill 1; out; release; double skill 2; key Escape",
        "wait 2; over change; press change; out; release; click change", "wait 2; double change", "click change",
        "wait 2; over close; press close; out; release; click close", "click close",
        "server job 1; wait 2; over skill 0; out; server job 3; wait 2; server job 6; wait 2; server job 10; wait 2; over skill 7; out",
    };

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 or 1 => "over any skill " + r.Next(8),
        2 => "click any skill " + r.Next(8),
        3 => "out",
        4 => Pick(r, "over any change", "over any close", "click any close", "click any change"),
        _ => Pick(r, "reopen", "server job " + r.Next(jobs.Length)),
    };
}

/// <summary>The story book viewer. "server book 1" is the packet with another book, which an open viewer shows from its first page; the four are
/// one of each kind of paper.</summary>
public sealed class CartoonBehaviour : PlacedBehaviour
{
    CartoonDialogController C => Field<CartoonDialogController>("cartoon");
    int[] books;
    public override MovieDialog Dialog => Field<MovieDialog>("cartoonMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(CartoonSpot);
    /// <summary>The movie's point lies left of and above its paper, on each kind elsewhere.</summary>
    public override Vector2 Corner
    {
        get
        {
            var p = CartoonWindow.PaperOf(Tables.StoryBooks.GetData(C?.Book.BookId ?? 0)?.Type ?? StoryBookTable.Book);
            return new((float)-p.X, (float)-p.Y);
        }
    }

    public override void Fresh()
    {
        var t = Tables.StoryBooks;
        books ??= t.Ids.GroupBy(id => t.GetData(id).Type).Where(g => g.Key != 0).OrderBy(g => g.Key).Select(g => g.OrderByDescending(t.GetMaxPage).ThenBy(id => id).First()).ToArray();
    }

    public override void Open() => Call("StoryBookPacket", books[0]);
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("book", C.Book.BookId.ToString());
        yield return ("page", C.Book.Page.ToString());
    }

    public override void Server(string what)
    {
        if (what.Split(' ') is ["book", var n]) Call("StoryBookPacket", books[int.Parse(n) % books.Length]); else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over next; press next; out; release; click next; over prev; click prev; click prev; out; reopen",
        "over close; press close; out; release; double next; out; double prev; key Pagedown; key Pagedown; key Pageup; key Escape",
        "click next; click next; click next; click next; click next; click next; out; click close",
        "server book 1; over next; click next; out; key Pageup; server book 2; click next; out; server book 3; over next; over prev; over close; out",
        string.Join("; ", Enumerable.Repeat("key Pagedown", 14).Concat(Enumerable.Repeat("key Pageup", 14))),
    };

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 or 1 => "click any next",
        2 => Pick(r, "click any prev", "over any prev", "over any next", "over any close"),
        3 => "out",
        4 => Pick(r, "key Pageup", "key Pagedown"),
        _ => Pick(r, "reopen", "server book " + r.Next(4), "click any close"),
    };
}

/// <summary>The box of a talk's gamble. "server gives 2" is the answer that opens it on two things.</summary>
public sealed class GambleBehaviour : PlacedBehaviour
{
    GambleStock stock;
    GambleDialogController C => Field<GambleDialogController>("gamble");
    public override MovieDialog Dialog => Field<MovieDialog>("gambleMovie");
    public override IEnumerable<object> Askers => new object[] { stock.Window };
    public override ICollection<string> Done => new[] { "SendTalkNext", "ClearReward" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "LowerCutGlobalY", "RewardItems" };
    protected override Type Spots => typeof(GambleSpot);
    public override Vector2 Corner => new(0, (float)GambleWindow.OriginY);

    /// <summary>The lights run all the time, and over the window's edge.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Prepend(new("box", -1, new Rect2(0, 0, (float)GambleWindow.Wide, (float)GambleWindow.High).Grow(8), Runs: true));

    public override void Fresh() => stock = new GambleStock(Tables, static _ => { });
    public override void Open() => Call("ShowGamble", stock.Make());
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("opened", C.Opened.ToString());
        yield return ("answers", C.ResultAnswers.ToString());
        yield return ("shown", C.Shown.Count.ToString());
    }

    public override void Server(string what)
    {
        if (what.Split(' ') is ["gives", var n]) stock.Give(int.Parse(n), money: n != "1");
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "server gives 1; wait 3; over item 0; out; click item 0; key Escape; reopen",
        "server gives 3; wait 4; over item 0; over item 1; over item 2; out; double item 1; out",
        "server gives 2; wait 0.5; server gives 3; wait 4; over item 1; out; server gives 2; wait 3; over item 0; out",
    };

    public override string Wander(Random r) => r.Next(5) switch
    {
        0 or 1 => "over any item " + r.Next(3),
        // until every row has begun: one frame decides whether a row that comes again has its sparks
        2 => $"server gives {1 + r.Next(3)}; wait 1.5",
        3 => "out",
        _ => Pick(r, "wait 1", "wait 3", "reopen"),
    };
}
