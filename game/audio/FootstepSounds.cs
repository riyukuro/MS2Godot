using Godot;
using Ms2.Audio;

namespace Ms2Godot;

/// <summary>
/// The own pc's steps after CGroundEffectDataManager::PlayEffects (@0x141377420, groundeffectdata.cpp:275-305): the ground
/// material of what the character touched (<see cref="Ground"/>) picks groundeffect/&lt;ground&gt;.xml, the step's action the
/// effect files; their nif parts play through <see cref="EffectFile"/>, their sound parts are event sounds like every other
/// effect's (<see cref="FieldAudio.PlayEventAt"/>), at the character's place and under their event's own limits. The actions come from
/// the body's text keys (PCBase::TextKeyEvent, pcbase.cpp:997-1008, the player's StepKey: walk, run0..run5, rundash0..2) and from
/// StateLand ("land"), so the swim sequences' keys play the water rows (SwimIdle_A_Wave, SwimRun_A..E_Wave, Eff_Swim) too.
/// </summary>
public partial class FootstepSounds : Node
{
    readonly FieldAudio audio;
    readonly GroundEffectTable table;
    /// <summary>The ground effect files and their sounds (safe to read on a pool thread: <see cref="FieldAudio.PredecodeFootsteps"/>).</summary>
    public GroundEffectTable Table => table;
    readonly Node3D body;
    readonly List<string> files = new();   // one step's picked files, kept: a step allocates nothing once its ground is read
    int stepCount;
    readonly Random rng = new();

    public string LastGround { get; private set; } = "default";
    public string LastAction { get; private set; } = "";
    /// <summary>The steps asked for, and the effect files they played.</summary>
    public int Steps => stepCount;
    public int FilesPlayed { get; private set; }
    /// <summary>Called with every effect file a step picks, for its visual parts (the sounds play here).</summary>
    public Action<string> EffectFile;

    /// <summary>
    /// The ground material for a step or a landing: PCBase::FUN_141671480 (pcbase.cpp:2488), the material of the entity
    /// in the controller's hit report (the player's <c>GroundMaterial</c>). The client reads no position grid: a cell
    /// lookup by position picked the neighbouring or a lower cube near an edge (water under the side of a stone cube).
    /// "" plays nothing (PlayEffects returns on an empty ground, groundeffectdata.cpp:275); null is "default".
    /// </summary>
    public Func<string> Ground;
    /// <summary>PlayEffects' other tests for (action, ground) (Ms2.Net.Replay.GroundEffectGate.Allows): the job group 0x6e in
    /// the battle stance skips "run*"; null allows every action on a non-empty ground.</summary>
    public Func<string, string, bool> Allows;

    /// <summary>The grounds of a field: every MapAttribute its entities name, and "default" (a shape without an entity,
    /// <see cref="Ground"/>). Safe on a pool thread.</summary>
    public static HashSet<string> GroundsOf(IEnumerable<Ms2.Formats.World.FieldEntity> entities)
    {
        var grounds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "default" };
        foreach (var e in entities)
            if (e.Get("MapAttribute") is { Length: > 0 } m) grounds.Add(m);
        return grounds;
    }

    /// <param name="audio">Plays the sound parts; null plays the steps' effect files only.</param>
    public FootstepSounds(FieldAudio audio, GroundEffectTable table, Node3D body)
    {
        this.audio = audio; this.table = table; this.body = body;
        Name = "FootstepSounds";
    }

    /// <summary>
    /// Play the effect files of one action ("walk", "run0", "rundash1", "land", ...) on the ground under the character. Only
    /// the sound event's own limits join or drop a step: a text that stands twice in a sequence ("walk" in the walks on foot)
    /// calls PlayEffects twice in one update, each call inserts its effect (CEffectService::InsertEffect @0x1411a4a00; its
    /// limit per effect name, EffectSkipMgr::CanPlay @0x1411b93f0, is off in Table/effectLimitCount.xml), the step sounds have
    /// no cooltime, and each takes its own event instance (CSoundEventEffect::vfunc_3, soundeventmgr.cpp:456-574). The step
    /// events allow three at once, so such a step sounds with two voices.
    /// </summary>
    public void Step(string action)
    {
        LastGround = Ground == null ? "default" : Ground();
        LastAction = action;
        stepCount++;
        if (string.IsNullOrEmpty(LastGround)) return;
        if (Allows != null && !Allows(action, LastGround)) return;
        table.PickFiles(LastGround, action, rng, files);
        FilesPlayed += files.Count;
        foreach (var f in files)
        {
            EffectFile?.Invoke(f);
            if (audio == null) continue;
            foreach (var ev in table.SoundsOf(f)) audio.PlayEventAt(ev, body.GlobalPosition);
        }
    }

    /// <summary>The landing sound (the client plays the "land" action from StateLand).</summary>
    public void Land() => Step("land");
}
