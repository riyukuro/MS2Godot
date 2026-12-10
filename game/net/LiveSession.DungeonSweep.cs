#if MS2_TESTHOOKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's dungeon sweep step (MS2_LIVE_COMBAT_STEP or "combat:" in MS2_LIVE_MOVES):
/// dsweep:&lt;list file&gt;[:&lt;clear secs&gt;[:&lt;first row&gt;[:&lt;rows&gt;]]] goes through each room of the list (one row per line:
/// room id, its first field, its field ids comma separated, its type; tab separated, '#' lines skipped) and for each:
/// the GM dungeon command (or, with MS2_DSWEEP_ENTER=room, the room window's enter request) makes the room and puts the pc in its lobby
/// (with MS2_DSWEEP_ENTER=here the pc is already in the room's lobby or field, entered the way a player does, e.g. a quest guide's goto
/// button: no enter request and no leave, so a quest the room clears is turned in after the step); a lobby that is not one of the room's fields is left by
/// the type 9 portal's request (RoomDungeon 9, PortalAction::SendRoomDungeon); the windows open on the field are listed; the
/// field's mobs are killed (the GM kill command) every few seconds and the trigger boxes visited in turn while none stands,
/// until the room's result (the closing photo, RoomDungeon 10/0x0B) or the reward window (DungeonReward) comes or the time
/// runs out; then the system menu's leave (OnLeaveFieldClick, its countdown box, RequestMoveField 1) and the field the pc
/// lands in. One tab separated line per room goes to MS2_DSWEEP_OUT, with the first step that broke; "live: dsweep row"
/// lines mark each room's part of the log, so the errors between them are the room's.
/// </summary>
public partial class LiveSession
{
    internal readonly record struct SweepRow(uint Room, int FirstMap, int[] Fields, string Type);

