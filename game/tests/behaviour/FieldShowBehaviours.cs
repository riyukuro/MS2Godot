using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>What plays over the field by itself: the server says what, and the mouse passes through it.</summary>
public abstract class FieldShowBehaviour : BehaviourWindow
{
    protected abstract string MovieField { get; }
    public override MovieDialog Dialog => Field<MovieDialog>(MovieField);

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(1);
    }

    public override void Fresh() { }

    /// <summary>What shows it: it stands from the start, so the option takes hold of it at once and not with the next open.</summary>
    protected abstract UiController Shows { get; }
    public override IEnumerable<object> Askers => new object[] { Shows };
    public override bool Drawn => Shows.PartHost != null;
    public override async Task Settle()
    {
        Call("ShowNativeParts");
        await PassFirst();
    }

    /// <summary>The first banner of a movie that was loaded just now stays unseen, all of it or while it comes up.</summary>
    async Task PassFirst()
    {
        Open();
        Driver.Listen();
        await Driver.Frames(30);
        CloseAtOnce();
        await Driver.Frames(60);
    }

    public override IEnumerable<WindowPart> Parts { get { yield return new("banner", -1, Area); } }
    public override Vector2 Place(string kind, int index) => kind == "banner" ? Area.GetCenter() : throw new ArgumentException("no part " + kind);
}

/// <summary>The banner of an alliance: quests are taken and handed in, one at a time and several at once.</summary>
public sealed class FameBannerBehaviour : FieldShowBehaviour
{
    FameContentsNotifyController c;
    int[] alliances;

    protected override string MovieField => "fameNotifyMovie";
    protected override UiController Shows => c;
    public override ICollection<string> Ignored => new[] { "QuestAlliance", "QuestType", "TickMs", "LoadMovie", "UnloadMovie" };

    public override async Task Prepare()
    {
        await base.Prepare();
        c = (FameContentsNotifyController)typeof(HudScene).GetProperty("FameNotify")!.GetValue(Hud);
        c.QuestAlliance = static id => (int)id;
        alliances = Field<UiModel>("hudModel").Tables.Fame.AllianceIds.ToArray();
    }

    public override void Open() => c.QueueOpening(alliances[0]);
    public override void CloseAtOnce()
    {
        ((LinkedList<(int, bool)>)typeof(FameContentsNotifyController).GetField("list", Private)!.GetValue(c))!.Clear();
        c.Hide();
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "done": c.QueueEnding(alliances[1]); break;
            case "many": foreach (int a in alliances.Take(2)) { c.QueueOpening(a); c.QueueEnding(a); } break;
            case "leaves": c.Hide(); break;             // the field is left, and another one stands
            case "enters": c.OnFadeInComplete(); break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(-420, -220, 840, 460);
    /// <summary>The movie puts the banner there itself, and stands at the corner of the stage.</summary>
    public override Vector2 Corner => new(-961, -411);
    public override IEnumerable<(string, string)> State()
    {
        yield return ("waiting", string.Join(" ", c.Pending));
        yield return ("shown", (Dialog != null).ToString());
    }

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server done",
        "server many",
        "server leaves; server enters; server done; reopen",
    };

    public override string Wander(Random r) => Pick(r, "over banner", "click banner", "server done", "server many", "server leaves", "server enters");
}

/// <summary>The effect of a new job rank.</summary>
public sealed class JobEffectBehaviour : FieldShowBehaviour
{
    static readonly MethodInfo show = typeof(HudScene).GetMethod("ShowChangeJobEffect", Private);

    protected override string MovieField => "changeJobEffectMovie";
    protected override UiController Shows => Field<ChangeJobEffectController>("changeJobEffect");
    public override IEnumerable<object> Askers => Shows is { } shows ? [shows] : [];
    /// <summary>It is only there while it plays: after it, what the next one would be.</summary>
    public override bool Drawn => Shows is { } shows ? shows.PartHost != null : !Settings.OriginalInventory;
    public override ICollection<string> Ignored => new[] { "SubJob", "TickMs" };

    /// <summary>Each one has a controller of its own, which begins by the PC's clock.</summary>
    void Rank(int job)
    {
        show.Invoke(Hud, new object[] { job });
        FrameClock.Give(Shows);
        (Shows as ChangeJobEffectController)?.Native?.Step(seen: false);
    }
    public override async Task Prepare()
    {
        await base.Prepare();
        Rank(101);
    }

    public override void Open() => Rank(101);
    public override void CloseAtOnce() => Call("DropChangeJobEffect");

