using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The quest journal over a log that was played for a while: quests in every state, with every button.</summary>
public sealed class QuestBehaviour : BehaviourWindow
{
    const int PlayerLevel = 45;
    static readonly string[] EveryButton = { "giveup", "gotoNpc", "gotoDungeon", "gotoReEntry", "gotoDispatch", "partyFind", "partyFindCancel" };
    QuestDialogController Log => Field<QuestDialogController>("questLogSide");
    QuestWindow Win => Log?.Native as QuestWindow;
    QuestTable table;

    public override MovieDialog Dialog => Field<MovieDialog>("questLog");
    public override IEnumerable<object> Askers => new object[] { Log };
    public override ICollection<string> Done => new[] { "Options", "BoxWaits", "HasLocalPlayer", "Guide" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    /// <summary>The pane's buttons stand where the quest's text ends and as many as it has.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        CharacterFolder.Shot = new CharacterFolder(1, 2);
        await Driver.Seconds(2);
        table = (QuestTable)Call("SessionQuestTable");
    }

    public override void Fresh()
    {
        CharacterFolder.Shot.Delete("QuestDialog.xml");
        Log?.Log.ClearFlags();
        Set("questLogSide", null);
        (GameOptions.Etc.DisplayEpicQuest, GameOptions.Etc.DisplayWorldQuestV2, GameOptions.Etc.DisplayRepeatQuest) = (true, true, true);
        fresh = true;
    }

    bool fresh;

    public override void Open()
    {
        Call("OpenQuestLog", 0);
        if (!fresh) return;         // reopened: with what the controller kept
        fresh = false;
        Log.Log.State = QuestShotState.Played(table, PlayerLevel);
        Log.Log.Pinned.Clear();     // the quests marked new are kept from the start of the game
        Log.Detail.Buttons = (_, q) => EveryButton.Skip(q.Id % 7).Take(q.Id % 4).ToArray();
        (Log.OpenTab, Log.OpenSubTab) = (0, 1);
        Call("OpenQuestLog", 0);
    }

