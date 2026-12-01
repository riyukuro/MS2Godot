using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// CQuestNavigator (questnavigator.cpp) and UIQuestNavigation (uiquestnavigation.cpp) in the field's HUD: the navigator
/// keeps the tracked quest and its trace, the movie draws the markers over the player, the quest npcs, interact objects and
/// the portal on the path. Both start when the field's contents are up (the client's NotifyCreateMyPC, the object notifies,
/// NotifyCompleteMyPC), and each frame runs the navigator (FUN_140c99ee0) and then the movie (vfunc_15).
/// <para>
/// STILL-OPEN: the beam effect is not drawn from the
/// navigator (the offline beam is <see cref="World.QuestGuide"/>); an interact object counts as active (CInteractObject m_nState == 1) whatever its
/// server state; an npc's anchor is its root raised by its model height, not its "Eff_UI" node.
/// </para>
/// </summary>
public partial class HudScene
{
    QuestNavigator questNavigator;
    QuestNavigationController questNavigation;
    Control questNavigationSlot;
    Action unwatchQuestNavigation;
    bool questNavigationOpened;                        // tried once per HUD: an open without a quest log is not retried each frame
    /// <summary>The tracked quest id (game option Etc m_n30 / tracingQuestID): read on NotifyCreateMyPC, written by SelectQuest,
    /// which saves the character file when it changes (questnavigator.cpp:290-299).</summary>
    static int questNavigationTracked
    {
        get => (int)GameOptions.Etc.TracingQuestId;
        set
        {
            if (GameOptions.Etc.TracingQuestId == (uint)value) return;
            GameOptions.Etc.TracingQuestId = (uint)value;
            GameOptions.SaveCharacterSettings();
        }
    }
    static QuestNavigationMap questNavigationMap;      // CQuestNavigationMap's trace table, built once per run
    readonly Dictionary<int, World.FieldNpcs.Placed> questNavigationNpcs = new();
    // the field's interact objects by name: their row id and position, read once at open (the entities do not move)
    readonly Dictionary<string, (int RowId, Vec3 Position)> questNavigationProps = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int, World.FieldPortals.Portal> questNavigationPortalById = new();
    readonly List<TracePortal> questNavigationPortals = new();
    readonly List<World.FieldPortals.Portal> questNavigationPortalSources = new();     // questNavigationPortals' portals, same order
    MovieDialog questNavigationMovie;

    void QuestNavigationSlot(Control ui) =>
        ui.AddChild(questNavigationSlot = new Control { Name = "uiquestnavigation", MouseFilter = Control.MouseFilterEnum.Ignore });

