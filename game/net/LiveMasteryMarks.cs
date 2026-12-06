using Godot;
using Ms2.Formats.Model;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Net;

/// <summary>
/// The live field's UIMasteryObjectMark (the uimasteryobjectmark movie, ui id 0x4f3a): the tooltip over each gathering node near
/// the local player, run by <see cref="MasteryObjectMarkController"/>. CInteractGatheringObject::vfunc_1 (@0x141402430,
/// interactobject.cpp:1443) registers every gathering object it makes with the mark (AddNodeMark); <see cref="Sync"/> does that
/// from the field's <see cref="LiveInteractObjects"/>. The mastery and its recipes are the session's; the craft precheck
/// (CMasteryManager::FUN_140b6d470) is the mastery dialog's, given by <see cref="Insufficient"/>.
/// STILL-OPEN: the homemade cube marks (see the controller) and FUN_1408a1360's level test (every node counts as on the
/// player's level).
/// </summary>
public sealed partial class LiveMasteryMarks : CanvasLayer, IMovieLayer
{
    readonly MasteryObjectMarkController controller;
    readonly MovieDialog movie;
    readonly Dictionary<LiveInteractObject, MasteryObjectMarkController.Node> nodes = new();
    readonly Dictionary<string, LiveInteractObject> byName = new();
    readonly Func<MasteryObjectMarkController.Node, MasteryObjectMarkController.Screen?> project;
    Camera3D camera;
    Field field;
    float u = 1;
    bool layer;

    /// <summary>CMasteryManager::FUN_140b6d470(recipe) != 0, from the mastery dialog's controller; set by the HUD.</summary>
    public static Func<int, bool> Insufficient = _ => false;
    /// <summary>The live field's layer, while it is in the tree.</summary>
    public static LiveMasteryMarks Live { get; private set; }
    public MasteryObjectMarkController Controller => controller;

    public LiveMasteryMarks(Ms2.Formats.Pack.PackSet packs)
    {
        Name = "LiveMasteryMarks";
        Layer = 5;
        Offset = UiScale.MovieOrigin;
        MovieLayerHost.Bind(this, CommonDepth.ChatBalloon);     // m_2c = 7
        var constants = FieldContents.Constants(packs);
        project = Project;
        try
        {
            var tables = GameTables.Shared(packs, GameOptions.StringLanguage);
            var live = LiveSession.Instance;
            var c = new MasteryObjectMarkController
            {
                Table = tables.MasteryRecipes,
                OffsetX = constants.Float("GatheringObjectMarkOffsetX", 0),
                OffsetY = constants.Float("GatheringObjectMarkOffsetY", 0),
                TooltipDistance = constants.Float("MasteryObjectInteractionDistance", 150),
                PlayerPosition = PlayerPosition,
                FindNode = FindNode,
                Project = project,
                Usable = Usable,
                Insufficient = id => Insufficient(id),
                Gathered = () => LiveSession.Instance?.InteractObjects?.GatherCounts ?? Empty,
                ObjectName = id => tables.ReservedWords.Lookup("stringinteractobjectaction", id),
            };
            if (live != null) c.Data = live.Mastery;
            movie = new MovieDialog(FieldContents.Ui(packs), c, new UiModel(tables), new Vector2(1280, 720));
            AddChild(movie);
            controller = c;
        }
        catch (Exception e) { GD.PushWarning("mastery object mark movie: " + e.Message); movie = null; }
    }

    public LiveMasteryMarks() { }

    static readonly Dictionary<int, int> Empty = new();

    public override void _EnterTree()
    {
        Live = this;
        AddToGroup(IMovieLayer.Group);
        Resize(GetViewport().GetVisibleRect().Size);
    }

    public override void _ExitTree()
    {
        if (Live == this) Live = null;
    }

    /// <summary><see cref="IMovieLayer"/>: the movie laid out for the new window.</summary>
    public void Resize(Vector2 window)
    {
        u = UiScale.For(window);
        movie?.Relayout(window);
    }

    LiveInteractObjects Objects => LiveSession.Instance?.InteractObjects;

