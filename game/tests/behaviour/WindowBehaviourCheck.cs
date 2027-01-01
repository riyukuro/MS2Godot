using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// Behaviour check (res://tests/window_behaviour.tscn): one window is played twice with the same steps, once as the original's movie
/// ("Original windows") and once as the native window, over the same controller, data and character. After every step what was asked
/// for (calls, packets, sounds, tooltips), the picture, the state and the time until it stood still are compared. The movie is the
/// reference and is only run, never read.
/// <para>Args after `--`: --window NAME; --size WxH; --scale N (the interface size of the options, 80-150 %); --text N; --walks N, --length N, --seed N (random walks after the written steps);
/// --apart N (how far a square's colour may lie off, 32 when not given: a short text a few pixels off its place shows from about 16 on);
/// --steps "a; b; c" (only these); --form movie|native (only looks at one form twice, for the noise of the check itself);
/// --out DIR (report.txt and a picture pair for each difference). Quits with 0 when only wanted differences are left.</para>
/// <para>Run it with the data of the suites (the Korean version with English texts) or the Global data, --fixed-fps 60 before the scene, and an
/// XDG_DATA_HOME and --options-file of its own: README.md says why, and what the wanted board needs. The merge check does not run it.</para>
/// </summary>
public partial class WindowBehaviourCheck : Node
{
    public static string Arg(string name, string or = null) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? or;

