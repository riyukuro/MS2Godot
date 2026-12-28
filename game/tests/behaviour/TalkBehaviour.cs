using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The talk with an npc: its pages, choices, quests and rewards. The dialog is made as the game's talk makes it, without
/// the npc; the keys that reach a talk through the game and not through the window are given as answers ("server key down").</summary>
public sealed class TalkBehaviour : BehaviourWindow
{
    TalkCinematicController talk;
    MovieDialog dialog;
    NativeWindowArt art;
    GameTables tables;
    UiAssets assets;
    string kind = "text";

    TalkWindow Win => talk?.Native as TalkWindow;

    public override MovieDialog Dialog => dialog;
    public override IEnumerable<object> Askers => new object[] { talk };
    /// <summary>What the port tells itself of a page's course.</summary>
    public override ICollection<string> Ignored => new[] { "LoadComplete", "LeaveForField", "PageStarted", "PageTextShown", "PageShown", "TalkReset", "CloseComplete" };
    /// <summary>The choices and rewards stand under the text.</summary>
    public override bool PlacesMove => true;
    public override bool Ready => talk is not { Talking: true } || talk.IsLoaded && talk.IsTalkComplete;

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        tables = Field<UiModel>("hudModel").Tables;
        assets = Field<UiAssets>("assets");
        var started = NativeWindowArt.Start(assets, TalkCanvas.Movie, TalkCanvas.Ask);
        for (int i = 0; i < 2400 && !started.IsCompleted; i++) await Driver.Frames(1);
        art = NativeWindowArt.Finish(started, assets, TalkCanvas.Movie, TalkCanvas.Ask);
    }

    public override void Fresh() => kind = "text";

    bool ImageExists(string path)
    {
        const string folder = "resource/image/";
        int at = path.IndexOf(folder, StringComparison.OrdinalIgnoreCase);
        return at >= 0 && assets.Packs.Exists("Resource/Image", path[(at + folder.Length)..].ToLowerInvariant());
    }

    // ---- the pages

    const string Words = "You have come at the right time. The road to the harbour is closed,\nand nobody has heard from the lighthouse since the storm.";
    static readonly string Long = string.Join("\n", Enumerable.Range(1, 9).Select(i => $"Line {i} of a letter that is longer than the window is high."));
    static readonly string[] Three = { "Yes, tell me more.", "No.", "Who are you?" };
    static readonly string[] Eight = { "Yes, tell me more.", "No.", "Who are you?", "Four", "Five", "Six", "Seven", "Eight" };
    static readonly int[] RewardIds = { 20000001, 11300001, 20300001, 30000001 };

    static TalkCinematicController.TalkContent WordPage(string words, string[] choices)
    {
        var page = new TalkCinematicController.TalkContent { Script = words, QuestId = 5 };
        foreach (string c in choices) page.Distractors.Add((c, true));
        return page;
    }

    /// <summary>A page and its buttons; what the controller has to know for it is set first.</summary>
    (TalkCinematicController.TalkContent Page, int Buttons) PageOf(string what)
    {
        switch (what)
        {
            case "text": return (WordPage(Words, Array.Empty<string>()), 4);
            case "long": return (WordPage(Long, Array.Empty<string>()), 4);
            case "choices": return (WordPage("One\nTwo", Three), 9);
            case "many": return (WordPage("One\nTwo", Eight), 9);
            case "quests": return (WordPage("What brings you here?", Array.Empty<string>()), 5);
            case "accept": return (WordPage(Words, Array.Empty<string>()), 6);
            case "complete": return (WordPage(Words, Array.Empty<string>()), 7);
            case "reward":
                talk.Reward.Meso = 99;
                talk.Reward.Merat = 5;
                talk.Reward.Items.Clear();
                foreach (int id in RewardIds)
                    if (Item.Create(tables.Items, id, 1) is { } item) { item.Count = 25; talk.Reward.Items.Add(item); }
                return (new() { Script = "One", OpenTalkReward = true }, 3);
            default: throw new ArgumentException("no page " + what);
        }
    }

    public override void Open()
    {
        CloseAtOnce();
        var window = Hud.GetWindow();
        var (width, height, scale) = UiScale.ClientSize(window);
        talk = new TalkCinematicController
        {
            Talking = true, TalkNpcId = 1, NpcName = _ => "Harbour Master", NpcIllust = _ => "", FileExists = ImageExists,
            ClientWidth = width, ClientHeight = height, MovieScale = scale, TextPercent = () => Settings.TextSize,
            Flags = 1 | 2 | 8,
            QuestOf = q => new("Quest " + q, 10, q == 2 ? "_epic" : ""),
            QuestStateString = q => q == 3 ? 0x5db : q == 2 ? 0x5da : 0x5d9,
            QuestRewardOf = _ => new() { Exp = 1234567, Meso = 8900, Karma = 3, Lu = 4 },
        };
        talk.QuestIds.AddRange(new[] { 1, 2, 3 });
        (talk.Content, talk.ButtonSet) = PageOf(kind);
        talk.SendNext += _ => { };
        talk.SendEnd += () => { };
        var model = TalkCinematicController.FieldModel(tables, "Player", 50, new UiModel(tables).Player.JobGroup);
        var size = (Vector2)ScreenMode.PixelSize(window);
        if (Settings.OriginalInventory) dialog = new MovieDialog(assets, talk, model, size);
        else
        {
            var host = new TalkWindowHost(talk);
            dialog = new MovieDialog(assets, talk, model, size, native: host);
            dialog.View.ShowNative(new TalkCanvas(host, assets, art, dialog.View.ResolveImage, what => GD.PushError("the talk's canvas lacks " + what)));
        }
        Field<Node>("uiRoot").AddChild(dialog);
    }

    public override void CloseAtOnce()
    {
        if (dialog == null) return;
        dialog.Host.Unload();
        dialog.QueueFree();
        dialog = null;
    }

    // ---- where things are

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);

    /// <summary>The window at the bottom; the faces and pictures above it only move by themselves.</summary>
    public override Rect2 Area => Box(0, 825, 1920, 375);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            yield return new("name", -1, Box(TalkWindow.NameX, TalkWindow.NameY, TalkWindow.NameWidth, TalkWindow.NameHeight));
            yield return new("scroll bar", -1, Box(TalkWindow.ScrollX, TalkWindow.ScrollY, TalkWindow.ScrollWidth, TalkWindow.ViewHeight + 8));
            yield return new("next", -1, Box(TalkWindow.NextX, TalkWindow.ButtonY, TalkWindow.ButtonWidth, TalkWindow.ButtonHeight), true);
            yield return new("end", -1, Box(TalkWindow.EndBesideX, TalkWindow.ButtonY, TalkWindow.ButtonWidth, TalkWindow.ButtonHeight), true);
            for (int i = 0; i < TalkWindow.ShownRows; i++)
                yield return new("line", i, Box(TalkWindow.ViewX, TalkWindow.ViewY + i * TalkWindow.RowHeight, TalkWindow.ViewWidth, TalkWindow.RowHeight));
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        var w = Win;
        switch (kind)
        {
            case "next": return At(TalkWindow.NextX + 84, TalkWindow.ButtonY + 38);
            case "end": return At((w?.EndX ?? TalkWindow.EndBesideX) + 84, TalkWindow.ButtonY + 38);
            case "choice":
                // a choice the list does not show now is not there to click
                double y = (w?.ChoiceY(i) ?? 0) + TalkWindow.RowHeight / 2;
                return y > TalkWindow.ViewY && y < TalkWindow.ViewY + TalkWindow.ViewHeight ? At(TalkWindow.TextX + 200, y) : At(700, 850);
            case "item":
                if (w == null || i >= w.ItemCount) return At(700, 850);
                var (x, top) = w.ItemPlace(i);
                return At(x + TalkWindow.SlotSize / 2, top + TalkWindow.SlotSize / 2);
            case "line": return At(TalkWindow.TextX + 80, TalkWindow.ViewY + (i + .5) * TalkWindow.RowHeight);
            case "name": return At(TalkWindow.NameX + 60, TalkWindow.NameY + 30);
            case "panel": return At(150, 1100);
            case "scroll up": return At(TalkWindow.ScrollX + 12, TalkWindow.ScrollY + 12);
            case "scroll down": return At(TalkWindow.ScrollX + 12, TalkWindow.ScrollY + TalkWindow.ScrollArrow + TalkWindow.ScrollTrack + 12);
            case "scroll track": return At(TalkWindow.ScrollX + 12, TalkWindow.ScrollY + TalkWindow.ScrollArrow + TalkWindow.ScrollTrack * (i < 0 ? 95 : i) / 100);
            case "thumb": return At(TalkWindow.ScrollX + 12, (w is { HasScroll: true } ? w.Scroll.ThumbY : TalkWindow.ScrollY + TalkWindow.ScrollArrow) + TalkWindow.ScrollThumb / 2);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (talk == null || dialog == null) yield break;
        yield return ("buttons", talk.ButtonSet.ToString());
        yield return ("talking", talk.Talking.ToString());
        yield return ("waiting", talk.Waiting.ToString());
        yield return ("typed", talk.IsTalkComplete.ToString());
    }

    public override void Server(string what)
    {
        if (dialog == null) return;
        if (what.StartsWith("key "))
        {
            string key = what[4..];
            if (int.TryParse(key, out int number)) talk.ChoiceKey(number);
            else
                talk.Key(key switch
                {
                    "up" => TalkCinematicController.TalkKey.Up, "down" => TalkCinematicController.TalkKey.Down,
                    "next" => TalkCinematicController.TalkKey.Next, "end" => TalkCinematicController.TalkKey.End, _ => throw new ArgumentException("no key " + key),
                });
        }
        else if (what.StartsWith("page "))
        {
            kind = what[5..];
            var (page, buttons) = PageOf(kind);
            talk.OnServerPage(page, buttons);
        }
        else if (what == "words") talk.ModifyScript("Three\nFour", null);
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over next; over end; over name; over line 0; over panel; out; click line 0; click panel; click next; server page choices; click end",
        "server page choices; over choice 0; over choice 1; out; click choice 1; over next; out; click next; server page text; click next",
        "server page choices; double choice 2; server page many; click choice 1; server key down; server key down; server key up; server key next; server page text; server key next",
        "server page many; wheel line 1 -1; wheel line 1 -1; wheel panel 1; click choice 5; over choice 4; wheel line 1 -9; double choice 7; server page choices; server key 2",
        "server page many; click scroll down; click scroll down; click scroll up; pull thumb by 0,60; pull thumb by 0,-200; click scroll track 95; click scroll track 5; over scroll down; press scroll down; over line 1; release; out",
        "server page many; server key down; server key down; server key down; server key down; server key down; server key down; server key down; server key down; server key up; wheel line 1 9; server key down",
        "server page long; wheel line 2 -2; wheel line 2 5; pull thumb by 0,90; over line 1; click scroll up; server key next",
        "server page quests; over choice 0; over choice 1; over choice 2; click choice 2; server key next; server page accept; over next; click next",
        "server page accept; click end",        // the talk is over with it
        "server page complete; over next; click next; server page complete; click end",
        "server page reward; over item 0; over item 1; over item 2; over item 3; click item 0; right item 1; out; click next",
        "press next; over line 1; release; press next; over end; release; press end; over panel; over end; release; reopen",
        "server page choices; press choice 1; over choice 2; release; right choice 0; server words; click choice 0; click choice 0; server key end; reopen",
    };

    public override string Wander(Random r)
    {
        string choice = "choice " + r.Next(8);
        return r.Next(16) switch
        {
            0 or 1 or 2 => "click " + choice,
            3 => "double " + choice,
            4 => "over " + Pick(r, choice, "next", "end", "item 0", "item 2", "line 1"),
            5 or 6 => "click " + Pick(r, "next", "end"),
            7 or 8 => "server page " + Pick(r, "text", "long", "choices", "many", "quests", "accept", "complete", "reward"),
            9 or 10 => "server key " + Pick(r, "up", "down", "down", "next", "end", "1", "3"),
            11 => "wheel " + Pick(r, "line 1", "panel", "next") + " " + Pick(r, "-1", "-4", "2"),
            12 => Pick(r, "click scroll up", "click scroll down", "click scroll track 95", "click scroll track 5", "pull thumb by 0,50", "pull thumb by 0,-80"),
            13 => Pick(r, "press " + choice, "press next", "release", "out"),
            14 => "server words",
            _ => "reopen",
        };
    }
}