    /// <summary>The rows of a sweep list (room, first field, field ids, type; tab separated), '#' and blank lines skipped.</summary>
    internal static List<SweepRow> ReadSweepRows(IEnumerable<string> lines)
    {
        var rows = new List<SweepRow>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
            var c = line.Split('\t');
            if (c.Length < 2 || !uint.TryParse(c[0], out uint room) || !int.TryParse(c[1], out int first)) continue;
            int[] fields = c.Length > 2 ? c[2].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray() : [];
            if (fields.Length == 0) fields = [first];
            rows.Add(new SweepRow(room, first, fields, c.Length > 3 ? c[3] : ""));
        }
        return rows;
    }

    /// <summary>The open movies' type names (the dialog registry, <see cref="Ui.MovieDialog.Live"/>), sorted, space separated.</summary>
    static string OpenMovieNames() => string.Join(' ', Ui.MovieDialog.Live
        .Where(d => d.Host?.Entity != null && !d.IsClosed).Select(d => d.TypeName).Distinct().OrderBy(n => n, StringComparer.Ordinal));

    internal async Task<bool> DungeonSweepStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check, Func<IEnumerable<int>> aliveMobs)
    {
        if (!step.StartsWith("dsweep:", StringComparison.Ordinal)) return false;
        var a = step[7..].Split(':');
        int clearSecs = a.Length > 1 ? int.Parse(a[1]) : 120;
        int from = a.Length > 2 ? int.Parse(a[2]) : 0;
        int count = a.Length > 3 ? int.Parse(a[3]) : int.MaxValue;
        string outPath = TestHooks.Env(Hook.DSWEEP_OUT);
        bool roomEnter = TestHooks.Env(Hook.DSWEEP_ENTER) == "room";
        bool here = TestHooks.Env(Hook.DSWEEP_ENTER) == "here";
        if (!File.Exists(a[0]) || string.IsNullOrEmpty(outPath)) { check($"{step}: the list file and MS2_DSWEEP_OUT", false); return true; }
        var rows = ReadSweepRows(File.ReadLines(a[0])).Skip(from).Take(count).ToList();
        if (!File.Exists(outPath))
            File.WriteAllText(outPath, "room\ttype\tresult\tbroke\tlobby\tfields\twindows_field\ttimer\tscore\tbossbar\tmobs_killed\tboxes\tphoto\treward\treturn\tsecs\n");
        int passed = 0;
        foreach (var row in rows)
        {
            if (!IsInstanceValid(hud)) { check($"{step}: the hud was freed (disconnected) before row {row.Room}", false); break; }
            var t0 = DateTime.UtcNow;
            int? home = FieldId;
            GD.Print($"live: dsweep row {row.Room} begin (type {row.Type}, from field {home})");
            var errors = new List<string>();
            int timers = 0, scores = 0, rewards = 0, photos = 0;
            byte photoResult = 255;
            var visited = new List<int>();
            void OnErr(int code, int arg) => errors.Add($"room-error {code}/{arg}");
            void OnMatchErr(Ms2.Net.Packets.DungeonMatchError e) => errors.Add($"match-error {e}");
            void OnTimer(Ms2.Net.Packets.RoomTimerMessage m) => timers++;
            void OnScore(Ms2.Net.Packets.FieldGameScoreBoardPacket p) => scores++;
            void OnReward(Ms2.Net.Packets.DungeonRewardPacket p) => rewards++;
            void OnPhoto(byte r, IReadOnlyList<Ms2.Net.Packets.ClosingPhotoEntry> e) { photos++; photoResult = r; }
            void OnField(int map, long ms) => visited.Add(map);
            RoomDungeonErrorReceived += OnErr; DungeonMatchErrorReceived += OnMatchErr; RoomTimerReceived += OnTimer;
            ShadowExpeditionReceived += OnScore; DungeonRewardReceived += OnReward; DungeonClosingPhotoReceived += OnPhoto; FieldEntered += OnField;
            string broke = "", lobby = "", windows = "", bossbar = "closed", reward = "", back = "";
            int kills = 0, boxes = 0, portals = 0, uses = 0;
            try
            {
                // 1. enter: the GM dungeon command, the lobby; MS2_DSWEEP_ENTER=room (a server without the command): the room
                // window's solo enter request (RoomDungeon 2, UIDungeonRoomInfo::RequestEntry @0x1412b6250) without portal or ticket
                LastFieldEntranceRefusal = null;
                if (here) { }
                else if (roomEnter) SendParty(new Ms2.Net.Packets.RoomDungeonEntryRequest(row.Room, false, 0, false));
                else hud.SubmitChatLine($"/dungeon {row.Room}");
                if (!here) await until(() => FieldId != home || errors.Count > 0 || LastFieldEntranceRefusal != null, 60 * 30);
                if (FieldId == home && !here)
                {
                    broke = LastFieldEntranceRefusal is { } fe ? $"enter: refused (FieldEntrance result {fe.Result}, limit type {fe.Type})"
                        : errors.Count > 0 ? $"enter: {string.Join(' ', errors)}" : "enter: no field change in 30 s";
                    continue;
                }
                lobby = $"{FieldId}";
                await frames(120);
                // 2. the room's first field (a lobby outside the room's fields: stand in the lobby's type-9 enter portal
                //    and use it through PortalAction::UsePortal (actionkeyobject.cpp:853, MyPC::FUN_141528e50 mypc.cpp:2772)
                //    after position sync, rather than sending RoomDungeonPortalRequest from the lobby spawn)
                if (FieldId is int lf && !row.Fields.Contains(lf))
                {
                    var enter = Portals?.All.FirstOrDefault(p => p.HasEntity && p.HasBox && p.Type == 9)
                        ?? Portals?.All.FirstOrDefault(p => p.Glow && p.HasEntity && p.HasBox && row.Fields.Contains(p.TargetMap));
                    if (enter != null && hud.GetTree().GetFirstNodeInGroup(World.FieldContents.Group) is World.FieldContents lobbyFc && lobbyFc.StandInPortal(enter.Id))
                    {
                        for (int tryNo = 0; tryNo < 3 && FieldId == lf && errors.Count == 0; tryNo++)
                        {
                            if (tryNo > 0) lobbyFc.StandInPortal(enter.Id);
                            await frames(60 * 3);
                            if (FieldId != lf) break;
                            PortalAction.MovedByPortal();
                            if (lobbyFc.LivePortalPoll()) lobbyFc.LivePortalUse();
                            await until(() => FieldId != lf || errors.Count > 0, 60 * 8);
                        }
                    }
                    else
                    {
                        SendParty(new Ms2.Net.Packets.RoomDungeonPortalRequest());
                        await until(() => FieldId != lf || errors.Count > 0, 60 * 30);
                    }
                    if (FieldId == lf) { broke = errors.Count > 0 ? $"field: {string.Join(' ', errors)}" : "field: the lobby's portal request moved nothing in 30 s"; continue; }
                }
                await frames(180);
                if (FieldId is not int fid || !row.Fields.Contains(fid)) { broke = $"field: landed in {FieldId}, not one of the room's fields"; continue; }
                windows = OpenMovieNames();
                shot($"dsweep_{row.Room}_field.png");
                // 3. the fight: the mobs killed every 4 s; while none stands, the trigger boxes visited in turn (a room's waves start from a box)
                bool Ended() => photos > 0 || rewards > 0 || hud.DungeonRewardText().StartsWith("open", StringComparison.Ordinal);
                var deadline = DateTime.UtcNow.AddSeconds(clearSecs);
                int boxField = -1;
                var tried = new HashSet<string>(); var boxSeen = new HashSet<int>();
                var killedOnce = new HashSet<int>(); var stuck = new HashSet<int>(); int killField = FieldId ?? -1;
                DateTime? outSince = null;
                var nextState = DateTime.UtcNow;     // the loop's state line, every 30 s: what it waits on when a room gives no result
                while (!Ended() && DateTime.UtcNow < deadline)
                {
                    // object ids are per field (the boss field hands out the first field's ids again): a new field starts the sets over
                    if (FieldId != killField) { killField = FieldId ?? -1; killedOnce.Clear(); stuck.Clear(); }
                    // a failed room (a defend target lost, the trigger's fail branch) moves the pc out with no result: the row ends
                    // once the pc has stood 15 s outside the room's fields
                    if (FieldId is int inField && !row.Fields.Contains(inField))
                    {
                        outSince ??= DateTime.UtcNow;
                        if (DateTime.UtcNow - outSince.Value > TimeSpan.FromSeconds(15)) { broke = $"clear: the room moved the pc out to {inField} with no result ({kills} kills, {boxes} box visits)"; break; }
                        await frames(60); continue;
                    }
                    outSince = null;
                    // a pc the mobs killed is revived for free (the revival dialog), as the walk's alive step does
                    if (Me.Dead)
                    {
                        await until(() => hud.RevivalUiUp(), 60 * 10);
                        GD.Print($"live: dsweep row {row.Room}: dead, free revive {(hud.ReviveScripted(1) ? "sent" : "no dialog")}");
                        await until(() => !Me.Dead, 60 * 15);
                        await frames(30);
                        continue;
                    }
                    // the mobs alive that two kills left standing (an invincible or trigger-held one) no longer hold the walk up; a corpse
                    // (dead, its body not taken off yet) is not alive
                    var alive = aliveMobs().Where(id => !stuck.Contains(id) && !NpcDead(id)).ToHashSet();
                    if (DateTime.UtcNow >= nextState)
                    {
                        nextState = DateTime.UtcNow.AddSeconds(30);
                        GD.Print($"live: dsweep row {row.Room}: field {FieldId}, {alive.Count} alive, {stuck.Count} left standing, {LiveNpcs.Count(n => !NpcDead(n.ObjectId))} field npcs not dead, {kills} kills, {boxes} box visits, {uses} object uses, {portals} portals, scene {(Cinematic.KeyMode ? "key mode" : Cinematic.IsShowing ? "showing" : "none")}");
                    }
                    if (alive.Count > 0)
                    {
                        foreach (int id in alive) if (killedOnce.Contains(id)) stuck.Add(id);
                        killedOnce.UnionWith(alive);
                        if (alive.All(stuck.Contains)) continue;
                        hud.SubmitChatLine("/kill all mob"); kills++; await frames(60 * 4); continue;
                    }
                    // a running scene holds the pc (the cinematic key mode, a showing pane): no box, portal or object is taken until it
                    // ends, so a scene's boxes come in its order (02000254: the 901 scene spawns Devilina, spawn 106, only once a pc
                    // stands in 902; a visit to 903 before that clears the room on monster_dead 106 with no such monster)
                    if (Cinematic.KeyMode || Cinematic.IsShowing) { await frames(60); continue; }
                    if (FieldId != boxField) { boxField = FieldId ?? -1; boxSeen.Clear(); tried.Clear(); }
                    // an enabled portal into one of the room's fields not walked yet (the boss field past the first one); PortalAction
                    // takes a portal on its glow (PortalEnable) alone, so a hidden one still moves (the Golden Tower floors' exits)
                    var next = Portals?.All.FirstOrDefault(p => p.Glow && p.HasEntity && p.HasBox && p.TargetMap != 0 && p.TargetMap != FieldId
                        && row.Fields.Contains(p.TargetMap) && !visited.Contains(p.TargetMap));
                    if (next != null && hud.GetTree().GetFirstNodeInGroup(World.FieldContents.Group) is World.FieldContents fc && fc.StandInPortal(next.Id))
                    {
                        int at = FieldId ?? -1;
                        // the server checks the box against the position its last sync gave (MoveFieldHandler), which follows a
                        // put-down by up to a second or two: the request waits for it, and a refused one is tried again in place
                        for (int tryNo = 0; tryNo < 3 && FieldId == at; tryNo++)
                        {
                            if (tryNo > 0) fc.StandInPortal(next.Id);
                            await frames(60 * 3);
                            if (FieldId != at) break;
                            // DAT_143ab288c = 0 (mypc.cpp:2772): the latch of the portal used last (a refused try, or an auto-enter portal
                            // that fired while the put-down was still syncing) would keep Poll from picking it again
                            PortalAction.MovedByPortal();
                            if (fc.LivePortalPoll()) fc.LivePortalUse();
                            await until(() => FieldId != at, 60 * 8);
                        }
                        await until(() => FieldId != at, 60 * 10);
                        portals++;
                        if (FieldId == at) visited.Add(next.TargetMap);     // not taken: not tried again
                        await frames(180);
                        continue;
                    }
                    // the next target is the one nearest the pc, as a player walks the room: a reactable interact object (the trigger
                    // waits for its use: SetInteractObject 1, then its return to 0) or a trigger box not stood in yet this round (a
                    // room's waves start from a box). Nearest first keeps a scene's boxes in the room's order (02000254: entry -> 901,
                    // not pillar 10000442 inside 903, whose visit cleared the room before the 902 scene spawned Devilina)
                    var io = InteractObjects;
                    var trig = triggerField != null && IsInstanceValid(triggerField) ? triggerField.Triggers : null;
                    if (player == null || !IsInstanceValid(player)) { await frames(60 * 2); continue; }
                    var pcAt = player.GlobalPosition;
                    // a used object leaves the tried set once it is seen back at 0: a trigger that makes it reactable again wants a
                    // second use (02000293: set05 used during the opening scene opens its door, then the random pick 5 turns the
                    // same spot's answer 10000531 back to 1 and waits for its use)
                    if (io != null && tried.Count > 0) foreach (var o in io.All) if (o.State != 1) tried.Remove(o.Name);
                    var objs = io?.All.Where(o => o.State == 1 && o.Kind != Ms2.Net.Packets.InteractObjectMessage.KindGathering && !tried.Contains(o.Name))
                        .Select(o => (obj: o, at: FieldBuilder.ToGodotPoint(o.Position))).ToList() ?? new();
                    var boxIds = trig?.BoxIds ?? Array.Empty<int>();
                    if (boxIds.Count > 0 && boxIds.All(boxSeen.Contains)) boxSeen.Clear();     // every box stood in: the next round
                    var boxPts = boxIds.Where(id => !boxSeen.Contains(id)).Select(id => (id, at: trig.BoxCenter(id)))
                        .Where(b => b.at != null).Select(b => (b.id, at: FieldBuilder.ToGodotPoint(b.at.Value))).ToList();
                    var obj = objs.OrderBy(o => o.at.DistanceSquaredTo(pcAt)).FirstOrDefault();
                    var box = boxPts.OrderBy(b => b.at.DistanceSquaredTo(pcAt)).FirstOrDefault();
                    bool takeObj = obj.obj != null && (boxPts.Count == 0 || obj.at.DistanceSquaredTo(pcAt) <= box.at.DistanceSquaredTo(pcAt));
                    if (takeObj)
                    {
                        tried.Add(obj.obj.Name);
                        GD.Print($"live: dsweep use {obj.obj.Name} row {obj.obj.RowId} state {obj.obj.State} at {obj.obj.Position}");
                        player.GlobalPosition = obj.at + new Vector3(0, 5, 0); player.Velocity = Vector3.Zero;
                        await frames(90);
                        await PressActionKey(frames);
                        await until(() => !io.IsCasting, 60 * 15);
                        uses++;
                        await frames(60);
                        continue;
                    }
                    if (boxPts.Count > 0)
                    {
                        boxSeen.Add(box.id);
                        player.GlobalPosition = box.at + new Vector3(0, 5, 0); player.Velocity = Vector3.Zero;
                        boxes++;
                    }
                    await frames(60 * 2);
                }
                if (hud.BossBarText() is { } bb && bb.StartsWith("open", StringComparison.Ordinal)) bossbar = bb;
                if (!Ended() && broke == "") broke = $"clear: no result in {clearSecs} s ({kills} kills, {portals} portals, {uses} object uses, {boxes} box visits, {stuck.Count} mobs left standing)";
                // 4. the result: the reward window
                if (Ended()) { await until(() => hud.DungeonRewardText().StartsWith("open", StringComparison.Ordinal), 60 * 20); await frames(60); }
                reward = hud.DungeonRewardText();
                if (Ended() && !reward.StartsWith("open", StringComparison.Ordinal) && broke == "") broke = "reward: the result came, the reward window did not open in 20 s";
                shot($"dsweep_{row.Room}_end.png");
            }
            finally
            {
                // the handlers go first: a lost session frees the hud, and the calls below must not keep them hung on the session
                RoomDungeonErrorReceived -= OnErr; DungeonMatchErrorReceived -= OnMatchErr; RoomTimerReceived -= OnTimer;
                ShadowExpeditionReceived -= OnScore; DungeonRewardReceived -= OnReward; DungeonClosingPhotoReceived -= OnPhoto; FieldEntered -= OnField;
                // 5. leave: the system menu's leave field box, its countdown, RequestMoveField 1; a GM warp home when that fails
                if (!IsInstanceValid(hud)) { if (broke == "") broke = "session: the hud was freed (disconnected)"; }
                else if (FieldId != home && !here)
                {
                    int? at = FieldId;
                    bool asked = hud.LeaveFieldScripted();
                    await until(() => FieldId != at, 60 * 25);
                    await frames(120);
                    back = $"{FieldId}{(FieldId == home ? "" : $" (not {home})")}{(asked ? "" : " (no leave box)")}";
                    if (FieldId == at || FieldId != home)
                    {
                        if (broke == "") broke = FieldId == at ? "leave: the leave box moved nothing in 25 s" : $"leave: landed in {FieldId}, not {home}";
                        if (home is int h) { hud.SubmitChatLine($"/warp {h}"); await until(() => FieldId == h, 60 * 30); await frames(120); }
                    }
                    hud.CloseAllDialogsScripted();
                }
                string result = broke == "" ? "pass" : "fail";
                if (broke == "") passed++;
                string photo = photos > 0 ? $"{photos} result {photoResult}" : "none";
                string line = string.Join('\t', row.Room, row.Type, result, broke, lobby, string.Join(',', visited), windows, timers, scores, bossbar, kills, boxes,
                    photo, reward.Replace('\t', ' '), back, $"{(DateTime.UtcNow - t0).TotalSeconds:0}");
                File.AppendAllText(outPath, line + "\n");
                GD.Print($"live: dsweep row {row.Room} end {result}{(broke == "" ? "" : ": " + broke)}");
            }
        }
        check($"{step}: {passed}/{rows.Count} rooms passed", passed == rows.Count);
        return true;
    }

    /// <summary>
    /// The live run's matchmaking step: msearch:&lt;page&gt;:&lt;room ids slash separated, or none&gt;:&lt;secs&gt;[:&lt;wait frames&gt;] opens the
    /// search dialog (0x4f1c), sets the page's rooms as the picker's OK does (none: the empty set, the dialog's own "every room" search)
    /// and presses the page's find button (PartyDungeonMatchRequest) after the wait. A client that leads a party of two or more while it
    /// searches presses cancel once (PartyDungeonMatchCancelRequest: a group with a found member and enough users is matched on the
    /// leader's cancel). The match's yes / no box (s_party_match_dungeon, the 0x1f notify) is answered yes (RoomDungeon enter 0), then
    /// the field the pc lands in, a shot, the leave and the party left. One tab separated line goes to MS2_MSEARCH_OUT.
    /// </summary>
    internal async Task<bool> DungeonMatchStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (step.StartsWith("msub:", StringComparison.Ordinal))
        {
            // msub:<button>: the search dialog's sub panel button (OnSubButton: a room dialog group, the party search window, or a lobby's
            // RoomDungeon request); the dialogs open afterwards and the field moved to are logged, then back home
            int i = int.Parse(step[5..]);
            int? from = FieldId;
            hud.DungeonSearchScripted();
            await frames(120);
            hud.DungeonSearchSubScripted(i);
            await until(() => FieldId != from, 60 * 8);
            await frames(120);
            string moved = FieldId != from ? $"field {FieldId}" : "no field change";
            shot($"msub_{i}.png");
            GD.Print($"live: msub {i}: {moved}, open {OpenMovieNames()}");
            check($"msub {i}: {moved}", true);
            if (FieldId != from && from is int h)
            {
                int? at = FieldId;
                hud.LeaveFieldScripted();
                await until(() => FieldId != at, 60 * 25); await frames(120);
                if (FieldId != h) { hud.SubmitChatLine($"/warp {h}"); await until(() => FieldId == h, 60 * 30); await frames(120); }
            }
            hud.CloseAllDialogsScripted();
            return true;
        }
        if (!step.StartsWith("msearch:", StringComparison.Ordinal)) return false;
        var a = step[8..].Split(':');
        int page = int.Parse(a[0]);
        uint[] rooms = a[1] is "" or "none" ? [] : a[1].Split('/').Select(uint.Parse).ToArray();
        int secs = a.Length > 2 ? int.Parse(a[2]) : 120;
        int wait = a.Length > 3 ? int.Parse(a[3]) : 0;
        string outPath = TestHooks.Env(Hook.MSEARCH_OUT);
        var t0 = DateTime.UtcNow;
        int? home = FieldId;
        var errors = new List<string>();
        void OnErr(int code, int arg) => errors.Add($"room-error {code}/{arg}");
        void OnMatchErr(Ms2.Net.Packets.DungeonMatchError e) => errors.Add($"match-error {e}");
        RoomDungeonErrorReceived += OnErr; DungeonMatchErrorReceived += OnMatchErr;
        string broke = "", available = "", party = "", field = "", back = "", boxText = "";
        bool cancelled = false;
        try
        {
            if (!hud.DungeonSearchScripted()) { broke = "open: the search dialog did not open"; return true; }
            await frames(120);
            available = string.Join('/', hud.DungeonSearchAvailableScripted());
            GD.Print($"live: msearch {step}: {hud.DungeonSearchText()}, available {available}");
            await frames(wait);
            hud.DungeonSearchFindScripted(page, rooms);
            await frames(60);
            shot($"msearch_p{page}_find.png");
            string confirm = hud.CommonTextScripted("s_party_match_dungeon");
            Ms2.Ui.Hud.MessageBoxData box = null;
            var deadline = DateTime.UtcNow.AddSeconds(secs);
            while (DateTime.UtcNow < deadline && box == null)
            {
                await frames(30);
                if (Ms2.Ui.Hud.MessageBoxQueue.Current() is { } b && b.Msg == confirm) { box = b; break; }
                if (!cancelled && Party.IsInParty && Party.IsLeader(CharacterId) && Party.Members.Count >= 2)
                {
                    await frames(120);
                    if (Ms2.Ui.Hud.MessageBoxQueue.Current() is { } b2 && b2.Msg == confirm) { box = b2; break; }
                    cancelled = hud.DungeonSearchCancelScripted();
                    GD.Print($"live: msearch {step}: party of {Party.Members.Count}, the leader's cancel {(cancelled ? "sent" : "not sent")}");
                }
            }
            party = $"{Party.Members.Count}";
            if (box == null) { broke = $"match: no match box in {secs} s{(errors.Count > 0 ? " (" + string.Join(' ', errors) + ")" : "")} (party {party}, cancel {(cancelled ? "sent" : "not sent")})"; return true; }
            boxText = box.Msg;
            shot($"msearch_p{page}_box.png");
            hud.BagBoxAnswerScripted(box, 0, "");
            await until(() => FieldId != home || errors.Count > 0, 60 * 30);
            if (FieldId == home) { broke = $"enter: no field change in 30 s after yes{(errors.Count > 0 ? " (" + string.Join(' ', errors) + ")" : "")}"; return true; }
            await frames(180);
            field = $"{FieldId}";
            shot($"msearch_p{page}_field.png");
        }
        finally
        {
            RoomDungeonErrorReceived -= OnErr; DungeonMatchErrorReceived -= OnMatchErr;
            if (!IsInstanceValid(hud)) { if (broke == "") broke = "session: the hud was freed (disconnected)"; }
            else
            {
                if (FieldId != home)
                {
                    int? at = FieldId;
                    bool asked = hud.LeaveFieldScripted();
                    await until(() => FieldId != at, 60 * 25);
                    await frames(120);
                    back = $"{FieldId}";
                    if (FieldId != home && home is int h) { if (broke == "") broke = $"leave: landed in {FieldId}, not {h}"; hud.SubmitChatLine($"/warp {h}"); await until(() => FieldId == h, 60 * 30); await frames(120); }
                }
                if (Party.IsInParty) { SendParty(new Ms2.Net.Packets.PartyLeaveRequest()); await until(() => !Party.IsInParty, 60 * 10); }
                hud.CloseAllDialogsScripted();
            }
            string result = broke == "" ? "pass" : "fail";
            if (!string.IsNullOrEmpty(outPath))
            {
                if (!File.Exists(outPath)) File.WriteAllText(outPath, "character\tpage\trooms\tresult\tbroke\tavailable\tparty\tbox\tfield\treturn\tsecs\n");
                File.AppendAllText(outPath, string.Join('\t', CharacterId, page, a[1], result, broke, available, party, boxText.Replace('\t', ' ').Replace('\n', ' '),
                    field, back, $"{(DateTime.UtcNow - t0).TotalSeconds:0}") + "\n");
            }
            check($"{step}: {(broke == "" ? $"matched, entered {field}, back in {back}" : broke)}", broke == "");
        }
        return true;
    }
}
#endif
