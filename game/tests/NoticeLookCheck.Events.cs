using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>What a mass event shows over the field, in both forms.</summary>
public partial class NoticeLookDriver
{
    int entrances;

    /// <summary>The entrance: it comes, stands under the mouse, and goes.</summary>
    async Task Entrance(string how, bool all)
    {
        var c = (GlobalPortalController)hud.GetType().GetMethod("GlobalPortal", Private).Invoke(hud, null);
        c.NowMs = () => (uint)tick;
        c.RetryDelay = () => 0;
        var slot = hud.GetType().GetField("globalPortalMovie", Private);
        var part = new Part("entrance", "globalPortalMovie", "ShowGlobalPortal", () => c.PartHost != null, () => c.Native?.Step(), () =>
        {
            if (slot.GetValue(hud) is MovieDialog up && IsInstanceValid(up)) { up.Host.Unload(); up.Free(); }
            slot.SetValue(hud, null);
        }, Late: true);
        const string One = "s_massive_event_name_oxquiz", Two = "s_massive_event_name_trap_master", Three = "s_massive_event_name_christmas_dancedance_stop";
        Action<int> Opened(string a, string b, string d, string text = One) => Once(() =>
        {
            c.OnPacket(new GlobalPortalPacket.Notice(++entrances, 1, text, "", a, b, d));
            c.Update();
            Own(part);
        });
        hud.SetProcess(false);
        await Case(part, "portal" + how, f => { Opened(One, Two, Three)(f); if (f == 80) c.Close(); }, all ? [2, 6, 12, 14, 16, 18, 21, 30, 60, 82, 86, 89, 92, 95] : [60]);
        if (all)
        {
            await Case(part, "portal-one", Opened(One, "", ""), 60);
            await Case(part, "portal-last", Opened("", "", Three), 60);
            await Case(part, "portal-long", Opened(One, "", Three, "s_massive_event_message"), 60);      // the movie loses the end of the question
        }
        hud.SetProcess(true);
    }

    /// <summary>The pad's menu bar: its groups come one by one, the cursor goes through a list and to other groups, an entry is off.</summary>
    async Task PadMenu(string how, bool all)
    {
        const int Up = 0x92, Left = 0x94, Right = 0x95;
        var open = hud.GetType().GetMethod("OpenGamePadMenu", Private);
        GamePadMenuController c = null;
        var slot = hud.GetType().GetField("gamePadMenuMovie", Private);
        var part = new Part("pad menu", "gamePadMenuMovie", "ShowGamePadMenu", () => c.PartHost != null, () => { c?.Tick((long)tick); c?.Native?.Step(); }, () =>
        {
            if (slot.GetValue(hud) is MovieDialog up && IsInstanceValid(up)) { up.Host.Unload(); up.Free(); }
            slot.SetValue(hud, null);
        }, Late: true);
        open.Invoke(hud, null);
        c = (GamePadMenuController)Get(hud, "gamePadMenu");
        c.Close();
        c.Clock = () => (long)tick;
        c.FilterPasses = _ => false;
        Action<int> Opened(params (int Frame, int Key)[] keys) => f =>
        {
            if (f == 0)
            {
                foreach (string at0 in (ReadOnlySpan<string>)["page", "item"]) c.GetType().GetField(at0, Private).SetValue(c, 0);      // both forms begin at the same group
                open.Invoke(hud, null);
                Own(part);
            }
            // the client's cursor is on no row after it went round the end: the key up brings it to the last one, where ours is already
            foreach (var (at, key) in keys) if (at == f && (c.Native == null || f != 61)) c.MoveCursor(key);
        };
        hud.SetProcess(false);
        await Case(part, "pad-menu" + how, Opened(), all ? [2, 6, 10, 14, 18, 22, 24, 26, 28, 30, 34, 40, 55, 70, 100] : [100]);
        if (all)
        {
            await Case(part, "pad-up", Opened((60, Up), (100, Up)), 64, 70, 90, 120);
            await Case(part, "pad-group", Opened((60, Left), (61, Up), (120, Left), (180, Right)), 66, 90, 122, 126, 140, 175, 182, 240);
            await Case(part, "pad-long", Opened((60, Left), (61, Up), (90, Left), (120, Left), (150, Left)), 145, 170);
            // the character's list has a picture that moves
            await Case(part, "pad-loop", Opened((62, Right), (160, Up)), 75, 90, 110, 130, 150, 165, 180, 200, 230, 260, 290);
            // the movie shows that an entry is off when its list opens the next time
            var off = Opened((62, Right), (90, Left));
            await Case(part, "pad-off", f =>
            {
                off(f);
                if (f == 60) c.SetMenuEnable(c.Table.TopItems(GamePadMenuController.MenuSet)[0].Children[0].Id, 0);
            }, 130);
        }
        hud.SetProcess(true);
    }