    /// <summary>The field is up: the navigator and the movie are made and every object of the field gets its marker.</summary>
    void OpenQuestNavigation(World.FieldContents fc)
    {
        questNavigationOpened = true;
        var log = QuestLogSource();
        if (log == null || questTable == null) return;
        try { questNavigationMap ??= new QuestNavigationMap(questTable, fieldMeta, QuestMapGraph.Shared(assets.Packs).Graph); }
        catch (Exception e) { GD.PushWarning("quest navigation map: " + e.Message); }
        var live = Ms2Godot.Net.LiveSession.Instance;
        int FieldNow() => live?.FieldId is int f and not 0 ? f : fc.FieldId;
        var nav = questNavigator = new QuestNavigator(questTable, log.State)
        {
            Map = questNavigationMap,
            FieldId = FieldNow,
            PlayerPosition = QuestNavigationPlayer,
            NearestNpc = QuestNavigationNearestNpc,
            NearestInteract = QuestNavigationNearestInteract,
            NearestLiftable = QuestNavigationNearestLiftable,
            Portals = () => questNavigationPortals,
            CanShowBeam = QuestBeamAllowed,
            LoadTracked = () => questNavigationTracked,
            SaveTracked = id => questNavigationTracked = id,
        };
        try { nav.Strings = QuestStrings.Load(assets.Packs, GameOptions.StringLanguage); }
        catch (Exception e) { GD.PushWarning("quest navigation strings: " + e.Message); }

        var c = questNavigation = new QuestNavigationController
        {
            FieldId = FieldNow,
            CanShowBeam = QuestBeamAllowed,
            PlayerPosition = () => QuestNavigationPlayer() is { } p ? new QuestNavigationController.Point((float)p.X, (float)p.Y, (float)p.Z) : null,
            NpcDead = id => questNavigationNpcs.TryGetValue(id, out var n) ? QuestNavigationNpcDead(id, n) : null,
            NpcAnchor = id => questNavigationNpcs.TryGetValue(id, out var n) ? NpcAnchorOf(n) : null,
            PropActive = name => questNavigationProps.ContainsKey(name) ? true : null,
            PropPosition = name => questNavigationProps.TryGetValue(name, out var e) ? new QuestNavigationController.Point((float)e.Position.X, (float)e.Position.Y, (float)e.Position.Z) : null,
            LiftState = name => live?.Liftables.Find(name)?.State,
            LiftPosition = name => live?.Liftables.Find(name) is { } l ? new QuestNavigationController.Point((float)l.Position.X, (float)l.Position.Y, (float)l.Position.Z) : null,
            PortalPosition = id => questNavigationPortalById.TryGetValue(id, out var p) ? new QuestNavigationController.Point((float)p.Position.X, (float)p.Position.Y, (float)p.Position.Z) : null,
            PortalShown = id => questNavigationPortalById.TryGetValue(id, out var p) && p.Visible,
            Project = ProjectQuestNavigation,
            NpcNametagOffset = World.FieldContents.Constants(assets.Packs).Float("OffsetNpcNametag", 5),
        };
        // NotifyCreateMyPC: the tracked quest back; the quest guide lists its entities with the navigator's state
        // (SetQuestNavigationState), so a tracked id the restore dropped is listed again without the top slot
        int trackedBefore = questNavigationTracked;
        nav.OnCreateMyPc();
        if (nav.Result.QuestId != trackedBefore) questGuideSide?.QueueRebuild();
        // the object notifies: OnAddNpc, OnAddInteract, OnAddPortal
        // offline the field's own spawns; live the npcs of FieldAddNpc, those made before the field was up and then each add
        // and remove as it comes (OnFieldAddNpc / OnFieldRemoveNpc)
        int offlineId = 0;
        foreach (var n in fc.SpawnedNpcs)
            AddQuestNavigationNpc(n.ObjectId != 0 ? n.ObjectId : --offlineId, n);      // offline npcs have no object id: a negative key
        if (live != null)
            foreach (var n in live.LiveNpcs)
                AddQuestNavigationNpc(n.ObjectId, n);
        foreach (var e in fc.Map?.Entities ?? Enumerable.Empty<FieldEntity>())
        {
            if (!e.HasMixin("MS2InteractObject") || string.IsNullOrEmpty(e.Name)) continue;
            int rowId = (int)e.Number("interactID");
            if (rowId <= 0) continue;
            questNavigationProps[e.Name] = (rowId, e.Position);
            c.AddInteract(e.Name, rowId, MinimapIcons.InteractRowOf(assets.Packs, rowId).type);
        }
        // OnAddLiftable: a marker for every lift bound to its field entity (NotifyAddLiftable at BindEntity); those attached
        // before this open are listed here, the later ones come through FieldLiftAdded
        if (live != null)
            foreach (var l in live.Liftables.All)
                if (l.HasEntity) c.AddLiftable(l.Name, l.ItemId);
        foreach (var p in fc.Portals.All)
        {
            questNavigationPortalById[p.Id] = p;
            if (p.TargetField != 0)
            {
                questNavigationPortals.Add(new TracePortal(p.TargetField, p.Position.X, p.Position.Y, p.Position.Z, p.Visible));
                questNavigationPortalSources.Add(p);
            }
            c.AddPortal(p.Id);
        }
        // NotifyCompleteMyPC: the player's marker, the beam and the context
        c.CompleteMyPc();
        nav.OnCompleteMyPc();

        questNavigationMovie = new MovieDialog(assets, c, NewModel(), ScreenMode.PixelSize(GetWindow()));
        questNavigationSlot.AddChild(questNavigationMovie);

        if (live != null)
        {
            // UIQuestEventListener: slot 1 on a start, slot 3 on progress, slots 2 / 5 when the quest leaves, slot 6 on tracking
            Action<int> onStarted = id => { if (log.State.Get(id) is { } r) nav.OnQuestAccepted(r); };
            Action<int> onProgress = _ => nav.OnQuestProgress();
            Action<int> onChanged = id =>
            {
                if (id == 0) { nav.OnQuestProgress(); if (!nav.IsSelected(0) && log.State.Get(nav.Result.QuestId) is not { State: 1 }) nav.OnQuestDropped(nav.Result.QuestId); return; }
                if (log.State.Get(id) is { State: 1 } r) nav.OnQuestTracking(r);
                else nav.OnQuestDropped(id);
            };
            live.Quests.Started += onStarted;
            live.Quests.ProgressUpdated += onProgress;
            live.Quests.Changed += onChanged;
            Action<World.FieldNpcs.Placed> onNpcAdded = n => AddQuestNavigationNpc(n.ObjectId, n);
            Action<int> onNpcRemoved = id =>
            {
                // NotifyRemoveNpc: the marker goes before the npc is freed
                if (questNavigationNpcs.Remove(id)) questNavigation?.RemoveNpc(id);
            };
            live.NpcAdded += onNpcAdded;
            live.NpcRemoved += onNpcRemoved;
            Action<Ms2.Ui.LiftableObjects.Lift> onLiftAdded = l => questNavigation?.AddLiftable(l.Name, l.ItemId);
            live.Liftables.FieldLiftAdded += onLiftAdded;
            unwatchQuestNavigation = () =>
            {
                live.Quests.Started -= onStarted;
                live.Quests.ProgressUpdated -= onProgress;
                live.Quests.Changed -= onChanged;
                live.NpcAdded -= onNpcAdded;
                live.NpcRemoved -= onNpcRemoved;
                live.Liftables.FieldLiftAdded -= onLiftAdded;
            };
        }
    }