    /// <summary>The own player's position in MS2 units (x, y, z up); null without it.</summary>
    (float X, float Y, float Z)? PlayerPosition()
    {
        var pl = LiveSession.Instance?.OwnPlayer;
        if (pl == null || !IsInstanceValid(pl) || !pl.IsInsideTree()) return null;
        var g = pl.GlobalPosition;
        return (g.X, -g.Z, g.Y);
    }

    MasteryObjectMarkController.Node FindNode(string name) =>
        byName.TryGetValue(name, out var o) && nodes.TryGetValue(o, out var n) && Objects?.ByName(name) == o ? Refresh(o, n) : null;

    static MasteryObjectMarkController.Node Refresh(LiveInteractObject o, MasteryObjectMarkController.Node n)
    {
        n.X = (float)o.Position.X; n.Y = (float)o.Position.Y; n.Z = (float)o.Position.Z;
        n.RowId = o.RowId;
        n.RecipeId = o.Row?.GatheringRecipeId ?? 0;
        return n;
    }

    /// <summary>FUN_141402b40: not cooling down (vfunc_15), and a recipe the table has with no quest, or one in progress (FUN_140b6d330).</summary>
    bool Usable(MasteryObjectMarkController.Node n)
    {
        if (!byName.TryGetValue(n.Name, out var o) || o.RespawnTickMs != 0) return false;
        if (n.RecipeId == 0) return true;
        if (controller.Table.Find(n.RecipeId) is not { } r) return false;
        if (r.RequireQuests.Count == 0) return true;
        var quests = LiveSession.Instance?.Quests;
        foreach (var q in r.RequireQuests) if (quests?.Get((int)q)?.State == 1) return true;
        return false;
    }

    LiveInteractObjects syncedObjects;
    int syncedVersion;

    /// <summary>AddNodeMark for each gathering object made since the last frame, the field load's ones included (vfunc_1 runs for
    /// every CInteractGatheringObject the field makes); a gone one's entry is dropped with its object. The list is walked only
    /// when it changed.</summary>
    void Sync()
    {
        var objects = Objects;
        if (objects == null) return;
        if (objects == syncedObjects && objects.Version == syncedVersion) return;
        syncedObjects = objects;
        syncedVersion = objects.Version;
        var all = objects.All;
        for (int i = 0; i < all.Count; i++)
        {
            var o = all[i];
            if (!o.HasMasteryMark || nodes.ContainsKey(o)) continue;
            var n = Refresh(o, new MasteryObjectMarkController.Node { Name = o.Name });
            nodes[o] = n;
            byName[o.Name] = o;
            controller.AddNodeMark(n);
        }
    }

    public override void _Process(double delta)
    {
        if (controller == null) return;
        Sync();
        if (controller.Nodes.Count == 0) return;
        camera ??= GetViewport().GetCamera3D();
        if (camera == null) return;
        field ??= GetTree().GetFirstNodeInGroup(Field.Group) as Field;
        layer = MovieLayerHost.Layers.IsVisible(CommonDepth.ChatBalloon);
        controller.Process();
        if (nodes.Count > controller.Nodes.Count) Prune();
    }

    /// <summary>A mark the controller removed (its object left the field) takes its entry here with it.</summary>
    void Prune()
    {
        List<LiveInteractObject> drop = null;
        foreach (var (o, n) in nodes)
            if (!controller.Nodes.ContainsKey(n.Name)) (drop ??= new()).Add(o);
        if (drop == null) return;
        foreach (var o in drop) { nodes.Remove(o); byName.Remove(o.Name); }
    }

    /// <summary>The projection of the point 200 over the node, in stage units, and FUN_1412762d0's camera-pitch shift at the node.</summary>
    MasteryObjectMarkController.Screen? Project(MasteryObjectMarkController.Node n)
    {
        if (!layer || camera == null) return null;
        var world = FieldBuilder.ToGodotPoint(new Vec3(n.X, n.Y, n.Z + MasteryObjectMarkController.MarkHeight));
        if (camera.IsPositionBehind(world)) return null;
        var p = camera.UnprojectPosition(world);
        float shift = field == null ? 0 : PlayerNameTag.PitchShift(field, FieldBuilder.ToGodotPoint(new Vec3(n.X, n.Y, n.Z)));
        return new MasteryObjectMarkController.Screen(p.X / u, p.Y / u, shift);
    }
}