    /// <summary>The banner of an alliance: a quest of it taken and one handed in, two behind each other, every alliance.</summary>
    async Task Fame(string how, bool all)
    {
        var c = hud.FameNotify;
        var (alliance, clock) = (c.QuestAlliance, c.TickMs);
        var book = new FameBook();
        var table = hudModelTables().Fame;
        foreach (int a in table.AllianceIds) book.Apply(new UserEnvMessage.FameByAlliance(false, new Dictionary<ushort, int> { [(ushort)a] = table.GetGradePoint(a, table.GetMaxGrade(a)) * 3 / 5 }));
        hud.GetType().GetField("offlineFame", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, book);
        c.QuestAlliance = static id => (int)id;
        c.TickMs = () => (uint)tick;
        var unload = hud.GetType().GetMethod("UnloadFameNotify", Private);
        var part = new Part("alliance banner", "fameNotifyMovie", "ShowFameNotify", () => c.PartHost != null, () => c.Native?.Step(), () =>
        {
            unload.Invoke(hud, null);
            ((LinkedList<(int, bool)>)Get(c, "list")).Clear();
        }, Late: true);
        Action<int> Comes(params (int Alliance, bool Opening)[] banners) => Once(() =>
        {
            foreach (var (a, opening) in banners) { if (opening) c.QueueOpening(a); else c.QueueEnding(a); }
            Own(part);
        });
        hud.SetProcess(false);
        int first = table.AllianceIds.First();
        await Case(part, "fame-taken" + how, Comes((first, true)), all ? [2, 6, 10, 14, 18, 24, 30, 40, 60, 120, 200, 300, 320, 330, 336, 342, 346, 350] : [120]);
        await Case(part, "fame-ended" + how, Comes((first, false)), all ? [2, 6, 10, 14, 18, 24, 30, 40, 60, 120, 200, 300, 360, 380, 390, 396, 402, 406, 410] : [120, 300]);
        if (all)
        {
            await Case(part, "fame-two", Comes((first, true), (first, false)), 340, 347, 348, 349, 352, 360, 420, 754, 758);
            foreach (int a in table.AllianceIds.Skip(1).Where(static a => NativeFameNotify.Has(FameTable.AllianceName(a)))) await Case(part, $"fame-of-{a}", Comes((a, true), (a, false)), 20, 100, 370, 470);
        }
        hud.SetProcess(true);
        (c.QuestAlliance, c.TickMs) = (alliance, clock);
        Ms2.Ui.GameTables hudModelTables() => ((Ms2.Ui.UiModel)Get(hud, "hudModel")).Tables;
    }

    /// <summary>The effect of a new job rank: every job's symbol, and one of them all the way.</summary>
    async Task JobRank(string how, bool all)
    {
        var show = hud.GetType().GetMethod("ShowChangeJobEffect", Private);
        var drop = hud.GetType().GetMethod("DropChangeJobEffect", Private);
        ChangeJobEffectController C() => (ChangeJobEffectController)Get(hud, "changeJobEffect");
        var part = new Part("job rank effect", "changeJobEffectMovie", "ShowChangeJobEffectForm", () => C()?.PartHost != null, () => C()?.Native?.Step(), () => drop.Invoke(hud, null), Late: true);
        Action<int> Rank(int job) => Once(() =>
        {
            show.Invoke(hud, [job]);
            C().TickMs = () => (uint)tick;
            C().Native?.Step(false);      // it began by the other clock
            Own(part);
        });
        hud.SetProcess(false);
        await Case(part, "rank-301" + how, Rank(301), all ? [2, 6, 10, 14, 17, 18, 19, 20, 21, 22, 26, 30, 36, 42, 50, 60, 80, 100, 140, 170, 200, 210, 212, 220, 240, 260, 280, 290, 294, 296, 299] : [60, 200]);
        if (all) foreach (int job in new[] { 101, 201, 401, 501, 601, 701, 801, 901, 1001 }) await Case(part, $"rank-{job}", Rank(job), 36, 200);
        if (all && Asked("rank-flash"))
        {
            // the movie has its light sweep over the whole screen for a single frame while its sign goes: ours has no such frame
            Ms2Godot.Ui.Native.ChangeJobEffectCanvas.ShowsFlash = true;       // it is the movie's: with it ours looks the same there
            await Case(part, "rank-flash-movie", Rank(301), 210, 211, 212);
            Ms2Godot.Ui.Native.ChangeJobEffectCanvas.ShowsFlash = false;
            Fresh(part, false);
            await Frames(1);
            Rank(301)(0);
            Step(part, 200);
            int widest = int.MaxValue;
            for (int f = 200; f < 225; f++)
            {
                using var seen = await Drawn(part);
                int width = Ink(seen.GetData(), seen.GetWidth(), seen.GetHeight()).Size.X;
                if (width > widest) Fail($"rank-flash: {width} pixels wide on frame {C().Native.Frame}, {widest} on the one before");
                widest = width;
                Step(part, 1);
            }
        }
        if (all && Asked("rank-1101"))
        {
            // the movie does not find the last job's sign and shows the first job's
            Fresh(part, false);
            await Frames(1);
            Rank(1101)(0);
            Step(part, 36);
            using (var seen = await Drawn(part))
                if (Arg("--out") is { } dir) seen.SavePng($"{dir}/rank-1101.png");
            var canvas = DialogOf(part).FindChildren("*", "Node2D", true, false).OfType<Ms2Godot.Ui.Native.ChangeJobEffectCanvas>().FirstOrDefault();
            if (canvas == null) Fail("rank-1101: the effect is not drawn by the new window");
            else if (canvas.WithoutSign is { } clips) Fail($"rank-1101: the job's own sign is not shown by {clips}");
        }
        hud.SetProcess(true);
        if (all && Asked("rank-pages")) await RankPages(part, C);
    }