    public override void CloseAtOnce() { if (Dialog != null) Log.CloseAtOnce(); }

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);
    static Vector2 Middle((double X, double Y, double Width, double Height) b) => At(b.X + b.Width / 2, b.Y + b.Height / 2);

    public override Rect2 Area => Box(0, 0, QuestWindow.Width, QuestWindow.Height);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            Rect2 Of(QuestSpot s) { var b = QuestWindow.Box(s); return Box(b.X, b.Y, b.Width, b.Height); }
            yield return new("close", -1, Of(QuestSpot.Close));
            yield return new("web guide", -1, Of(QuestSpot.WebGuide));
            yield return new("options", -1, Of(QuestSpot.Settings));
            // the search field is the native window's own; its rim reaches into the tabs' boxes
            yield return new("search", -1, Box(QuestWindow.SearchX, QuestWindow.SearchY - 8, QuestWindow.SearchWidth + 10, QuestWindow.SearchHeight + 8));
            for (int i = 0; i < 4; i++) yield return new("tab", i, Box(QuestWindow.TabX + i * QuestWindow.TabStep, QuestWindow.TabY, QuestWindow.TabWidth, QuestWindow.TabHeight));
            for (int i = 0; i < 4; i++) yield return new("list tab", i, Box(QuestWindow.SubX, QuestWindow.SubY + i * QuestWindow.SubStep, QuestWindow.SubWidth, QuestWindow.SubStep));
            yield return new("options panel", -1, Box(QuestWindow.PanelX, QuestWindow.PanelY, QuestWindow.PanelWidth, 11));
            yield return new("filter", -1, Box(QuestWindow.FilterTextX, QuestWindow.FilterY, QuestWindow.FilterX + QuestWindow.FilterSize - QuestWindow.FilterTextX, QuestWindow.FilterSize));
            var canvas = Canvas<QuestCanvas>();
            for (int i = 0; i < QuestWindow.ShownRows; i++)
            {
                double y = QuestWindow.ListY + i * QuestWindow.RowHeight;
                yield return new("check", i, Box(QuestWindow.ListX + QuestWindow.CheckX, y + QuestWindow.CheckY, QuestWindow.CheckSize, QuestWindow.CheckSize));
                yield return new(canvas?.NameIsLong(i) == true ? "long row" : "row", i, Box(QuestWindow.ListX, y, QuestWindow.RowWidth, QuestWindow.RowHeight));
            }
            yield return new("list bar", -1, Box(QuestWindow.ListBarX, QuestWindow.ListBarY, QuestWindow.ListBarWidth, QuestWindow.ListTrack + 2 * QuestWindow.ListArrow));
            yield return new("head", -1, Box(QuestWindow.HeadX, QuestWindow.HeadY, 420, QuestWindow.ViewY - QuestWindow.HeadY));
            yield return new("detail bar", -1, Box(QuestWindow.DetailBarX, QuestWindow.ViewY, QuestWindow.DetailBarWidth, QuestWindow.WholeView));
            for (int i = 0; canvas != null && i < Win.Actions.Count; i++)
                if (canvas.ActionIsLong(i)) yield return new("long action", i, Box(Win.ActionX(i), QuestWindow.ActionY, QuestWindow.ActionWidth, QuestWindow.ActionHeight));
            yield return new("actions", -1, Box(QuestWindow.ViewX, QuestWindow.ActionY, QuestWindow.ViewWidth, QuestWindow.ActionHeight));
            yield return new("detail", -1, Box(QuestWindow.ViewX, QuestWindow.ViewY, QuestWindow.ViewWidth, QuestWindow.WholeView));
            yield return new("title", -1, new(0, 0, (float)QuestWindow.Width, (float)QuestWindow.BarHeight), Runs: true);   // a light runs along it
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        double row = QuestWindow.ListY + (i + .5) * QuestWindow.RowHeight;
        switch (kind)
        {
            case "close": return Middle(QuestWindow.Box(QuestSpot.Close));
            case "options": return Middle(QuestWindow.Box(QuestSpot.Settings));
            case "options ok": return Middle(QuestWindow.Box(QuestSpot.SettingOk));
            case "option": return At(QuestWindow.BoxX + 14, QuestWindow.BoxY + (i + .5) * QuestWindow.BoxStep);
            case "option text": return At(QuestWindow.BoxX + 80, QuestWindow.BoxY + (i + .5) * QuestWindow.BoxStep);
            case "tab": return At(QuestWindow.TabX + i * QuestWindow.TabStep + 62, QuestWindow.TabY + 16);
            case "list tab": return At(QuestWindow.SubX + 68, QuestWindow.SubY + (i + .5) * QuestWindow.SubStep);
            case "filter": return At(QuestWindow.FilterX + 11, QuestWindow.FilterY + 11);
            case "filter text": return At(QuestWindow.FilterTextEnd - 20, QuestWindow.FilterY + 11);
            case "row": return At(QuestWindow.ListX + 190, row);
            case "check": return At(QuestWindow.ListX + QuestWindow.CheckX + 11, row);
            case "list up": return At(QuestWindow.ListBarX + 12, QuestWindow.ListBarY + 12);
            case "list down": return At(QuestWindow.ListBarX + 12, QuestWindow.ListBarY + QuestWindow.ListTrack + 38);
            // the thumb is half the track high
            case "list thumb": return At(QuestWindow.ListBarX + 12, QuestWindow.ListBarY + QuestWindow.ListArrow + 100);
            case "list track": return At(QuestWindow.ListBarX + 12, QuestWindow.ListBarY + QuestWindow.ListArrow + QuestWindow.ListTrack * (i < 0 ? 95 : i) / 100);
            case "head": return At(QuestWindow.HeadX + 180, QuestWindow.HeadY + 30);
            case "detail": return At(QuestWindow.ViewX + 330, QuestWindow.ViewY + 12);
            case "detail up": return At(QuestWindow.DetailBarX + 11, QuestWindow.ViewY + 11);
            case "detail down": return At(QuestWindow.DetailBarX + 11, QuestWindow.ViewY + (Win?.View ?? QuestWindow.WholeView) - 11);
            case "detail thumb": return At(QuestWindow.DetailBarX + 11, QuestWindow.ViewY + QuestWindow.DetailArrow + 60);
            case "action": return At((Win is { Actions.Count: > 0 } w ? w.ActionX(i % w.Actions.Count) : 744) + 53, QuestWindow.ActionY + 21);
            case "goal item": return OnDetail(QuestSpot.Goal, i);
            case "reward": return OnDetail(QuestSpot.Reward, i);
            case "title": return At(400, 28);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    /// <summary>The middle of an item of the pane, as far as it is in sight; the pane's corner when there is none.</summary>
    Vector2 OnDetail(QuestSpot part, int i)
    {
        if (Win is { } w)
            for (double y = QuestWindow.ViewY + 6; y < QuestWindow.ViewY + w.View - 6; y += 10)
                for (double x = QuestWindow.ViewX + 10; x < QuestWindow.ViewX + QuestWindow.ViewWidth; x += 10)
                    if (w.HitTest(x, y) == new QuestHit(part, i) && w.HitTest(x + 20, y) == new QuestHit(part, i)) return At(x + 20, y);
        return Place("detail", -1);
    }

    public override IEnumerable<(string, string)> State()
    {
        if (Log is not { } c || Dialog == null) yield break;
        yield return ("tab", c.GetTab().ToString());
        yield return ("list tab", c.GetSubTab().ToString());
        yield return ("quest", c.GetSelectedID().ToString());
        var etc = GameOptions.Etc;
        yield return ("options", $"{etc.DisplayEpicQuest} {etc.DisplayWorldQuestV2} {etc.DisplayRepeatQuest}");
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "progress": Log.OnQuestProgress(Log.GetSelectedID()); break;
            case "tracking": Log.OnQuestTracking(); break;
            case "removed": Log.OnQuestRemoved(); break;
            case "accepted": if (Log.Log.State.Records.FirstOrDefault() is { } q) Log.OnQuestAccepted(q.Id); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over row 0; over row 1; over check 1; over row 5; over tab 1; over tab 2; over list tab 0; over list tab 2; over filter; over filter text; over options; over list up; over list down; over list thumb; over head; over detail; over action 0; over close; out",
        "click row 1; click row 1; click row 2; click row 5; double row 3; right row 3; shift-click row 4; click check 1; click check 1; click check 3; out",
        "click tab 1; click row 0; click row 0; click row 1; click tab 2; click filter; click filter text; click filter; click tab 3; click row 0; click tab 0; out",
        "click list tab 0; click row 2; click list tab 2; click row 1; click list tab 3; click list tab 1; click tab 1; click tab 0; out",
        "click list tab 3; wheel row 3 -1; wheel row 3 -5; wheel row 3 2; click list down; click list down; click list up; pull list thumb by 0,120; click list track 95; click list track 5; press list down; over list thumb; release; out",
        "click row 1; wheel detail -1; wheel detail -4; click detail down; click detail up; pull detail thumb by 0,60; over reward 0; over goal item 0; wheel detail 9; click reward 0; click head; out",
        "click row 1; click action 0; click row 2; click action 0; click action 1; click row 3; click action 1; press action 0; out; release",
        "click options; over option 0; click option 0; click option text 1; click options; click options; click option 2; click options ok; click options; click row 1; click options ok; out",
        "click tab 2; click row 1; click close; reopen; key Escape; reopen; pull title by 80,50; pull title by -900,0; reopen",
        "click row 1; server progress; server tracking; server accepted; out",
        "click row 1; server removed",
    };

    public override string Wander(Random r)
    {
        string row = "row " + r.Next(15), tab = "tab " + r.Next(4), sub = "list tab " + r.Next(4), box = "check " + r.Next(15);
        string bar = Pick(r, "list up", "list down", "list track 95", "list track 5", "detail up", "detail down");
        string small = Pick(r, "filter", "options", "option " + r.Next(4), "options ok", "action " + r.Next(3), "reward " + r.Next(6), "head");
        return r.Next(18) switch
        {
            0 or 1 or 2 or 3 => "click " + row,
            4 => "click " + box,
            5 or 6 => "click " + tab,
            7 or 8 => "click " + sub,
            9 or 10 => "click " + small,
            11 => "click " + bar,
            12 => "wheel " + Pick(r, "row 3", "detail", "list thumb") + " " + Pick(r, "-1", "-3", "2", "-20", "20"),
            13 => "over " + Pick(r, row, box, tab, sub, small, "close"),
            14 => Pick(r, "double ", "right ", "shift-click ") + Pick(r, row, tab),
            15 => Pick(r, "press " + row, "press " + bar, "release", "out"),
            16 => Pick(r, "pull list thumb by 0,80", "pull detail thumb by 0,-40", "pull list thumb by 0,-300"),
            _ => Pick(r, "reopen", "server progress", "server removed", "server tracking"),
        };
    }
}
