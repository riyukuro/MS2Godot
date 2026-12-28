using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The friends window over eight players of each kind.</summary>
public sealed class FriendsBehaviour : BehaviourWindow
{
    CommunityController List => Field<CommunityController>("community");
    CommunityWindow Win => (typeof(MovieDialog).GetField("native", Private)?.GetValue(Dialog) as CommunityWindowHost)?.Window;
    bool gms2;
    CommunityWindow plan;

    public override MovieDialog Dialog => Field<MovieDialog>("communityMovie");
    public override IEnumerable<object> Askers => new object[] { List };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    /// <summary>The marks in a row stand where its texts end.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        await Driver.Seconds(2);
        gms2 = (bool)Call("Gms2Community");
        plan = new CommunityWindow(!gms2);
        Set("community", null);
        Call("ToggleCommunity");
        await Driver.Frames(3);
        List.NearbyPlayers = CommunityWindowDriver.Nearby;
        List.SelfCharacterId = () => 1005;
        List.IsPartyMember = id => id is 1001 or 1003 or 7001;
        CloseAtOnce();
        await Driver.Frames(2);
    }

    public override void Fresh()
    {
        CommunityWindowDriver.Fill(Hud, gms2);
        List.SetTab(CommunityModel.Nearby);
    }

    public override void Open() => Call("OpenCommunity");
    public override void CloseAtOnce() { if (Dialog != null) List.CloseAtOnce(); }

    static Rect2 Box(ChatRect r) => new((float)r.X, (float)r.Y, (float)r.W, (float)r.H);
    static Vector2 Mid(ChatRect r) => new((float)(r.X + r.W / 2), (float)(r.Y + r.H / 2));

    public override Rect2 Area => new(0, 0, (float)plan.Width, (float)CommunityWindow.Height - 10);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            yield return new("close", -1, Box(plan.Close));
            yield return new("add", -1, Box(plan.Add));
            yield return new("title edge", -1, new(0, 48, (float)plan.Width, 12), Runs: true);   // the light runs along the title, down to the tabs
            for (int i = 0; i < plan.Model.TabCount; i++) yield return new("tab", i, Box(plan.TabRect(i)));
            yield return new("count", -1, Box(plan.CountRect));
            yield return new("scroll bar", -1, Box(plan.ScrollRect));
            for (int i = 0; i < CommunityWindow.ShownRows; i++)
            {
                var (x, y) = plan.RowAt(i);
                if (plan.Model.Tab >= 3) yield return new("note", i, Box(new(x + plan.MemoRect.X, y + plan.MemoRect.Y, plan.MemoRect.W, plan.MemoRect.H)), Lit: true);
                yield return new("row", i, new((float)x, (float)y, (float)plan.List.W, (float)CommunityWindow.RowHeight));
            }
            yield return new("title", -1, new(0, 0, (float)plan.Width, 54), Runs: true);   // a light runs along it
        }
    }

    Vector2 InRow(int row, ChatRect r) { var (x, y) = plan.RowAt(row); return new Vector2((float)x, (float)y) + Mid(r); }
    CommunityRow Row(int shown) => Win is { } w && w.Scroll.First + shown < w.Model.RowCount ? w.Model.Rows[w.Scroll.First + shown] : null;

    public override Vector2 Place(string kind, int i) => kind switch
    {
        "close" => Mid(plan.Close),
        "add" => Mid(plan.Add),
        "tab" => Mid(plan.TabRect(i)),
        "count" => Mid(plan.CountRect),
        "bar" => new(250, 20),
        "row" => InRow(i, new ChatRect(330, 62, 10, 6)),      // beside the trophies, the marks and the buttons
        "picture" => InRow(i, new ChatRect(20, 20, 60, 60)),
        "visit" => InRow(i, plan.VisitRect(Row(i)?.Waiting == true)),
        "cancel" => InRow(i, plan.CancelRect),
        "accept" => InRow(i, plan.AcceptRect),
        "decline" => InRow(i, plan.DeclineRect),
        "memo" => InRow(i, plan.MemoRect),
        "trophy" => InRow(i, (Win ?? plan).TrophyRect(i)),
        "friend mark" => InRow(i, (Win ?? plan).FriendRect(i)),
        "party mark" => InRow(i, (Win ?? plan).PartyRect(i)),
        "arrow up" => new((float)plan.ScrollRect.X + 12, (float)plan.ScrollRect.Y + 10),
        "arrow down" => new((float)plan.ScrollRect.X + 12, (float)(plan.ScrollRect.Y + plan.ScrollRect.H) - 10),
        "thumb" => new((float)plan.ScrollRect.X + 12, (float)(Win?.Scroll.ThumbY ?? plan.ScrollRect.Y + 30) + 20),
        "track" => new((float)plan.ScrollRect.X + 12, (float)(plan.ScrollRect.Y + plan.ScrollRect.H * (i < 0 ? 90 : i) / 100)),
        _ => throw new ArgumentException("no part " + kind),
    };

    public override IEnumerable<(string, string)> State()
    {
        if (List is not { } c || Dialog == null) yield break;
        yield return ("tab", c.Tab.ToString());
    }

    BuddyBook Book => (BuddyBook)Call("CommunityBook");

    public override void Server(string what)
    {
        string[] a = what.Split(' ');
        long id = a.Length > 1 ? long.Parse(a[1]) : 0;
        string name = Book.FindById(id)?.Name ?? "";
        switch (a[0])
        {
            case "accepted": Book.Apply(new BuddyMessage(3) { Id = id, Name = name }); break;
            case "declined": Book.Apply(new BuddyMessage(4) { Id = id }); break;
            case "unblocked": Book.Apply(new BuddyMessage(6) { Id = id }); break;
            case "removed": Book.Apply(new BuddyMessage(7) { Id = id, Name = name }); break;
            case "agreed": Book.Apply(new BuddyMessage(11) { Id = id }); break;
            case "cancelled": Book.Apply(new BuddyMessage(17) { Id = id }); break;
            case "memo": Book.Apply(new BuddyMessage(10) { Id = id, Name = name, Memo = "Another note" }); break;
            case "request":
                Book.Apply(new BuddyMessage(9) { Entries = new[] { new BuddyInfo { Id = 390, CharacterId = 2900, AccountId = 2900, Name = "Newcomer", Level = 20, JobCode = 10, Received = true, Message = "Hello" } } });
                break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over tab 2; over tab 3; over add; over count; over close; over row 1; over visit 0; over trophy 0; over party mark 1; over friend mark 3; over picture 0; out",
        "click tab 1; over visit 0; over trophy 0; over cancel 1; click tab 2; over accept 0; over decline 0; click tab 3; over memo 0; over memo 1; click tab 0; out; click tab 2; reopen",
        "click tab 1; wheel row 2 -1; wheel row 2 -5; wheel row 2 1; wheel tab 0 -1; click tab 2; click tab 1; click track 60; click track 5; press arrow down; release; click arrow up; out",
        "click tab 1; pull thumb by 0,300; reopen",
        "click visit 0; click add; click tab 1; click visit 0; click cancel 1; click row 0; double row 0; click trophy 0; click picture 0; out",
        "right row 0; right row 1; click tab 1; right row 0; right picture 2; shift-click row 0; click tab 2; right row 0; click tab 3; right row 0; out",
        "click tab 2; click accept 0; server accepted 301; click decline 0; server declined 302; click tab 1; out",
        "click tab 3; click memo 0; type ab; key Enter; server memo 401; click memo 1; type xyz; click row 3; click memo 1; type q; key Enter; click tab 0",
        "click tab 3; click memo 0; type abc; click tab 1; click tab 3; click memo 2; key Home; type z; key End; key Backspace; wheel row 2 -1; key Enter; out",
        "click tab 1; server removed 201; server agreed 202; server cancelled 206; server request; click tab 2; wheel row 2 -5; out",
        "press visit 0; over visit 1; over visit 0; release; press close; over row 2; release; press tab 1; over tab 2; release; out",
        "click tab 3; click memo 1; type xyz; key Escape",
        "key Escape; reopen; click close; reopen; pull bar by 80,40; pull bar by -900,0; reopen",
    };

    public override string Wander(Random r)
    {
        string row = r.Next(6).ToString();
        return r.Next(16) switch
        {
            0 or 1 or 2 => "click tab " + r.Next(4),
            3 or 4 => "wheel row " + row + " " + Pick(r, "-1", "-3", "2", "6"),
            5 => "click memo " + row,
            6 => Pick(r, "type ab", "key Enter", "key Home", "key Backspace"),
            7 => "click " + Pick(r, "visit ", "cancel ", "accept ", "decline ") + row,
            8 => "right row " + row,
            9 => "click " + Pick(r, "add", "arrow up", "arrow down", "track 5", "track 95", "track 50"),
            10 or 11 => "over " + Pick(r, "visit " + row, "trophy " + row, "tab 1", "memo " + row, "add", "count"),
            12 => "pull thumb by 0," + Pick(r, "60", "-60", "400"),
            13 => Pick(r, "press visit " + row, "press tab 2", "release", "out"),
            14 => "server " + Pick(r, "request", "removed 203", "agreed 206", "declined 304", "memo 403"),
            _ => Pick(r, "reopen", "out"),
        };
    }
}