    public override void Server(string what)
    {
        if (what.StartsWith("rank ")) Rank(int.Parse(what[5..]));
        else base.Server(what);
    }

    public override Rect2 Area => new(-420, -200, 840, 420);
    /// <summary>It moves from its first frame to its last, so a picture taken here says nothing. notice_look compares every frame.</summary>
    public override IEnumerable<WindowPart> Parts => [new("banner", -1, Area, Runs: true)];
    public override IEnumerable<(string, string)> State()
    {
        yield return ("shown", (Dialog != null).ToString());
    }

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server rank 301",
        "server rank 501; server rank 1101; reopen",
    };

    public override string Wander(Random r) => Pick(r, "over banner", "click banner", "server rank 101", "server rank 301", "server rank 901");
}

/// <summary>What introduces a round and shows its result.</summary>
public sealed class IntroduceBehaviour : FieldShowBehaviour
{
    const int Long = 600_000;
    EventIntroduceController c;
    bool results;

    protected override string MovieField => "eventIntroduceMovie";
    protected override UiController Shows => c;
    public override ICollection<string> Ignored => new[] { "TickMs" };

    public override async Task Prepare()
    {
        await base.Prepare();
        c = Field<EventIntroduceController>("eventIntroduce");
        results = LobbyFeatures.RegionOf(Field<UiAssets>("assets").Packs) != 2;        // the global movie shows none
    }

    public override void Open() => c.OnFight(Long);
    public override void CloseAtOnce() => c.OnFight(0);

    public override void Server(string what)
    {
        switch (what)
        {
            case "round": c.OnRound(3, Long); break;
            case "tenth": c.OnRound(10, Long); break;
            case "final": c.OnFinalRound(Long); break;
            case "fight": c.OnFight(Long); break;
            case "win": c.OnWin(Long); break;
            case "lose": c.OnLose(Long); break;
            case "draw": c.OnDraw(Long); break;
            case "perfect": c.OnPerfect(Long); break;
            case "over": c.OnFight(300); break;
            case "none": c.OnRound(4, 0); break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(-480, -270, 960, 540);

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server round; server tenth; server final; server over; server round",
        "server none; reopen; server fight; server over",
        results ? "server win; server lose; server draw; server perfect; server over" : "server round; server none",
    };

    public override string Wander(Random r) => "server " + Pick(r, "round", "tenth", "final", "fight", "over", "none");
}

/// <summary>The banner of a mass event, its count and its row of rounds.</summary>
public sealed class MassEventBehaviour : FieldShowBehaviour
{
    const int Long = 600_000;
    MassiveEventController c;

    protected override string MovieField => "massiveEventMovie";
    protected override UiController Shows => c;
    public override ICollection<string> Ignored => new[] { "NowMs", "ClientSize", "Text", "EventIntroduce" };

    public override async Task Prepare()
    {
        await base.Prepare();
        c = Field<MassiveEventController>("massiveEvent");
    }

    public override void Open() => c.ShowMessage(6, "The gate opens soon.", Long);
    public override void CloseAtOnce()
    {
        typeof(MassiveEventController).GetField("remain", Private)!.SetValue(c, 0);      // the seconds run on behind what hides them
        c.ClearStage();
        c.HidePanel();
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "lines": c.ShowMessage(6, "The gate opens soon.\\nGather at the fountain.\\nGood luck!", Long); break;
            case "win": c.ShowMessage(2, "Your team has won", Long); break;
            case "lose": c.ShowMessage(1, "Your team has lost", Long); break;
            case "brief": c.ShowMessage(6, "Only for a moment", 400); break;
            case "count": c.ShowStepMessage("The next round begins.", 2, 3, 1); break;
            case "hide": c.HidePanel(); break;
            case "rounds": c.SetStage(3, 10, 1, 0); break;
            case "round": c.SetStage(4, 10, 1, 0); break;
            case "no rounds": c.ClearStage(); break;
            case "result opens": c.SetShown(false); break;
            case "result closes": c.SetShown(true); break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(560, 230, 800, 640);

    public override IEnumerable<(string, string)> State()
    {
        yield return ("rounds", c.StageShown.ToString());
        yield return ("count", c.Remaining.ToString());
    }

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server lines; server win; server lose; server hide; server brief",
        "server rounds; server round; server hide; server no rounds; reopen; server win",
        "server count; server lose; server result opens; server lines; server result closes",
    };

    public override string Wander(Random r) => "server " + Pick(r, "lines", "win", "lose", "brief", "hide", "rounds", "round", "no rounds");
}
