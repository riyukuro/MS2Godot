namespace Ms2.Ui.Hud;

/// <summary>
/// A dead PC's tombstone (PC m_spFC8, a CBreakableObject built by PC::FUN_14165cac0, pc.cpp:4037) without its model: the
/// tomb states of CBreakableObject (breakableobject.cpp) and the hits of the server's Tombstone packet (PC::FUN_14165d300).
/// <list type="bullet">
/// <item>Setup (FUN_140adf370 without the tomb gem, then FUN_140ae0c20 and FUN_140adf9d0): the regen list from
/// SpawnAnimation, the damage list from HitAnimation, the revive list from reactionSequenceName (each split on ","), the
/// idle from InitialSequence; the entity's InitialSequence becomes a random regen entry (<see cref="Initial"/>), which is
/// what the actor plays when it is made. The state is the ctor's 2 (idle) without a timer until the entity add. With a
/// worn tomb gem the sequences and effects are the gem's (<see cref="ForGem"/>).</item>
/// <item>The entity add (worldservice_1.cpp:10474, PC::FUN_14165c970, pc.cpp:2666-2674): vfunc_1 (breakableobject.cpp:244)
/// ends with SetState(5, 0) when the PC was seen dying (m_nFF4: set by PC::vfunc_137, pc.cpp:4597, cleared by the break
/// FUN_14165d550, pc.cpp:3506), else SetState(2, 0) (<see cref="Added"/>).</item>
/// <item>SetState (@0x140ade420): the state timer is reset and started for a delay above 0; 5 plays a random regen entry,
/// 2 the idle, 6 a random damage entry, 3 a random revive entry (a name the model lacks plays nothing: PlayAnimation
/// finds no sequence id). 4 hides it. 5, 6 and 3 also start the regen, damage and dead effect (<see cref="Effects"/>).</item>
/// <item>Update (@0x140adeaf0): an expired state timer runs FUN_140adf6e0: 6 and 5 go to 2, 3 marks the tomb finished
/// (m_n184, read by FUN_140adf350).</item>
/// <item>The packet (FUN_14165d300): kind 0 breaks it (FUN_14165d550(1): SetState(3, 1000), the entity's IsVisible
/// 0xa0b6b179 cleared, the bar hidden); another kind is a hit: SetState(6, 1000) and the bar's stage
/// (<see cref="GaugeStage"/>) for the kind and value as hit and max.</item>
/// <item>The PC's frame (PC::vfunc_142, pc.cpp:4612): the tomb is dropped once finished, or while it is not breaking and
/// the PC left StateDead (<see cref="KeepFor"/>).</item>
/// </list>
/// The animation service's EndOfSequence callback (CBreakableObject::EndOfSequence, breakableobject.cpp:570-575) runs
/// FUN_140adf6e0 too (<see cref="EndOfSequence"/>): vfunc_1 (breakableobject.cpp:244) registers it for every sequence of the
/// tomb (FUN_140997ab0, animationcallbackmanager.cpp:345-346) once the world service adds the tomb entity and hands it to its
/// PC (worldservice_1.cpp:10474, PC::FUN_14165c970, pc.cpp:2666). A clamped damage entry so moves the tomb back to idle when
/// it ends, before SetState(6, 1000)'s timer.
/// </summary>
public sealed class Tombstone
{
    public const int Idle = 2, Break = 3, Hidden = 4, Regen = 5, Hit = 6;

    readonly string[] regen, damage, revive;
    readonly string idle;
    readonly string idleEffect = "", regenEffect = "", damageEffect = "", deadEffect = "";
    readonly Func<int, int> pick;
    long timerEnd = -1;

    static long nextEntity;

    /// <summary>A new entity id: the tombs and the field's breakable markers share the counter, as entity ids are unique.</summary>
    internal static ulong NextEntityId() => (ulong)Interlocked.Increment(ref nextEntity);

    /// <summary>The entity's id (GetEntityIDValue): one per tomb built; a tag area keeps the ids it hit.</summary>
    public ulong EntityId { get; } = NextEntityId();
    /// <summary>m_bHittable: "Enabled" (0x2683e9ec), cleared when the size is zero (FUN_140adf9d0, breakableobject.cpp:586-590).</summary>
    public bool Hittable { get; private set; }
    /// <summary>"ShapeDimensions" (0x9dc22aea, m_ptSize): the box (width, depth, height).</summary>
    public System.Numerics.Vector3 Size { get; private set; }
    /// <summary>m_bC1: "reactionArrow" (0x54adb2fd), read by FUN_140adf310: a tag area may hit it.</summary>
    public bool ReactionArrow { get; private set; }
    /// <summary>m_nHitSound: "SoundMaterial" (0x8843d885), the material PlayHitSound plays.</summary>
    public int HitSound { get; private set; }