    /// <summary>The effect's pages are large and go with each one that ends: the next one lets them be read beside the game first, and
    /// no frame reads one or waits for one.</summary>
    async Task RankPages(Part part, Func<ChangeJobEffectController> shown)
    {
        var ask = hud.GetType().GetMethod("AskChangeJobEffect", Private);
        for (int turn = 0; turn < 4; turn++)       // the first one follows another job's, whose symbol stands on another page
        {
            Fresh(part, false);
            await Frames(4);
            GC.Collect();           // the last one's pages are gone
            GC.WaitForPendingFinalizers();
            await Frames(4);
            var (read, waited) = (UiAssets.AtlasMainReads, UiAssets.AtlasWaits);
            ask.Invoke(hud, [101]);
            int frames = 0;
            for (; shown() == null && frames < 600; frames++) await Frames(1);
            await Frames(3);        // drawn
            if (shown()?.Native is not { Frame: >= 0 }) Fail($"rank-pages: no effect after {frames} frames");
            (read, waited) = (UiAssets.AtlasMainReads - read, UiAssets.AtlasWaits - waited);
            GD.Print($"rank-pages {turn}: shown after {frames} frames; frames that read a page: {read}, that waited for one: {waited}");
            if (read + waited > 0) Fail($"rank-pages {turn}: {read} pages read by a frame, {waited} waited for");
        }
        Fresh(part, false);
    }

    /// <summary>What introduces a round and shows its result.</summary>
    async Task Introduced(string how, bool all)
    {
        var c = (EventIntroduceController)Get(hud, "eventIntroduce");
        var clock = c.TickMs;
        c.TickMs = () => (uint)tick;
        var part = new Part("introduction", "eventIntroduceMovie", "ShowEventIntroduce", () => c.PartHost != null, () => c.Native?.Step(), static () => { });
        hud.SetProcess(false);
        const int Ms = 1500;
        await Case(part, "intro-round" + how, Once(() => c.OnRound(5, Ms)), all ? [1, 2, 6, 10, 12, 16, 20, 26, 31, 45, 60, 88, 90, 91, 92, 93, 95, 100] : [60]);
        if (all)
        {
            await Case(part, "intro-rounds", f => { if (f == 0) c.OnRound(12, Ms); if (f == 50) c.OnRound(30, Ms); }, 12, 20, 45, 52, 65, 90, 141);
            await Case(part, "intro-final", Once(() => c.OnFinalRound(Ms)), 2, 6, 12, 20, 30, 40, 56, 80, 91, 93, 95, 100);
            await Case(part, "intro-fight", Once(() => c.OnFight(Ms)), 2, 6, 12, 20, 30, 36, 60, 91, 93, 95, 100);
            await Case(part, "intro-short", Once(() => c.OnFight(100)), 5, 6, 7, 8, 10, 12, 20);
            // the global movie shows no result at all: its script does not find the pictures
            if (Ms2.Ui.LobbyFeatures.RegionOf(((UiAssets)Get(hud, "assets")).Packs) != 2)
                foreach (var (name, call) in new (string, Action<int>)[] { ("win", c.OnWin), ("lose", c.OnLose), ("draw", c.OnDraw), ("perfect", c.OnPerfect) })
                    await Case(part, "intro-" + name, Once(() => call(Ms)), 2, 6, 12, 20, 30, 40, 57, 80, 91, 93, 95, 100);
        }
        hud.SetProcess(true);
        c.TickMs = clock;
    }