    public override void _Ready()
    {
        var size = Arg("--size", "1920x1080").Split('x');
        Settings.TextSize = int.Parse(Arg("--text", "100"));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, int.Parse(size[0]), int.Parse(size[1])));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new WindowBehaviourDriver { Name = "WindowBehaviourDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class WindowBehaviourDriver : Node
{
    /// <summary>How far the mean colour of a square may lie apart (0-255): the letters of the two forms are not drawn the same way.</summary>
    static readonly float Apart = float.Parse(WindowBehaviourCheck.Arg("--apart", "32"), System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>A square that changed in one form by more than <see cref="Changed"/> and in the other by less than <see cref="Still"/>.</summary>
    const float Changed = 9, Still = 2;
    /// <summary>The same for what is no part: the rims of lit parts reach a line of it, and the edge falls on another pixel in each form.</summary>
    const float RestChanged = 20;
    const string Rest = "the rest";
    const int TimeApart = 210, Longest = 3000, FramesPerSecond = 60;
    /// <summary>A picture every so many frames; the frames between are not drawn at all.</summary>
    const int PictureEvery = 6;
    /// <summary>A square that is another one in so many pictures of a step moves by itself: a light that beats, an arrow that floats.</summary>
    const int MovesByItself = 8;
    const int Soft = 32;        // so far from a light that beats, a square says nothing about the time

    static readonly Dictionary<string, Func<BehaviourWindow>> Windows = new()
    {
        ["bag"] = () => new BagBehaviour(),
        ["world_map"] = () => new WorldMapBehaviour(),
        ["shop"] = () => new ShopBehaviour(),
        ["skill"] = () => new SkillBehaviour(),
        ["quest"] = () => new QuestBehaviour(),
        ["character"] = () => new CharacterBehaviour(),
        ["friends"] = () => new FriendsBehaviour(),
        ["mail"] = () => new MailBehaviour(),
        ["trade"] = () => new TradeBehaviour(),
        ["enchant"] = () => new EnchantBehaviour(),
        ["talk"] = () => new TalkBehaviour(),
        ["options"] = () => new OptionBehaviour(),
        ["emotes"] = () => new EmotesBehaviour(),
        ["couple"] = () => new CoupleBehaviour(),
        ["emoticon"] = () => new EmoticonBehaviour(),
        ["symbol"] = () => new SymbolBehaviour(),
        ["superchat"] = () => new SuperChatBehaviour(),
        ["chattab"] = () => new ChatTabBehaviour(),
        ["loot"] = () => new LootBehaviour(),
        ["preset"] = () => new PresetBehaviour(),
        ["petuse"] = () => new PetUseBehaviour(),
        ["skillset"] = () => new SkillSetBehaviour(),
        ["preview"] = () => new PreviewBehaviour(),
        ["pets"] = () => new PetBehaviour(),
        ["other_pet"] = () => new OtherPetBehaviour(),
        ["item_lock"] = () => new LockBehaviour(),
        ["treasure"] = () => new TreasureBehaviour(),
        ["job_change"] = () => new JobChangeBehaviour(),
        ["gamble"] = () => new GambleBehaviour(),
        ["change_job"] = () => new ChangeJobBehaviour(), ["cartoon"] = () => new CartoonBehaviour(),
        ["instrument"] = () => new InstrumentBehaviour(),
        ["play_helper"] = () => new PlayHelpBehaviour(),
        ["arena"] = () => new ArenaBehaviour(),
        ["rank_duel"] = () => new RankDuelBehaviour(),
        ["duel_result"] = () => new DuelResultBehaviour(),
        ["pvp_ranking"] = () => new PvpRankingBehaviour(),
        ["pvp_result"] = () => new PvpResultBehaviour(),
        ["pvp_team_score"] = () => new PvpTeamScoreBehaviour(),
        ["pvp_team_result"] = () => new PvpTeamResultBehaviour(),
        ["pvp_guild_result"] = () => new PvpGuildResultBehaviour(),
        ["pvp_guild_team"] = () => new PvpGuildTeamBehaviour(),
        ["world_champion"] = () => new WorldChampionBehaviour(),
        ["team_flag"] = () => new TeamFlagBehaviour(),
        ["prize_money"] = () => new PrizeMoneyBehaviour(),
        ["survival_lobby"] = () => new SurvivalLobbyBehaviour(),
        ["survival_result"] = () => new SurvivalResultBehaviour(),
        ["attend"] = () => new AttendBehaviour(),
        ["club"] = () => new ClubBehaviour(),
        ["wedding"] = () => new WeddingCoupleBehaviour(),
        ["wedding_history"] = () => new WeddingHistoryBehaviour(),
        ["wedding_halls"] = () => new WeddingHallsBehaviour(),
        ["wedding_booking"] = () => new WeddingBookingBehaviour(0),
        ["wedding_booking_change"] = () => new WeddingBookingBehaviour(1),
        ["wedding_booking_cancel"] = () => new WeddingBookingBehaviour(2),
        ["wedding_card"] = () => new WeddingCardBehaviour(),
        ["wedding_guests"] = () => new WeddingGuestsBehaviour(),
        ["alliance"] = () => new AllianceBehaviour(),
        ["entrance"] = () => new EntranceBehaviour(),
        ["pad_menu"] = () => new PadMenuBehaviour(),
        ["fame_banner"] = () => new FameBannerBehaviour(),
        ["job_effect"] = () => new JobEffectBehaviour(),
        ["introduce"] = () => new IntroduceBehaviour(),
        ["mass_event"] = () => new MassEventBehaviour(),
        ["premium_club"] = () => new VipBehaviour(),
        ["club_shop"] = () => new VipGoodsBehaviour(),
        ["limited_offer"] = () => new LimitedOfferBehaviour(),
        ["offer"] = () => new OfferBehaviour(),
        ["offer_bill"] = () => new SmartBillBehaviour(),
        ["scene_exit"] = () => new SceneExitBehaviour(),
        ["cut_scene_film"] = () => new CutSceneFilmBehaviour(),
        ["salons"] = () => new SalonsBehaviour(),
        ["salon"] = () => new SalonBehaviour(),
        ["wardrobe"] = () => new WardrobeBehaviour(),
        ["service_bill"] = () => new ServiceBillBehaviour(),
        ["pet_training"] = () => new PetTrainingBehaviour(),
        ["pet_extraction"] = () => new PetExtractionBehaviour(),
        ["home_info"] = () => new HomeInfoBehaviour(),
        ["home_menu"] = () => new HomeMenuBehaviour(),
        ["house_points"] = () => new HousePointsBehaviour(),
        ["build_keys"] = () => new BuildKeysBehaviour(),
        ["cube_bill"] = () => new CubeBillBehaviour(),
        ["palette"] = () => new PaletteBehaviour(),
        ["wanted_board"] = () => new WantedBoardBehaviour(),
        ["held_break"] = () => new HeldBreakBehaviour(),
        ["held_merge"] = () => new HeldMergeBehaviour(),
        ["held_remake"] = () => new HeldRemakeBehaviour(),
        ["held_limit_break"] = () => new HeldLimitBreakBehaviour(),
        ["held_transfer"] = () => new HeldTransferBehaviour(),
        ["held_lapenshard"] = () => new HeldLapenshardBehaviour(),
        ["held_socket"] = () => new HeldSocketBehaviour(),
        ["held_store"] = () => new HeldStoreBehaviour(),
        ["held_reward"] = () => new HeldRewardBehaviour(),
        ["held_black_market"] = () => new HeldBlackMarketBehaviour(),
        ["held_guild"] = () => new HeldGuildBehaviour(),
        ["held_guild_house"] = () => new HeldGuildHouseBehaviour(),
        ["held_party_search"] = () => new HeldPartySearchBehaviour(),
        ["held_party_register"] = () => new HeldPartyRegisterBehaviour(),
        ["held_mail_send"] = () => new HeldMailSendBehaviour(),
        ["held_quest_post"] = () => new HeldQuestPostBehaviour(),
        ["held_system_menu"] = () => new HeldSystemMenuBehaviour(),
    };

    /// <summary>What was seen after one step.</summary>
    sealed class Seen
    {
        public string Step;
        public List<string> Calls, Sounds, Tooltips;
        public List<(string Name, string Value)> State;
        public WindowLook Look, Before;
        public Image Picture;
        public List<WindowPart> Parts;
        public long Settled, Took;     // stood still after, looked at for (ms)
        public string Last = "";       // the part that moved last
        public bool Held;           // with the button down
        public int[] Turns;         // in how many pictures each square was another one
        public int[] TurnsBefore;   // the same of the step before, when that one never stood still
        public bool[] RunsBefore;   // what turned by itself in the step before
        public bool[] Runs;         // under what moves by itself, also behind a half transparent bar
    }

    /// <summary>One difference. The same fault found twice has the same <see cref="Mark"/>.</summary>
    sealed record Difference(int At, string Step, string Kind, string Subject, string Words, bool Held)
    {
        /// <summary>The whole call with its values, so that a decided line can name one packet.</summary>
        public string Call { get; init; }
        public string Mark => (Held ? "held " : "") + Step.Split(' ')[0] + "|" + Kind + "|" + Regex.Replace(Subject, @"\d+", "#");
    }

    sealed record Wanted(Regex Kind, Regex Subject, Regex Step, string Reason)
    {
        /// <summary>How far the two may be apart; a greater difference is a new one.</summary>
        public int Most { get; init; } = int.MaxValue;

        public bool Holds(Difference d) => Kind.IsMatch(d.Kind) && (Subject.IsMatch(d.Subject) || d.Call is { } call && Subject.IsMatch(call)) && Step.IsMatch(d.Step)
            && (Most == int.MaxValue || Regex.Match(d.Words, @"\((\d+)") is not { Success: true } m || int.Parse(m.Groups[1].ValueSpan) <= Most);
    }

    BehaviourWindow window;
    readonly CallRecorder recorder = new();
    readonly List<string> sounds = new(), tooltips = new();
    readonly Dictionary<string, string> shown = new();
    readonly StringBuilder report = new(), full = new();
    readonly List<Wanted> wanted = new();
    readonly HashSet<string> found = new();
    readonly Dictionary<string, int> wantedSeen = new();
    string outDir;
    int pictures;
    Vector2 mouse;
    Transform2D stage = Transform2D.Identity;
    Vector2 corner, scale = Vector2.One;

    public async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    public async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    void Say(string line) { GD.Print("behaviour: " + line); report.AppendLine(line); }

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        int bad = 1;
        bool original = Settings.OriginalInventory;
        try { bad = await Run(); }
        catch (Exception e) { Say("FAIL " + e); }
        Say($"{Engine.GetProcessFrames()} frames in {Time.GetTicksMsec() / 1000} s, {reading.ElapsedMilliseconds / 1000} s of them for {read} pictures, {late} late motions of the display left out");
        Settings.OriginalInventory = original;
        RenderingServer.RenderLoopEnabled = true;
        if (outDir != null)
        {
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
            File.WriteAllText(Path.Combine(outDir, "full.txt"), full.ToString());
        }
        GD.Print("behaviour: " + (bad == 0 ? "OK" : $"FAIL {bad}"));
        GetTree().Quit(bad == 0 ? 0 : 1);
    }

    // ---- what is played

    async Task<int> Run()
    {
        string name = WindowBehaviourCheck.Arg("--window", "bag");
        outDir = WindowBehaviourCheck.Arg("--out");
        if (outDir != null) DirAccess.MakeDirRecursiveAbsolute(outDir);
        FrameClock.Movies();
        window = Windows[name]();
        window.Driver = this;
        // the engine keeps its own arguments to itself: a fixed rate shows in steps of the same length
        bool even = true;
        for (int i = 0; i < 6; i++) { await Frames(1); even &= Math.Abs(GetProcessDeltaTime() - 1 / 60.0) < 1e-6; }
        if (!even) Say("without --fixed-fps 60 before the scene: the times are not the game's");
        for (int i = 0; i < 1200 && (window.Hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        ReadWanted(name);
        // the frames are counted, not timed: none has to wait for a screen
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        if (WindowBehaviourCheck.Arg("--scale") is { } percent) UiScale.SetOptionScale((200 - int.Parse(percent)) / 100f);
        await window.Prepare();
        // the field moves behind the half transparent frames, and who walks or talks in it has a name and a balloon
        GetViewport().Disable3D = true;
        foreach (var layer in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false))
            if (layer is Ms2Godot.World.NpcEmoticons or Ms2Godot.Net.LiveNameTags or PlayerNameTag) ((CanvasLayer)layer).Visible = false;

        RenderingServer.RenderLoopEnabled = false;      // only the frames of a picture are drawn
        drawn = Engine.GetProcessFrames();
        RenderingServer.FramePreDraw += () => drawnBetween++;
        if (WindowBehaviourCheck.Arg("--steps") is { } only)
        {
            await Compare(Steps(only), "the given steps", false);
            return found.Count;
        }
        // "2/3": every third script, from the second on, so that three runs side by side play them all
        var part = WindowBehaviourCheck.Arg("--part", "1/1").Split('/').Select(int.Parse).ToArray();
        foreach (var script in window.Script.Where((_, i) => i % part[1] == part[0] - 1))
            try { await Compare(Steps(script), script, false); }
            catch (Exception e)
            {
                // one script that cannot be played leaves the others their turn
                found.Add("not played|" + script);
                Say($"-- {script}: NOT PLAYED, {e.Message}\n{e.StackTrace}");
            }
        int walks = int.Parse(WindowBehaviourCheck.Arg("--walks", "2")), length = int.Parse(WindowBehaviourCheck.Arg("--length", "25"));
        int seed = int.Parse(WindowBehaviourCheck.Arg("--seed", "1"));
        for (int i = 0; i < walks; i++)
        {
            var random = new Random(seed + i);
            await Compare(Enumerable.Range(0, length).SelectMany(_ => Steps(window.Wander(random))).Take(length).ToList(), $"walk {seed + i}", true);
        }
        foreach (var (reason, n) in wantedSeen) Say($"wanted, {n} times: {reason}");
        Say($"{found.Count} different kinds of difference");
        return found.Count;
    }

    static List<string> Steps(string text) => text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Plays the steps in both forms and reports what differs; the walk's new differences are shortened.</summary>
    async Task Compare(List<string> steps, string what, bool walk)
    {
        var (movie, native, all) = await Both(steps);
        var news = all.Where(d => found.Add(d.Mark)).ToList();
        Say($"-- {what}: {steps.Count} steps, {all.Count} differences, {news.Count} new");
        full.AppendLine("-- " + what);
        for (int i = 0; i < movie.Count && i < native.Count; i++)
        {
            full.AppendLine($"step {i} \"{movie[i].Step}\": still after {movie[i].Settled} ms of {movie[i].Took} in the movie {movie[i].Last}, {native[i].Settled} of {native[i].Took} {native[i].Last} in the native window");
            foreach (var (form, seen) in new[] { ("movie", movie[i]), ("native window", native[i]) })
                if (seen.Tooltips.Count > 0) full.AppendLine($"    tooltips of the {form}: " + string.Join(" | ", seen.Tooltips.Select(Words)));
            foreach (var d in all.Where(d => d.At == i)) full.AppendLine("    " + d.Words);
        }
        foreach (var d in news)
        {
            Say($"step {d.At} \"{d.Step}\": {d.Words}");
            if (d.Kind == "change" && d.At > 0) SavePair(d with { Subject = d.Subject + " before" }, movie[d.At - 1], native[d.At - 1]);
            if (d.Kind is "picture" or "change" or "motion") SavePair(d, movie[d.At], native[d.At]);
        }
        if (walk)
            foreach (var d in news.GroupBy(d => d.At).Select(g => g.First()).Take(4))
                Say($"   shortest for {d.Kind} {d.Subject}: {string.Join("; ", await Shorten(steps.Take(d.At).ToList(), d.Mark))}");
        foreach (var s in movie.Concat(native)) s.Picture?.Dispose();
    }

    async Task<(List<Seen> Movie, List<Seen> Native, List<Difference> Differences)> Both(List<string> steps)
    {
        string form = WindowBehaviourCheck.Arg("--form");
        // the native window first: it says where a part is that moves with what is shown
        places.Clear();
        List<Seen> movie = null, native;
        if (window.PlacesMove)
        {
            keeping = true;
            native = await Play(steps, false);
            keeping = false;
            movie = await Play(steps, form != "native", native);
            if (form == "movie") native = await Play(steps, true, movie);
        }
        else
        {
            movie = await Play(steps, form != "native");
            native = await Play(steps, form == "movie", movie);
        }
        // a slow light hardly turns within one short step: it is judged over all of them
        lights.Clear();
        foreach (var (play, movies) in new[] { (movie, true), (native, false) })
            foreach (var s in play)
                for (int i = 0; i < s.Look.Count; i++)
                    if (s.Turns[i] > 0 && PartAt(s.Parts, s.Look, i) is { Lit: true } part)
                    {
                        var l = lights.GetValueOrDefault(part.Name);
                        lights[part.Name] = movies ? (Math.Max(l.Movie, s.Turns[i]), l.Native) : (l.Movie, Math.Max(l.Native, s.Turns[i]));
                    }
        var all = new List<Difference>();
        for (int i = 0; i < movie.Count && i < native.Count; i++)
            foreach (var d in Differences(i, movie[i], native[i]))
                if (wanted.FirstOrDefault(w => w.Holds(d)) is { } w)
                    wantedSeen[w.Reason] = wantedSeen.GetValueOrDefault(w.Reason) + 1;
                else all.Add(d);
        return (movie, native, all);
    }

    /// <summary>Leaves out steps, half of them at first and single ones at last, as long as the difference is still there.</summary>
    async Task<List<string>> Shorten(List<string> steps, string mark)
    {
        int tries = 24;
        for (int size = Math.Max(1, steps.Count / 2); ; size = Math.Max(1, size / 2))
        {
            for (int at = steps.Count - 1 - size; at >= 0 && tries > 0; at -= size)
            {
                if (at + size >= steps.Count) continue;
                var less = steps.Take(at).Concat(steps.Skip(at + size)).ToList();
                tries--;
                var (movie, native, all) = await Both(less);
                foreach (var s in movie.Concat(native)) s.Picture?.Dispose();
                if (all.Any(d => d.Mark == mark)) steps = less;
            }
            if (size == 1 || tries <= 0) return steps;
        }
    }

    /// <param name="first">What the other form showed: this one is looked at for as long at least.</param>
    async Task<List<Seen>> Play(List<string> steps, bool original, List<Seen> first = null)
    {
        Settings.OriginalInventory = original;
        GetParent().MoveChild(this, -1);     // the last one hears of the mouse first
        window.Fresh();
        nextPlace = opened = 0;
        if (keeping) stood.Clear();
        await window.Settle();
        mouse = new Vector2(-1, -1);
        Move(new Vector2(5, 5));
        await Frames(2);
        Screen().Dispose();
        shown.Clear();
        recorder.Take();
        lock (sounds) sounds.Clear();
        // a dialog that opens by itself beside the window is named
        UiSound.Requested = (name, _) => { string of = UiSound.Dialog; lock (sounds) sounds.Add(of == null || window.Dialog is not { } d || d.Host == null || d.Host.Id == of ? name : $"{name} of {of}"); };
        var seen = new List<Seen>();
        try
        {
            Open();
            // the same form twice has no differences
            if (window.Dialog != null && window.Drawn == original) throw new InvalidOperationException($"the {(original ? "movie" : "native window")} was asked for, and the other one is shown");
            await Look(seen, "open", first);
            foreach (var step in steps)
            {
                if (step == "reopen")
                {
                    window.CloseAtOnce();
                    await Frames(3);
                    Open();
                }
                else await Do(step);
                await Look(seen, step, first);
            }
        }
        finally
        {
            foreach (var b in new[] { MouseButton.Left, MouseButton.Right }) if (Input.IsMouseButtonPressed(b)) Button(b, false);
            window.CloseAtOnce();
            for (int i = 0; i < 9 && Ms2.Ui.Hud.MessageBoxQueue.Current() != null; i++) { Ms2.Ui.Hud.MessageBoxQueue.Clear(-1); await Frames(30); }        // a question left open would take the next play's keys
            UiSound.Requested = null;
            await Frames(4);
        }
        return seen;
    }

    readonly List<(float X, float Y)> stood = new();      // the native form's place at each open of a play
    int opened;

    /// <summary>The movie opens where the native window did (<see cref="BehaviourWindow.OwnMiddle"/>): all else is compared at the same
    /// places. The opening motion ends where it began, so the place is given before it runs.</summary>
    void StandTheSame()
    {
        if (window.Dialog?.Host?.Controller is not { } controller) return;
        if (window.Drawn) stood.Add(controller.OpenPosition());
        else if (opened < stood.Count) controller.TakePlace(stood[opened++]);
    }

    /// <summary>Notes what the window asks the game for from now on.</summary>
    public void Listen()
    {
        foreach (var o in window.Askers) { FrameClock.Give(o); recorder.Listen(o, window.Done, window.Ignored); }
    }

    void Open()
    {
        window.Open();
        if (window.OwnMiddle) StandTheSame();
        Listen();
        shown.Clear();
        var player = window.Dialog.Host.Player;
        var to = player.External;
        player.External = (name, args) =>
        {
            if (name == "Tooltip" && args.Length > 1)
            {
                string id = CallRecorder.Say(UiHost.FromAs(args[1]));
                if (args[0] is "createTooltip")
                {
                    // a movie hands over a text's key where the native window has the words already
                    string text = TextKey.Replace(CallRecorder.Say(UiHost.FromAs(args[2])), m => player.Translate?.Invoke(m.Value) ?? m.Value) + (args.Length > 3 ? " beside " + Rounded(UiHost.FromAs(args[3])) : "");
                    shown[id] = text;
                    tooltips.Add(text);
                }
                else if (args[0] is "destroyTooltip") shown.Remove(id);
            }
            return to?.Invoke(name, args);
        };
    }

    static readonly System.Text.RegularExpressions.Regex TextKey = new(@"\$s_\w+");

    static string Rounded(object place) => place is IDictionary<string, object> d
        ? string.Join(",", new[] { "x", "y", "width", "height" }.Select(k => Math.Round(Convert.ToDouble(d.TryGetValue(k, out var v) ? v ?? 0d : 0d)))) : CallRecorder.Say(place);

    // ---- what is seen

    /// <summary>Only the window itself is in a picture: the tooltips and the pointer are compared by name, and what the game
    /// shows behind a half transparent frame runs by itself. The nodes do not notice, so the game goes on as ever.</summary>
    void OnlyTheWindow()
    {
        if (window.Dialog is not { } dialog) return;
        static void Hide(Node n) { if (n is CanvasItem item) RenderingServer.CanvasItemSetVisible(item.GetCanvasItem(), false); }
        Node own = dialog;
        for (; own is not (null or CanvasLayer) && own.GetParent() is { } parent; own = parent)
            foreach (var n in parent.GetChildren()) if (n != own) Hide(n);
        layers ??= GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).Cast<CanvasLayer>().ToArray();
        foreach (var layer in layers.Append(TooltipLayer.Instance).Append(MouseCursorLayer.Instance))
            if (layer != null && IsInstanceValid(layer) && layer != own) foreach (var n in layer.GetChildren()) Hide(n);
    }

    /// <summary>The game's layers, the HUD's bars below the window among them.</summary>
    CanvasLayer[] layers;
    ulong drawn;
    /// <summary>The engine draws single frames by itself even with its loop switched off, each with a frame's time.</summary>
    int drawnBetween;
    Image Screen()
    {
        OnlyTheWindow();
        // the picture's frame carries the time of the frames that were not drawn: what the renderer moves by itself goes on with the game
        ulong frame = Engine.GetProcessFrames();
        RenderingServer.ForceDraw(false, Math.Max(0, (long)(frame - drawn) - drawnBetween) / 60.0);
        (drawn, drawnBetween) = (frame, 0);
        reading.Start();
        var image = GetViewport().GetTexture().GetImage();
        reading.Stop();
        read++;
        return image;
    }

    readonly System.Diagnostics.Stopwatch reading = new();
    int read;

    /// <summary>Waits until the window stands still and writes down what it shows and asked for.</summary>
    async Task Look(List<Seen> seen, string step, List<Seen> first)
    {
        // the game's own time (the run has a fixed frame rate): a busy PC changes nothing
        ulong start = Engine.GetProcessFrames();
        long least = step == "open" || step == "reopen" ? 700 : step.StartsWith("over") ? 600 : 400, last = 0, unready = -250;
        // what ends late in one form (a button's rest) is waited for in the other too
        if (first?.Count > seen.Count) least = Math.Max(least, Math.Min(first[seen.Count].Took, Longest));
        WindowLook look = null;
        Image picture = null;
        // the second form is looked at in the places of the first: what lies on a map stands where the map was moved to
        List<WindowPart> Places() => first?.Count > seen.Count ? first[seen.Count].Parts : window.Dialog == null ? new() : window.Parts.ToList();
        var parts = Places();
        bool[] free = null, runs = first?.Count > seen.Count ? first[seen.Count].Runs : null;         // not asked when it stood still: what moves by itself, and the ground, along which a slow light goes
        List<WindowPart> asked = null;
        int[] turns = null;         // how often a square changed, and when it did last
        long[] turned = null;
        int moved = -1;
        while (true)
        {
            using var screen = Screen();
            long now = (long)(Engine.GetProcessFrames() - start) * 1000 / FramesPerSecond;
            var next = WindowLook.Read(screen, window.Area, At);
            if (turns?.Length != next.Count) (free, turns, turned, asked) = (new bool[next.Count], new int[next.Count], new long[next.Count], null);
            if (runs?.Length != next.Count) runs = new bool[next.Count];
            parts = Places();
            if (asked?.SequenceEqual(parts) != true)        // what stands on a map that moves was in more than one place
            {
                var loose = parts.Where(p => p.Runs).ToList();
                runs = runs.Select((r, i) => r || PartAt(loose, next, i) != null).ToArray();
                // the light of a sign ends softly: a square beside it changes now and then
                var beside = loose.Select(p => p with { Box = p.Box.Grow(Soft) }).ToList();
                for (int i = 0; i < next.Count; i++) free[i] |= runs[i] || PartAt(beside, next, i) != null || PartAt(parts, next, i) is not { Lit: false };
                asked = parts;
            }
            if (look?.Fits(next) == true)
                for (int i = 0; i < next.Count; i++) if (next.Off(look, i) > 2) { turns[i]++; turned[i] = now; }
            (last, moved) = (0, -1);
            for (int i = 0; i < next.Count; i++) if (!free[i] && turns[i] < MovesByItself && turned[i] > last) (last, moved) = (turned[i], i);
            look = next;
            if (!window.Ready) unready = now;       // what it waited for is seen some pictures later
            if (now >= least && now - Math.Max(last, unready) >= 250 || now > Longest * (window.Ready ? 1 : 10))
            {
                if (outDir != null) picture = screen.GetRegion(Region(screen));
                break;
            }
            await Frames(PictureEvery - 1);
        }
        parts = Places();
        var state = new List<(string, string)> { ("open", window.Dialog != null ? "yes" : "no") };
        if (window.Dialog is { } dialog)
        {
            var entity = (Ms2.Avm2.Flash.AsDisplayObject)dialog.Host.Entity;
            var own = window.Drawn ? window.Corner : default;
            state.Add(("place", $"{Math.Round(entity.x + own.X)},{Math.Round(entity.y + own.Y)}"));
            state.Add(("typing", dialog.Host.Player.Focus is Ms2.Avm2.Flash.AsTextField { type: "input" } f ? $"\"{f.text}\"" : "no"));
            state.Add(("cursor", CursorDelegate.Current.ToString()));
            state.Add(("tooltip", string.Join(" and ", shown.Values.OrderBy(t => t, StringComparer.Ordinal))));
            state.AddRange(window.State());
        }
        List<string> heard;
        lock (sounds) { heard = sounds.ToList(); sounds.Clear(); }
        seen.Add(new Seen
        {
            Step = step, Calls = recorder.Take(), Sounds = heard, Tooltips = tooltips.ToList(), State = state,
            Look = look, Before = seen.Count > 0 ? seen[^1].Look : null, Picture = picture, Parts = parts, Settled = last, Last = moved < 0 ? "nowhere" : $"{PartAt(parts, look, moved)?.Name ?? Rest} {Where(look, moved)}", Took = (long)(Engine.GetProcessFrames() - start) * 1000 / FramesPerSecond,
            Held = Input.IsMouseButtonPressed(MouseButton.Left), Turns = turns, Runs = runs, TurnsBefore = seen.Count > 0 && seen[^1].Took >= Longest ? seen[^1].Turns : null,
            RunsBefore = seen.Count > 0 ? seen[^1].Runs : null,
        });
        tooltips.Clear();
    }

    WindowPart PartAt(List<WindowPart> parts, WindowLook look, int square)
    {
        var p = look.Middle(window.Area, square);
        foreach (var part in parts) if (part.Box.HasPoint(p)) return part;
        return null;
    }

    Rect2I Region(Image screen)
    {
        Vector2 a = At(window.Area.Position.X, window.Area.Position.Y), b = At(window.Area.End.X, window.Area.End.Y);
        return new Rect2I((Vector2I)a, (Vector2I)(b - a)).Intersection(new Rect2I(0, 0, screen.GetWidth(), screen.GetHeight()));
    }

    string Where(WindowLook look, params int[] squares) => "at " + string.Join(" and ", squares.Take(3).Select(q => look.Middle(window.Area, q)).Select(q => $"{q.X:F0},{q.Y:F0}"));

    readonly Dictionary<string, (int Movie, int Native)> lights = new();

    IEnumerable<Difference> Differences(int at, Seen movie, Seen native)
    {
        Difference D(string kind, string subject, string words) => new(at, movie.Step, kind, subject, words, movie.Held);
        foreach (var (kind, a, b) in new[] { ("call", movie.Calls, native.Calls), ("sound", movie.Sounds, native.Sounds) })
        {
            if (a.SequenceEqual(b)) continue;
            var more = new List<string>(b);
            var less = a.Where(x => !more.Remove(x)).ToList();
            string Times(string x) => a.Contains(x) && b.Contains(x) ? $" ({a.Count(y => y == x)} times, the native window {b.Count(y => y == x)})" : "";
            foreach (var x in less) yield return D(kind, x.Split('(')[0], $"only the movie asks {kind} {x}{Times(x)}") with { Call = x + Times(x) };
            foreach (var x in more) yield return D(kind, x.Split('(')[0], $"only the native window asks {kind} {x}{Times(x)}") with { Call = x + Times(x) };
            if (less.Count + more.Count == 0) yield return D(kind, "order", $"{kind}s in another order: {string.Join(" ", a)}, native {string.Join(" ", b)}") with { Call = $"order {string.Join(" ", a)}, native {string.Join(" ", b)}" };
        }
        if (window.TipsOnTheWay)
        {
            foreach (var x in movie.Tooltips.Where(x => !native.Tooltips.Any(y => SameTip(x, y)))) yield return D("tooltip", "movie", "only the movie shows the tooltip " + x);
            foreach (var x in native.Tooltips.Where(x => !movie.Tooltips.Any(y => SameTip(y, x)))) yield return D("tooltip", "native", "only the native window shows the tooltip " + x);
        }
        foreach (var (name, value) in movie.State)
        {
            string other = native.State.Where(s => s.Name == name).Select(s => s.Value).FirstOrDefault();
            if (other != value && !(name == "place" && Near(value, other)) && !(name == "tooltip" && SameTip(value, other))) yield return D("state", name, $"{name}: {value} in the movie, {other ?? "not there"} in the native window");
        }
        // behind a closed window is the game
        if (!movie.Look.Fits(native.Look) || new[] { movie, native }.Any(s => s.State.Contains(("open", "no")))) yield break;
        // the picture, by the parts of the window
        var off = new Dictionary<string, (float Most, int At)>();
        var turns = new Dictionary<string, (float Movie, float Native, bool Lit, int At)>();
        var restless = new Dictionary<string, (bool Movies, List<int> At)>();
        for (int i = 0; i < movie.Look.Count; i++)
        {
            var part = PartAt(movie.Parts, movie.Look, i);
            if (part?.Runs == true) continue;
            string name = part?.Name ?? Rest;
            bool under = movie.Runs[i] || native.Runs[i];
            int most = Math.Max(movie.Turns[i], native.Turns[i]), least = Math.Min(movie.Turns[i], native.Turns[i]);
            if (most >= MovesByItself)
            {
                if (least > 0 || under) continue;
                if (!restless.TryGetValue(name, out var known)) restless[name] = known = (movie.Turns[i] > 0, new());
                known.At.Add(i);
                continue;
            }
            float d = movie.Look.Off(native.Look, i);
            if (d > off.GetValueOrDefault(name).Most && !(under && part?.Through == true)) off[name] = (d, i);
            // the step before ended in the middle of a light, at another place of it in each of the two
            if (under || movie.TurnsBefore?[i] > 0 || native.TurnsBefore?[i] > 0) continue;
            if (movie.RunsBefore?.Length > i && movie.RunsBefore[i] || native.RunsBefore?.Length > i && native.RunsBefore[i]) continue;
            if (movie.Before == null || native.Before == null || !movie.Look.Fits(movie.Before) || !native.Look.Fits(native.Before)) continue;
            float m = movie.Look.Off(movie.Before, i), n = native.Look.Off(native.Before, i);
            var t = turns.GetValueOrDefault(name);
            turns[name] = (Math.Max(t.Movie, m), Math.Max(t.Native, n), part is null or { Lit: true } or { Through: true }, Math.Max(m, n) > Math.Max(t.Movie, t.Native) ? i : t.At);
        }
        foreach (var (name, (most, place)) in off.OrderByDescending(o => o.Value.Most))
            if (most > Apart) yield return D("picture", name, $"{name} looks different ({most:F0} of 255, {Where(movie.Look, place)})");
        // a slow light is at another place of the same part in each of the two
        foreach (var (name, (movies, places)) in restless) if (!lights.TryGetValue(name, out var l) || Math.Min(l.Movie, l.Native) < MovesByItself / 2) yield return D("motion", name, $"{name} moves by itself only in the {(movies ? "movie" : "native window")} ({Where(movie.Look, places.ToArray())})");
        foreach (var (name, (m, n, lit, place)) in turns)
        {
            float changed = lit ? RestChanged : Changed;
            if (m > changed && n < Still) yield return D("change", name, $"{name} changes only in the movie ({m:F0}, native {n:F0}, {Where(movie.Look, place)})");
            else if (n > changed && m < Still) yield return D("change", name, $"{name} changes only in the native window ({n:F0}, movie {m:F0}, {Where(movie.Look, place)})");
        }
        // what never stands still (a slow light) has no end to compare
        bool endless = Math.Min(movie.Took, native.Took) >= Longest;
        if (window.Timed && !endless && movie.Settled > 0 && native.Settled > 0 && Math.Abs(movie.Settled - native.Settled) > TimeApart)
            yield return D("time", "window", $"stands still after {movie.Settled} ms in the movie ({movie.Last}), after {native.Settled} ms in the native window ({native.Last}) ({Math.Abs(movie.Settled - native.Settled)} ms apart)");
    }

    /// <summary>The same place but for the rounding of a window pushed to the edge.</summary>
    static bool Near(string a, string b)
    {
        if (b == null) return false;
        var (p, q) = (a.Split(','), b.Split(','));
        return p.Length == q.Length && Enumerable.Range(0, p.Length).All(i => Math.Abs(double.Parse(p[i]) - double.Parse(q[i])) <= 1);
    }

    /// <summary>The same words beside the same place, but for its rounding. An empty text and none are the same, and so are a wide place
    /// with a shift to the left and the narrow one it stands for; how high a place is says nothing for a tooltip over it.</summary>
    static bool SameTip(string a, string b)
    {
        if (a == b) return true;
        return b != null && Tip(a) is var (words, place) && Tip(b) is var (others, there) && place != null && there != null && words == others && Near(place, there);
    }

    /// <summary>What a tooltip has when nothing is said: one form says it, the other leaves it out.</summary>
    static readonly Regex Usual = new(@"\b(onDelay=300|offDelay=60000|offset[XY]=0), ");

    static (string Words, string Place) Tip(string tip)
    {
        const string beside = " beside ";
        int i = tip.LastIndexOf(beside, StringComparison.Ordinal);
        if (i < 0 || !Regex.IsMatch(tip[(i + beside.Length)..], @"^-?\d+(,-?\d+){3}$")) return (tip, null);
        string words = tip[..i].Replace("text=\"null\"", "text=none");
        var p = tip[(i + beside.Length)..].Split(',').Select(int.Parse).ToArray();
        if (Regex.Match(words, @"\boffsetX=(-?\d+)") is { Success: true } shift && int.Parse(shift.Groups[1].Value) is not 0 and var by)
        {
            words = words.Replace(shift.Value, "offsetX=0");
            p[2] += 2 * by;
        }
        words = Usual.Replace(words, "");      // after the shift: what is left of one is the usual 0
        if (words.Contains("tooltipAlign=1}")) p[3] = 0;
        return (words, string.Join(",", p));
    }

    /// <summary>What a tooltip says, or its data where it has no text.</summary>
    static string Words(string tip)
    {
        string words = Regex.Match(tip, "text=\"([^\"]*)") is { Success: true } m ? Regex.Replace(m.Groups[1].Value, @"<[^>]*>|\s+", " ").Trim() : tip;
        return words.Length > 40 ? words[..40] : words;
    }

    void SavePair(Difference d, Seen movie, Seen native)
    {
        if (outDir == null || movie.Picture == null || native.Picture == null) return;
        int w = movie.Picture.GetWidth(), h = Math.Max(movie.Picture.GetHeight(), native.Picture.GetHeight());
        using var pair = Image.CreateEmpty(w + native.Picture.GetWidth() + 8, h, false, movie.Picture.GetFormat());
        pair.BlitRect(movie.Picture, new Rect2I(0, 0, w, movie.Picture.GetHeight()), Vector2I.Zero);
        pair.BlitRect(native.Picture, new Rect2I(0, 0, native.Picture.GetWidth(), native.Picture.GetHeight()), new Vector2I(w + 8, 0));
        string file = $"{++pictures:000}-{Regex.Replace(d.Step + "-" + d.Subject, "[^A-Za-z0-9]+", "-")}.png";
        pair.SavePng(Path.Combine(outDir, file));
        Say("   " + file + " (movie, native)");
    }

    /// <summary>tests/behaviour/wanted.tsv: window, kind, subject, step (patterns) and the reason. "bag@KR" is the bag with
    /// data of that locale only, "bag@text150" the bag with the text at 150 percent, "bag@1280x720" the bag at that --size. "body&lt;=60" is the body as long as the
    /// two are no further apart than the report's 60, "window&lt;=500" of kind time the ms between them.</summary>
    void ReadWanted(string name)
    {
        string text = name + "@text" + WindowBehaviourCheck.Arg("--text", "100"), size = name + "@" + WindowBehaviourCheck.Arg("--size", "1920x1080"), here = name + "@" + Ms2.Ui.LobbyFeatures.LocaleOf(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir));
        // an exported game has no such file in it: --wanted FILE
        foreach (var line in Godot.FileAccess.GetFileAsString(WindowBehaviourCheck.Arg("--wanted", "res://tests/behaviour/wanted.tsv")).Split('\n'))
        {
            if (line.StartsWith('#') || line.Split('\t') is not [var of, var kind, var subject, var step, var reason] || of != name && of != "*" && of != here && of != text && of != size) continue;
            static Regex Whole(string p) => new("^(?:" + p + ")$", RegexOptions.Singleline);
            var most = Regex.Match(subject, @"^(.*)<=(\d+)$");
            wanted.Add(new Wanted(Whole(kind), Whole(most.Success ? most.Groups[1].Value : subject), Whole(step), reason.Trim()) { Most = most.Success ? int.Parse(most.Groups[2].ValueSpan) : int.MaxValue });
        }
    }

    // ---- the hands

    /// <summary>A point of the window on the screen; of a closed one, where it was.</summary>
    Vector2 At(double x, double y)
    {
        if (window.Dialog is { Host.Entity: Ms2.Avm2.Flash.AsDisplayObject e } d)
        {
            stage = d.View.GetGlobalTransformWithCanvas();
            scale = new Vector2((float)e.scaleX, (float)e.scaleY);      // the native map is drawn smaller on a small stage
            // a movie over the whole stage: the native window's corner, which has played before
            if (window.Drawn || !window.MovieCovers) corner = new Vector2((float)e.x, (float)e.y) - (window.Drawn ? default : window.Corner * scale);
        }
        return stage * (corner + new Vector2((float)x, (float)y) * scale);
    }

    /// <summary>The places of the native window's play in their order, for the movie's.</summary>
    readonly List<Vector2> places = new();
    int nextPlace;
    bool keeping;

    Vector2 Place(string text)
    {
        if (!window.PlacesMove) return window.Place(text);
        if (keeping) places.Add(window.Place(text));
        var at = places[nextPlace++];
        return Settings.OriginalInventory ? window.InMovie(text, at) : at;
    }

    Vector2 At(string place) { var p = Place(place); return At(p.X, p.Y); }

    /// <summary>The display tells of a pointer that was put somewhere in a motion of its own, now and then only frames later. The mouse
    /// has gone on by then: for that moment it would be back over the part it left.</summary>
    public override void _Input(InputEvent ev)
    {
        if (ev is not InputEventMouseMotion m || mouse.X < 0 || m.Position.DistanceTo(mouse) < 2) return;
        late++;
        GetViewport().SetInputAsHandled();
    }
    int late;

    void Move(Vector2 p, MouseButtonMask held = 0)
    {
        GetViewport().WarpMouse(p);     // a drop asks the display for the pointer, not the last event
        Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = p - mouse, ButtonMask = held });
        mouse = p;
    }

    void Button(MouseButton b, bool down, bool twice = false, bool shift = false) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = mouse, GlobalPosition = mouse, ButtonIndex = b, Pressed = down, DoubleClick = twice, ShiftPressed = shift,
        ButtonMask = down ? b == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left : 0,
    });

    async Task Press(Key key, bool down, int letter = 0)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = down });
        await Frames(1);
    }

    /// <summary>Two moves to the place: parts that were just made take the mouse with its second move over them. With the button
    /// held the mouse slides there as a hand does: what is picked up goes with it from the first pixels on.</summary>
    async Task To(Vector2 p, MouseButtonMask held = 0)
    {
        if (held != 0)
        {
            var from = mouse;
            int n = Math.Min(40, (int)(from.DistanceTo(p) / 6));
            for (int i = 1; i < n; i++) { Move(from.Lerp(p, i / (float)n), held); await Frames(1); }
        }
        Move(p + new Vector2(1, 0), held); await Frames(2);
        Move(p, held); await Frames(2);
    }

    async Task Tap(MouseButton b, bool twice = false, bool shift = false)
    {
        Button(b, true, twice, shift); await Frames(2);
        Button(b, false, false, shift); await Frames(2);
    }

    async Task Drag(Vector2 from, Vector2 to)
    {
        await To(from);
        Button(MouseButton.Left, true); await Frames(3);
        for (int i = 1; i <= 6; i++) { Move(from.Lerp(to, i / 6f), MouseButtonMask.Left); await Frames(3); }
        // the game asks every 50 ms whether the mouse is over a window, and a drop asks for the last answer
        await Frames(6);
        Button(MouseButton.Left, false); await Frames(2);
    }

    /// <summary>Carries out one step (docs: game/tests/behaviour/README.md).</summary>
    async Task Do(string step)
    {
        string verb = step.Split(' ')[0], rest = step[verb.Length..].Trim();
        switch (verb)
        {
            case "over": await To(At(rest), Input.IsMouseButtonPressed(MouseButton.Left) ? MouseButtonMask.Left : 0); break;
            case "out": await To(new Vector2(5, 5), Input.IsMouseButtonPressed(MouseButton.Left) ? MouseButtonMask.Left : 0); break;
            case "click": await To(At(rest)); await Tap(MouseButton.Left); break;
            case "right": await To(At(rest)); await Tap(MouseButton.Right); break;
            case "double": await To(At(rest)); await Tap(MouseButton.Left); await Tap(MouseButton.Left, twice: true); break;
            case "shift-click":
                await To(At(rest));
                await Press(Key.Shift, true); await Tap(MouseButton.Left, shift: true); await Press(Key.Shift, false);
                break;
            case "press": await To(At(rest)); Button(MouseButton.Left, true); await Frames(2); break;
            case "release": Button(MouseButton.Left, false); await Frames(2); break;
            case "drag" when rest.Split("->") is [var a, var b]: await Drag(At(a), b.Trim() == "outside" ? new Vector2(5, 5) : At(b)); break;
            case "pull" when rest.Split(" by ") is [var what, var by]:      // by the window's units
                var d = by.Split(',');
                var p = Place(what);
                await Drag(At(p.X, p.Y), At(p.X + float.Parse(d[0]), p.Y + float.Parse(d[1])));
                break;
            case "wheel":
                int space = rest.LastIndexOf(' '), n = int.Parse(rest[(space + 1)..]);
                await To(At(rest[..space]));
                for (int i = 0; i < Math.Abs(n); i++)
                {
                    var wheel = n > 0 ? MouseButton.WheelDown : MouseButton.WheelUp;
                    Button(wheel, true); Button(wheel, false); await Frames(2);
                }
                break;
            case "type":
                foreach (char ch in rest) { var key = (Key)char.ToUpperInvariant(ch); await Press(key, true, ch); await Press(key, false); }
                break;
            case "key": var k = Enum.Parse<Key>(rest); await Press(k, true); await Press(k, false); break;
            case "wait": await Frames((int)(60 * double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture))); break;
            case "server": window.Server(rest); await Frames(1); break;
            default: throw new ArgumentException("no step " + step);
        }
    }
}