    /// <summary>The frame: the navigator's trace, then the movie's markers from its result and context.</summary>
    void QuestNavigationTick()
    {
        if (questNavigator == null) return;
        // IsShown each frame: a portal the server shows or hides after the field is up
        for (int k = 0; k < questNavigationPortals.Count; k++)
            if (questNavigationPortals[k].Shown != questNavigationPortalSources[k].Visible)
                questNavigationPortals[k] = questNavigationPortals[k] with { Shown = questNavigationPortalSources[k].Visible };
        questNavigator.Frame();
        questNavigation.Tick(questNavigator.Result, questNavigator.Context);
    }

    void CloseQuestNavigation()
    {
        unwatchQuestNavigation?.Invoke();
        unwatchQuestNavigation = null;
        questNavigation?.Unload();
        questNavigator = null;
        questNavigation = null;
        if (questNavigationMovie != null && IsInstanceValid(questNavigationMovie)) questNavigationMovie.QueueFree();
        questNavigationMovie = null;
    }

    /// <summary>
    /// A field move keeps the HUD: the navigator, the movie and the old field's npcs, interact objects and portals go, and
    /// the next field's load opens them again (the client's field leave and NotifyCreateMyPC / NotifyCompleteMyPC).
    /// </summary>
    void ResetQuestNavigation()
    {
        CloseQuestNavigation();
        questNavigationNpcs.Clear();
        questNavigationProps.Clear();
        questNavigationPortalById.Clear();
        questNavigationPortals.Clear();
        questNavigationPortalSources.Clear();
        questNavigationOpened = false;
    }