    /// <summary>The banner of a mass event: every result, notices of one line and of more, a count, one after the other, the row of rounds.</summary>
    async Task MassEvent(string how, bool all)
    {
        var c = (MassiveEventController)Get(hud, "massiveEvent");
        var (clock, sound, chat) = (c.NowMs, c.SystemSound, c.ChatLine);
        (c.NowMs, c.SystemSound, c.ChatLine) = (() => (uint)tick, null, null);
        Part part = null;
        part = new Part("mass event", "massiveEventMovie", "ShowMassiveEvent", () => c.PartHost != null, () => { c.Tick(); c.Native?.Tick(true); }, () =>
        {
            c.ClearStage();
            c.HidePanel();
            Own(part);
            // the band of a movie's first banner stays unseen while it comes up
            if (c.PartHost == null) { c.SetPanel(6, "", 100); Step(part, 60); c.HidePanel(); }
            Step(part, 60);         // the movie shows nothing in its first frames
            tick = Math.Ceiling(tick / 50) * 50 + .5;
        });
        const int Ms = 2000;
        const string Line = "The gate opens soon.", Three = "The gate opens soon.\nGather at the fountain in the middle of the square.\nGood luck!";
        hud.SetProcess(false);
        await Case(part, "mass-win" + how, Once(() => c.ShowMessage(2, "Your team has won", Ms)),
            all ? [2, 5, 6, 7, 8, 9, 11, 14, 18, 24, 30, 45, 70, 94, 110, 126, 127, 128, 129, 131, 134, 138, 142, 150] : [70]);
        await Case(part, "mass-steps" + how, Once(() => c.ShowStepMessage("Get ready for the next round.", 3, 5, 0)),
            all ? [6, 7, 8, 10, 12, 14, 16, 20, 30, 40, 60, 62, 66, 80, 130, 200, 299, 300, 301, 302, 304, 306, 310, 314, 318, 322, 326, 330] : [40, 80]);
        await Case(part, "mass-notice" + how, Once(() => c.ShowMessage(6, Three, Ms)), all ? [6, 7, 8, 10, 13, 15, 18, 20, 21, 23, 26, 27, 30, 31, 34, 38, 60, 126, 127, 128, 130, 134, 142] : [60]);
        await Case(part, "mass-rounds" + how, f => { if (f == 0) c.SetStage(4, 10, 1, 0); if (f == 30) c.SetStage(11, 12, 10, 40); if (f == 50) c.SetStage(1, 1, 1, 0); }, 20, 40, 60);
        if (all)
        {
            foreach (var (type, name) in new[] { (0, "lose"), (1, "over"), (3, "bonus"), (4, "draw"), (5, "success"), (7, "fail") })
                await Case(part, "mass-" + name, Once(() => c.ShowMessage(type, "This is how it ended", Ms)), 8, 12, 18, 26, 34, 60, 110, 128, 132, 136, 145);
            await Case(part, "mass-one", Once(() => c.ShowMessage(6, Line, Ms)), 10, 60);
            await Case(part, "mass-two", Once(() => c.ShowMessage(6, Line + "\n<b>Two</b> &amp; two", Ms)), 10, 12, 14, 15, 16, 18, 20, 21, 22, 24, 60);
            await Case(part, "mass-long", Once(() => c.ShowMessage(6, string.Join(' ', Enumerable.Repeat("A line that is longer than the banner is wide goes on in the next one.", 2)), Ms)), 60);
            // one takes the place of the other: while the band comes, stands and goes (the movie plays no digit while a count that was cut short is hidden)
            await Case(part, "mass-next", f =>
            {
                if (f is 0 or 60) c.ShowMessage(6, Line, Ms);
                if (f == 3) c.ShowMessage(6, "Another", Ms);
                if (f == 100) c.ShowMessage(2, "Your team has won", Ms);
                if (f == 160) c.HidePanel();
                if (f == 165) c.ShowStepMessage(Line, 0, 3, 0);
                if (f == 260) c.ShowMessage(0, "This is how it ended", Ms);
            }, 5, 9, 12, 20, 59, 61, 65, 80, 101, 110, 159, 161, 164, 166, 200, 259, 261, 270, 300);
            await Case(part, "mass-ten", Once(() => c.ShowStepMessage(Line, 2, 12, 0)), 200, 215);
            // last: the movie does not come back from more than three lines, and it loses the others
            await Case(part, "mass-more", Once(() => c.ShowMessage(6, string.Join('\n', Enumerable.Repeat(Line, 5)), Ms)), 60);
        }
        hud.SetProcess(true);
        (c.NowMs, c.SystemSound, c.ChatLine) = (clock, sound, chat);
    }
}