    /// <summary>
    /// FUN_140adf9d0's reads (breakableobject.cpp:584) of the flat's properties: Enabled, ShapeDimensions, reactionArrow,
    /// SoundMaterial. A zero size is not hittable.
    /// </summary>
    public void Breakable(bool enabled, System.Numerics.Vector3 size, bool reactionArrow, int hitSound)
    {
        Size = size; Hittable = enabled && size != System.Numerics.Vector3.Zero; ReactionArrow = reactionArrow; HitSound = hitSound;
    }

    /// <summary>A flat's "x, y, z" value (ShapeDimensions); zero when it is missing or malformed.</summary>
    public static System.Numerics.Vector3 ParseVector(string s)
    {
        var p = (s ?? "").Split(',');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        return p.Length == 3 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, ci, out var x)
            && float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out var y)
            && float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out var z) ? new(x, y, z) : System.Numerics.Vector3.Zero;
    }

    /// <summary>FUN_140addea0 (breakableobject.cpp:205) for a tomb (IsTombStone: the hit timer is not read): hittable and idle.</summary>
    public bool CanBeHit => Hittable && State == Idle;

    /// <summary>
    /// GetBox (breakableobject.cpp:225): the CBoxCollision FUN_140adf9d0 builds (:624-631), size (width, depth / 2, height) and
    /// offset (0, depth / 2, 0), placed at the tomb's position and rotation (Euler degrees).
    /// </summary>
    public Ms2.Ui.Skills.HitBox Box(System.Numerics.Vector3 pos, System.Numerics.Vector3 rotDegrees) =>
        Ms2.Ui.Skills.HitBox.Pose(new(Size.X, Size.Y * 0.5f, Size.Z), new(0, Size.Y * 0.5f, 0), pos, rotDegrees);

    /// <summary>m_nState.</summary>
    public int State { get; private set; } = Idle;
    /// <summary>m_n184: the break's timer expired; the PC drops the tomb.</summary>
    public bool Finished { get; private set; }
    /// <summary>The entity's IsVisible (0xa0b6b179): cleared by the break.</summary>
    public bool Visible { get; private set; } = true;
    /// <summary>The sequence the setup gave the entity as its InitialSequence (a random regen entry, else the idle).</summary>
    public string Initial { get; }
    /// <summary>m_strIdleAnim: the flat's InitialSequence, the idle state's sequence.</summary>
    public string IdleSequence => idle;
    /// <summary>The sequence the last SetState asked for, and PlayAnimation's force flag (false for the revive entry);
    /// null when the state plays nothing. Read and cleared by the model.</summary>
    public string Play { get; private set; }
    public bool PlayForce { get; private set; }

    /// <param name="spawn">SpawnAnimation (0x2ec0ee97).</param>
    /// <param name="hit">HitAnimation (0x487e2afd).</param>
    /// <param name="initial">InitialSequence (0x3ff293c8).</param>
    /// <param name="reaction">reactionSequenceName (0xc9385319).</param>
    /// <param name="pick">rand() % n: an index below n.</param>
    /// <param name="reactionEffect">reactionEffectXml (0xf509dc4a): the dead effect when not empty (FUN_140adf9d0,
    /// breakableobject.cpp:612-618, for a tomb without the gem's effects).</param>
    public Tombstone(string spawn, string hit, string initial, string reaction, Func<int, int> pick = null, string reactionEffect = null)
    {
        this.pick = pick ?? (n => Random.Shared.Next(n));
        regen = Split(spawn); damage = Split(hit); revive = Split(reaction);
        idle = initial ?? "";
        Initial = regen.Length > 0 ? regen[this.pick(regen.Length)] : idle;   // FUN_140ae0c20 (breakableobject.cpp:834-839)
        if (!string.IsNullOrEmpty(reactionEffect)) deadEffect = reactionEffect;
    }

    Tombstone(string initial, string reaction, TombGems.Attr attr, Func<int, int> pick)
    {
        this.pick = pick ?? (n => Random.Shared.Next(n));
        idle = "Idle_A";
        regen = new[] { "Regen_A" };
        damage = new[] { "Damg_A" };
        revive = Split(reaction);    // FUN_140adf9d0 (breakableobject.cpp:607-611) replaces the gem's "Revive_A"
        Initial = initial ?? "";
        if (attr != null)
        {
            idleEffect = attr.IdleEffect ?? ""; regenEffect = attr.RegenEffect ?? ""; damageEffect = attr.DmgEffect ?? "";
            deadEffect = attr.ReviveEffect ?? "";
        }
    }

    /// <summary>
    /// FUN_140adf370 with a worn tomb gem (breakableobject.cpp:470-510), then FUN_140adf9d0: the idle "Idle_A", the regen
    /// list "Regen_A", the damage list "Damg_A"; the gem's "Revive_A" is replaced by the flat's reactionSequenceName
    /// (<paramref name="reaction"/>, FUN_140adf9d0, breakableobject.cpp:607-611), which the gem kfms lack. FUN_140ae0c20 is
    /// not run, so the entity's InitialSequence stays the flat's (<paramref name="initial"/>). With the gem's row
    /// (<paramref name="attr"/>, the dark attributes for the dark tomb) the idle, regen, damage and dead (its reviveEffect)
    /// effects are the row's; without one there are none, and the flat's reactionEffectXml is not read either (m_bTombEffects).
    /// </summary>
    public static Tombstone ForGem(string initial, string reaction, TombGems.Attr attr, Func<int, int> pick = null) =>
        new(initial, reaction, attr, pick);

    readonly List<string> effects = new(2);

    /// <summary>
    /// The effects FUN_140ae0a90 (breakableobject.cpp:797-809) started since the model last took them, in order: the idle
    /// effect at the entity add (vfunc_1, breakableobject.cpp:252-257), the regen effect at SetState(5), the damage effect at
    /// 6, the dead effect at 3. An empty name starts nothing. Filled only by state changes; read and cleared by the model
    /// (<see cref="EffectsTaken"/>).
    /// </summary>
    public IReadOnlyList<string> Effects => effects;

    /// <summary>Every sequence a state can ask for, the first shown among them.</summary>
    public IEnumerable<string> Sequences => regen.Concat(damage).Concat(revive).Append(idle).Append(Initial).Where(static s => s.Length > 0).Distinct();
    /// <summary>Every effect a state can start.</summary>
    public IEnumerable<string> StateEffects => new[] { idleEffect, regenEffect, damageEffect, deadEffect }.Where(static s => s.Length > 0).Distinct();

    /// <summary>The model started <see cref="Effects"/>.</summary>
    public void EffectsTaken() => effects.Clear();

    void Effect(string name)
    {
        if (!string.IsNullOrEmpty(name)) effects.Add(name);
    }

    static string[] Split(string s) => string.IsNullOrEmpty(s) ? Array.Empty<string>() : s.Split(',', StringSplitOptions.RemoveEmptyEntries);

    string Any(string[] list) => list.Length == 0 ? null : list[pick(list.Length)];

    /// <summary>SetState(state, delayMs) at <paramref name="nowMs"/>.</summary>
    public void SetState(int state, int delayMs, long nowMs)
    {
        State = state;
        timerEnd = delayMs > 0 ? nowMs + delayMs : -1;
        Effect(state switch { Regen => regenEffect, Hit => damageEffect, Break => deadEffect, _ => null });
        (Play, PlayForce) = state switch
        {
            Regen => (Any(regen), true),
            Idle => (idle, true),
            Hit => (Any(damage), true),
            Break => (Any(revive), false),
            _ => ((string)null, false),
        };
        if (state == Hidden) Visible = false;
    }

    /// <summary>
    /// vfunc_1's last step (breakableobject.cpp:265), as PC::FUN_14165c970 (pc.cpp:2666-2674) asks for it: SetState(5, 0) for a
    /// PC seen dying (<paramref name="seenDying"/>, m_nFF4): a fresh regen pick, forced, which EndOfSequence ends; else
    /// SetState(2, 0): the idle, forced. Neither starts the timer.
    /// </summary>
    public void Added(bool seenDying, long nowMs)
    {
        Effect(idleEffect);     // vfunc_1 (breakableobject.cpp:252-257): a tomb's idle effect, before SetState
        SetState(seenDying ? Regen : Idle, 0, nowMs);
    }

    /// <summary>The model took <see cref="Play"/>.</summary>
    public void Played() => Play = null;

    /// <summary>Update's state timer: FUN_140adf6e0 once it expired.</summary>
    public void Update(long nowMs)
    {
        if (timerEnd < 0 || nowMs < timerEnd) return;
        StateEnd(nowMs);
    }

    /// <summary>EndOfSequence (breakableobject.cpp:570-575): a clamped sequence of the tomb reached its end; FUN_140adf6e0 like
    /// the timer, which it resets.</summary>
    public void EndOfSequence(long nowMs) => StateEnd(nowMs);

    /// <summary>FUN_140adf6e0 (breakableobject.cpp:516-534): the state timer is reset; 6 and 5 go to 2, 3 finishes the tomb.</summary>
    void StateEnd(long nowMs)
    {
        timerEnd = -1;
        switch (State)
        {
            case Hit: case Regen: SetState(Idle, 0, nowMs); break;
            case Break: Finished = true; break;
        }
    }

    /// <summary>FUN_14165d300's tomb part for kind <paramref name="kind"/> (0 breaks it); returns the bar's stage for a hit
    /// (<see cref="GaugeStage"/> of the kind and value), null when the bar keeps its frame.</summary>
    public int? Apply(int kind, int value, long nowMs)
    {
        if (kind == 0)
        {
            SetState(Break, 1000, nowMs);     // FUN_14165d550(1)
            Visible = false;
            return null;
        }
        SetState(Hit, 1000, nowMs);
        return GaugeStage(kind, value);
    }

    /// <summary>
    /// The sounds of FUN_14165d300 (pc.cpp:3464) for a Tombstone packet on a PC that has its tomb: a hit (kind not 0) always
    /// runs FUN_140ade030(hitter, relation); a break (kind 0) runs it only with a hitter, and then, for the local player's
    /// own tomb, PlayEventVoice(4, the PC) (myPC_Resurrection). The relation is GetObjectKind's: 1 for the local player,
    /// 3 for another PC. FUN_140ade030 (breakableobject.cpp:233) plays PlayHitSound(hitter as the attack material,
    /// m_nHitSound, relation, the tomb's position, <see cref="HitVolume"/>); its hit timer is not read for a tomb.
    /// </summary>
    public static (bool HitSound, int Relation, bool Voice) PacketSounds(int kind, int hitter, bool localPlayer)
    {
        int relation = localPlayer ? 1 : 3;
        if (kind != 0) return (true, relation, false);
        return (hitter != 0, relation, hitter != 0 && localPlayer);
    }

    /// <summary>FUN_140ade030's volume: VolumeMyPcToBreakableObject for relation 1 or 2, else VolumePcToBreakableObject
    /// (both Define 0.1, unit_1402ab440_constantsblocks.cpp:789, :791; the tables set 0.8 and 0.3). VolumeOtherPc for
    /// relation 3 is applied later (CEffectService::FUN_1411a5110, effectservice.cpp:1336, in FieldAudio).</summary>
    public static float HitVolume(int relation, Ms2.Formats.World.ClientConstants constants) =>
        relation is 1 or 2 ? constants?.Float("VolumeMyPcToBreakableObject", 0.1f) ?? 0.1f : constants?.Float("VolumePcToBreakableObject", 0.1f) ?? 0.1f;

    /// <summary>PC::vfunc_142's keep test: not finished, and breaking or the PC still in StateDead.</summary>
    public bool KeepFor(bool pcDead) => !Finished && (State == Break || pcDead);

    /// <summary>
    /// UITombStoneBar::Entity::vfunc_8 (@0x141992c30, uihpbar.cpp:484): whether the bar is hidden, tested in the client's order: not
    /// dead; the local player's PC::vfunc_122 on this PC finds it hostile (a PvP relation, pc.cpp:3112); the revival is blocked or
    /// there is no tomb; the keep-alive is off; the camera is farther than HpBarDistance. <paramref name="hasAnchor"/> is the
    /// port's own: the Eff_UI point the bar is placed from. STILL-OPEN: m_50 (the early show) is taken as 0.
    /// </summary>
    public static bool BarHidden(bool dead, bool hostile, bool revivalBlocked, bool hasTomb, bool keepAlive, bool hasAnchor,
        float distanceToTomb, float maxDistance, bool groggy = false)
    {
        if (!groggy && (!dead || hostile)) return true;
        if (revivalBlocked || !hasTomb || !keepAlive || !hasAnchor) return true;
        return distanceToTomb > maxDistance;
    }

    /// <summary>UITombStoneBar::Entity::FUN_141992ea0 (uihpbar.cpp:532): stage = ceil(5 / max(1, max) x hit) in float;
    /// the label is "hit{stage}", none from stage 5 on.</summary>
    public static int? GaugeStage(int hit, int max)
    {
        float step = 5.0f / Math.Max(1, max);
        int stage = (int)MathF.Ceiling(step * hit);
        return stage >= 5 ? null : stage;
    }

    /// <summary>UITombStoneBar::Entity::UpdateGroggyTime (@gms 0x140d7e060): the seconds a groggy player has left on the server's clock,
    /// at most the interval (ms) of the map's row; null when the text stays as it is.</summary>
    public static int? GroggySeconds(long now, long end, long interval)
    {
        if (end <= 0) return null;
        long left = Math.Min(interval / 1000, Math.Max(0, end - now));
        return left > 0 ? (int)left : null;
    }
}