    /// <summary>For the field move check: open, the movie, the portal entries and the npc entries whose node is freed.</summary>
    internal (bool Opened, MovieDialog Movie, int Portals, int FreedNpcs) QuestNavigationState
    {
        get
        {
            int freed = 0;
            foreach (var n in questNavigationNpcs.Values) if (n.Root == null || !IsInstanceValid(n.Root) || n.Root.IsQueuedForDeletion()) freed++;
            return (questNavigationOpened, questNavigationMovie, questNavigationPortalById.Count, freed);
        }
    }

    /// <summary>
    /// For the field move check: the main thread's bytes over <paramref name="frames"/> frames of the HUD's own part of
    /// the trace (FindNearestNpc over every npc of the field, with its IsDead test, then the frame's portal IsShown sync and
    /// the navigator), after ten warm-up frames; and how many npcs the search went over.
    /// </summary>
    internal (long Bytes, int Npcs) QuestNavigationFrameBytes(int frames)
    {
        var ids = new HashSet<int>();
        foreach (var n in questNavigationNpcs.Values) if (n.Row != null) ids.Add(n.Row.Id);
        for (int i = 0; i < 10; i++) { QuestNavigationNearestNpc(ids); QuestNavigationTick(); }
        long b = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++) { QuestNavigationNearestNpc(ids); QuestNavigationTick(); }
        return (GC.GetAllocatedBytesForCurrentThread() - b, questNavigationNpcs.Count);
    }

    /// <summary>OnAddNpc: the npc's marker (NotifyAddNpc) by its object id.</summary>
    void AddQuestNavigationNpc(int id, World.FieldNpcs.Placed n)
    {
        if (questNavigation == null || n?.Row == null) return;
        questNavigationNpcs[id] = n;
        questNavigation.AddNpc(id, n.Row.Id);
    }

    /// <summary>CNpc IsDead: a live npc by its object id, an offline one hidden; a freed npc counts as dead.</summary>
    static bool QuestNavigationNpcDead(int id, World.FieldNpcs.Placed n)
    {
        if (n.Root == null || !IsInstanceValid(n.Root)) return true;
        return id > 0 && Ms2Godot.Net.LiveSession.Instance is { } live ? live.NpcDead(id) : !n.Root.Visible;
    }

    /// <summary>For the live run: the own pc put <paramref name="right"/> to the right of and <paramref name="ahead"/> beyond the
    /// target the navigator traces for <paramref name="questId"/> as the camera sees it (Godot axes: forward (-sin yaw, -cos yaw),
    /// right (cos yaw, -sin yaw)), at the target's height; false while that quest has no target. Quest 0 takes the first
    /// started quest of the log that has one.</summary>
    internal bool StandAtQuestTargetScripted(int questId, float right, float ahead)
    {
        if (questNavigator == null) return false;
        TraceResult r = null;
        foreach (var q in QuestLogSource()?.State.Records ?? Array.Empty<QuestRecord>())
        {
            if (questId != 0 ? q.Id != questId : !q.IsActive) continue;
            var tr = new TraceResult { QuestId = q.Id };
            if (questNavigator.TraceQuestTarget(tr) == 0 && tr.Kind != TraceKind.None) { r = tr; break; }
        }
        if (r == null) return false;
        GD.Print($"live: standat quest {r.QuestId} target {r.Kind} at ({r.X:F0}, {r.Y:F0}, {r.Z:F0}) yaw {r.BeamYawDeg:F0} {r.DistanceText}");
        if (player == null) player = FindPlayer(this);
        if (player == null) return false;
        float s = Mathf.Sin(player.CameraYaw), c = Mathf.Cos(player.CameraYaw);
        var t = FieldBuilder.ToGodotPoint(new Vec3(r.X, r.Y, r.Z + 20));
        player.GlobalPosition = t + new Vector3(right * c - ahead * s, 0, -right * s - ahead * c);
        player.Velocity = Vector3.Zero;
        return true;
    }

    (double X, double Y, double Z)? QuestNavigationPlayer()
    {
        if (player == null) player = FindPlayer(this);
        if (player == null) return null;
        var p = World.FieldPortals.ToMs2(player.GlobalPosition);
        return (p.X, p.Y, p.Z);
    }

    static QuestNavigationController.Point NpcAnchorOf(World.FieldNpcs.Placed n)
    {
        var p = World.FieldPortals.ToMs2(n.Position);
        return new QuestNavigationController.Point((float)p.X, (float)p.Y, (float)p.Z + n.Height);
    }

    /// <summary>WorldService::FindNearestNpc over the quest's npc ids: the closest shown npc of the field.</summary>
    (double X, double Y, double Z, float Dist)? QuestNavigationNearestNpc(HashSet<int> ids)
    {
        if (ids.Count == 0 || QuestNavigationPlayer() is not { } me) return null;
        (double, double, double, float)? best = null;
        float bestDist = float.MaxValue;
        foreach (var n in questNavigationNpcs.Values)
        {
            if (!ids.Contains(n.Row.Id) || QuestNavigationNpcDead(n.ObjectId != 0 ? n.ObjectId : -1, n)) continue;
            var p = World.FieldPortals.ToMs2(n.Position);
            float d = (float)QuestTrace.Distance(me, (p.X, p.Y, p.Z));
            if (d < bestDist) { bestDist = d; best = (p.X, p.Y, p.Z, d); }
        }
        return best;
    }

    /// <summary>WorldService::FindNearestInteractObject over the quest's interact ids.</summary>
    (double X, double Y, double Z, float Dist)? QuestNavigationNearestInteract(HashSet<int> ids)
    {
        if (ids.Count == 0 || QuestNavigationPlayer() is not { } me) return null;
        (double, double, double, float)? best = null;
        float bestDist = float.MaxValue;
        foreach (var e in questNavigationProps.Values)
        {
            if (!ids.Contains(e.RowId)) continue;
            var p = e.Position;
            float d = (float)QuestTrace.Distance(me, (p.X, p.Y, p.Z));
            if (d < bestDist) { bestDist = d; best = (p.X, p.Y, p.Z, d); }
        }
        return best;
    }

    /// <summary>WorldService::FindNearestLiftableObject over the quest's liftable ids: the closest lift still in state 0.</summary>
    (double X, double Y, double Z, float Dist)? QuestNavigationNearestLiftable(HashSet<int> ids)
    {
        if (ids.Count == 0 || Ms2Godot.Net.LiveSession.Instance is not { } live || QuestNavigationPlayer() is not { } me) return null;
        return live.Liftables.FindNearest(ids, me.X, me.Y);
    }

    /// <summary>The camera's projection for the markers: the stage point and the camera-pitch shift there.</summary>
    (float X, float Y, float Shift)? ProjectQuestNavigation(QuestNavigationController.Point pos)
    {
        var c = GetViewport().GetCamera3D();
        var godot = new Vector3(pos.X, pos.Z, -pos.Y);
        if (c == null || c.IsPositionBehind(godot)) return null;
        var p = c.UnprojectPosition(godot);
        field ??= FindField(this);
        return (p.X / u, p.Y / u, PlayerNameTag.PitchShift(field, godot));
    }

    /// <summary>
    /// CQuest::RequestTrackingState (questmanager_1.cpp:215): the tracking packet of a quest the character holds, sent only when the
    /// state changes and the quest is not a forced one. The server keeps it on the quest, so the next login tracks the same quests.
    /// </summary>
    void RequestQuestTracking(Ms2.Quest.IQuestState state, int questId, bool tracked)
    {
        if (state == null || questTable == null || !Ms2.Quest.QuestTrackingAsk.Sends(questTable, state, questId, tracked)) return;
        Ms2Godot.Net.LiveSession.Instance?.SendTalk(new Ms2.Net.Packets.QuestTrackingRequest(questId, tracked));
    }

    /// <summary>Scripted runs: the quest log's star of a quest clicked on or off (the movie's onRegister).</summary>
    public bool QuestStarScripted(int questId, bool tracked)
    {
        if (questLogSide?.Log == null) OpenQuestLogIgnoringGuide();
        if (questLogSide == null) return false;
        questLogSide.OnCallback("onRegister", new object[] { (uint)questId, tracked });
        return true;
    }
}
