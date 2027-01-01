using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2Godot.World;

namespace Ms2Godot.Ui;

/// <summary>
/// A damage number's target as UIDamageText finds it by its key each frame (WorldService::FindObjectByKey): its root
/// (the key; a freed root is a target gone), its Eff_Damage point now (GetAnchorPosition with m_strDamageNode, its
/// position without the dummy) and whether it is a PC (GetTargetKind 0). <paramref name="body"/> is its Eff_Body point
/// (m_strBodyNode, where an exp gain shows); the Eff_Damage point without one.
/// </summary>
public sealed class DamageTarget(Node3D root, Func<Vector3> point, bool pc, Func<Vector3> body = null)
{
    public readonly Node3D Root = root;
    public readonly Func<Vector3> Point = point;
    public readonly Func<Vector3> Body = body ?? point;
    public readonly bool Pc = pc;
    public bool Gone => !GodotObject.IsInstanceValid(Root) || !Root.IsInsideTree();
}

/// <summary>
/// Floating combat numbers (UIDamageText, the uidamagetext movie with the commondamagefont movie its factory loads: the
/// critical texts and the Miss, Block and Exp glyphs are there), default mode only (UpdateNormals + UpdateOwnerFollowers;
/// the old "Clearing" mode is a dev toggle). Hits and heals on npcs, the own PC and the other players
/// (FUN_141911e90): grades 0 Normal, 1 Critical, 2 Miss, 3 Block and the recover grades 5, 6 and 7, picked by the
/// movie's factory as <see cref="DamageLook"/> says; and the gains (FUN_141912a80, FUN_141913060): exp, meso and items.
/// <list type="bullet">
/// <item>The call's object: target User for the own PC and another PC, Monster for an npc; myDamage when the target or
/// the caster is the local player; scale the interface DamageTextScaleStep / 100; for a number not mine, the battle
/// option OtherDamageForm bit 1 sets diffScale (DamageOtherScale, times the scale) and bit 2 diffAlpha (DamageOtherAlpha,
/// on the ani and on its copy).</item>
/// <item>The ani (damageText): the number in "dummy" (its placeholder hidden), a copy in "dummy1" (placeholder hidden),
/// the critical text in "cridmy" (and a duplicate in "cridmy1"), the extra effect in "exeff" (hidden without one); the
/// ani is raised by half the number's height. The wrapper goes to its container: the other numbers' normal and critical
/// lists, then the own normal and critical, in that draw order.</item>
/// <item>Gem fonts (bGem, uidamagetext.cpp:354, :399-407): a PC caster's usable type 2 gem names its font for a damage
/// grade on another target; once GFxMovieDamage::LoadDamageFont (gfxmoviedamage.cpp:210, <see cref="DamageFonts"/>) has
/// loaded uidamagefont_&lt;gem id&gt;, the monster numbers take its Nor / Cri / Miss / Block glyphs and dmg_mc_monstercri
/// text (loadDamageFont): the digits from the font movie, Miss_&lt;id&gt;, Block_&lt;id&gt; and dmg_mc_monstercri_&lt;id&gt; from
/// commondamagefont; a class no movie has falls back as the client does (getCriticalTxt's plain critical text,
/// <see cref="DamageLook.FontCritText"/>; an empty Miss or Block). The loads come from <see cref="NpcEmoticons.DamageFontAsked"/>; a field move (ClearAll) unloads
/// the fonts not asked for in the last 60 s (UnloadExpiredFonts, :249).</item>
/// <item>Pooling: the ani sets, glyph nodes, numbers, clips and entries are reused (no per-hit allocation); a clip's
/// generation keeps a stale entry from touching its next use. The client has no pool (Scaleform makes the AS objects per
/// hit), so the pools are the port's own: they are filled at load with one clip of each common look (<see cref="Warm"/>),
/// grow to the most clips shown at once and never shrink, a field move (ClearAll) keeps them, and the HUD's end frees
/// them (Predelete), the pooled nodes being outside the tree.</item>
/// <item>Text: glyphs left to right, each advancing by its right edge plus the grade's movie spacing, a leading "+" on
/// top; Miss and Block are one image glyph. The number is centred on its own bounds.</item>
/// <item>Spawn: the target's Eff_Damage point, stored once (a hit point is not sent here). A number is not created when
/// the point is behind the camera, nor for a target out of show distance. Recover grades follow the owner's Eff_Damage
/// every frame (the followers list); the others stay put (the normals list).</item>
/// <item>Stack, scale and place: <see cref="DamageNormalsPass"/> and <see cref="DamageList{T}"/>; the distance scale
/// FUN_141914a90 (a follower's from its owner's root, 1 for the own PC), the camera-pitch shift FUN_1412762d0.</item>
/// <item>Gains (FUN_141912b20, FUN_141913060): exp at the target's Eff_Body point, meso and items at Eff_Damage; exp and
/// meso only with the battle option's DisplayGetExp / DisplayGetMeso; the call's object has no scale, caster or
/// myDamage (scale 1, the other numbers' containers), an item always goes to the own containers (itemIcon). The entry
/// is type 1 grade 1 (never hidden, never lifted, never jumps), always appended, mine when the target is the own PC.
/// Quest exp (OnExpUp's types 0xc1f-0xc22) waits in the queue (FUN_1419129d0), one shown each 200 ms (FUN_141916340).
/// The DamageMovie: the Exp glyph (ExpExp, commondamagefont) before the digits, the Meso glyph after them (moved to child 0), the item's icon
/// (the ItemMovie's "icon" with the item image fitted to its width) before them; the ani's mesoeff at child 0.</item>
/// <item>Target name: another player's number is User or Monster by its bUser (<see cref="DamageTextNames.TargetUser"/>,
/// the PvP and pk hostility and the caster's forceApplyTarget bit 2), the own PC's always User, an npc's Monster.</item>
/// </list>
/// STILL-OPEN: m_nRepeat (a dev repeat, 1).
/// </summary>
public sealed partial class DamageText : CanvasLayer
{
    /// <summary>An ani of one class with its slots, built once and reused.</summary>
    sealed class AniSet
    {
        public MovieClipNode Ani;
        public string Class;
        public MovieClipNode Dummy, Dummy1, Cridmy, Cridmy1, ExNode;
        public Node2D Mesoeff;
        public MovieClipNode.Child ExSlot, MesoSlot;
        public int Epoch;
    }

    /// <summary>A pooled suffix/decimal glyph (<c>.</c>, <c>K</c>, <c>M</c>, <c>B</c>, <c>T</c>) used only when
    /// Experimental <c>damage_number_format</c> is Compact (SWF damage movies carry only digits and +/-). Built at
    /// <see cref="buildScale"/> with <c>UseParentMaterial = true</c> so colour-blind shaders recolour it automatically.</summary>
    sealed class SuffixGlyph
    {
        public Label Node;
        public float Width, Height;
        public int Slot;
    }

    sealed class SuffixParts
    {
        SuffixGlyph[] items = new SuffixGlyph[2];
        public int Count { get; private set; }
        public SuffixGlyph this[int i] => items[i];
        public void Add(SuffixGlyph g)
        {
            if (Count == items.Length) System.Array.Resize(ref items, Count * 2);
            items[Count++] = g;
        }
        public void Clear() { System.Array.Clear(items, 0, Count); Count = 0; }
    }

    /// <summary>A DamageMovie (m_dmg): the holder and the glyphs in it, each with the movie and class it came from.</summary>
    sealed class Num
    {
        public readonly Node2D Node = new() { Name = "DamageMovie", UseParentMaterial = true };
        public readonly Parts Parts = new();
        public readonly SuffixParts Suffixes = new();
        public MovieClipNode Icon;     // the item icon: from pickups, not pooled
    }

    readonly struct Part(UiMovie m, string cls, MovieClipNode n)
    {
        public readonly UiMovie Movie = m;
        public readonly string Class = cls;
        public readonly MovieClipNode Node = n;
    }

    /// <summary>
    /// The parts of a number or clip: an array that only grows, not a List of the struct (the game assembly runs under the
    /// JIT, and a List over a struct of its own is a new instantiation of every List method it calls at the first hit).
    /// </summary>
    sealed class Parts
    {
        Part[] items = new Part[4];
        public int Count { get; private set; }
        public ref readonly Part this[int i] => ref items[i];
        public void Add(in Part p)
        {
            if (Count == items.Length) System.Array.Resize(ref items, Count * 2);
            items[Count++] = p;
        }
        public void Clear() { System.Array.Clear(items, 0, Count); Count = 0; }
    }

    sealed class Clip
    {
        public DamageSign Sign;       // the engine draws it: none of the nodes below
        public bool Shown;            // placed since it was made, and not hidden
        public Vector2 At;            // where, in the window's pixels
        public float Size = 1;        // the window's pixels per movie pixel, by its distance
        Node2D wrap;
        public Node2D Wrap => wrap ??= new Node2D { Name = "wrapper", Visible = false };
        public AniSet Set;
        public MovieClipNode Ani;
        public int[] Remove;
        public double Frame;          // the ani's playhead, at the movie's frame rate
        public double Age;            // frames since creation: the looping clips added to its slots
        public MovieClipNode Loop1, Loop2, Loop3;
        public Num Number, Copy;
        public readonly Parts Parts = new();    // the critical texts and the extra effect
        public int Container = -1;
        public int Epoch;
        // what Build was given, kept so a resize can make the nodes again at the new scale (the clip is pooled: the buffer grows once)
        public DamageLook Look;
        public char[] Value = new char[32];
        public int ValueLen;
        public bool IsNumber;
        public string GradeName, IconPath;
        public ReadabilityOptions.DamageGradeBucket GradeBucket;
        public float Scale, Alpha;
        public int Gen;               // bumped on release: an entry holding an older generation sees its clip gone
        public bool Gone;

        public int Last => (Sign != null ? Sign.Ani.Sweep.Frames : Ani.FrameCount) - 1;
        /// <summary>The frame of the ani's "_next" label, below zero without one.</summary>
        public int Next => Sign != null ? Sign.Ani.Next : Ani.Labels.TryGetValue("_next", out int f) ? f : -1;

        /// <summary>Drawn at <see cref="At"/> from now on.</summary>
        public void Place()
        {
            Shown = true;
            if (Sign != null) { Sign.Place(At, Size, Scale); return; }
            var w = Wrap;
            w.Visible = true;
            w.Position = At;
            w.Scale = new Vector2(Size, Size);     // x the wrapper's own scale (m_fScale), 1
        }

        public void Hide()
        {
            Shown = false;
            Sign?.Hide();
            if (wrap != null) wrap.Visible = false;
        }

        /// <summary>The ani at a frame, its slot clips at the clip's age.</summary>
        public void Goto(int frame)
        {
            if (Sign != null) { Sign.Show(frame); return; }
            Ani.GotoFrame(frame);
            Loop(Loop1, Age); Loop(Loop2, Age); Loop(Loop3, Age);
        }

        public void FreeWrap() { wrap?.Free(); wrap = null; }
    }

    sealed class Entry : DamageInfo
    {
        public Clip Clip;
        public int Gen;
        public Vector3 Pos;            // the stored world point (normals)
        public DamageTarget Target => (DamageTarget)Owner;
        /// <summary>The clip is still this entry's and not removed.</summary>
        public bool Live => Clip.Gen == Gen && !Clip.Gone;
    }

    UiMovie movie;
    /// <summary>commondamagefont: the critical texts, the Miss / Block / Exp glyphs and every gem font's Miss, Block and
    /// critical text (DamageTextFactory's loadSwf("CommonDamageFont.swf"), see <see cref="Resolve"/>).</summary>
    UiMovie common;
    float u = 1;
    float buildScale = 1;              // u * max(1, EffectiveScaleStep / 100): rasterization scale for crisp vector/text glyphs up to 200%
    int lastScaleStep = 100;
    int epoch;                         // the scale the pooled nodes were built at: bumped on a resize or scale-step change
    readonly DamageTextLayout layout;
    readonly DamageList<Entry> normals, followers;
    readonly List<Clip> clips = new();
    readonly Dictionary<Node3D, DamageTarget> targets = new();
    readonly List<Node3D> goneTargets = new();
    readonly Node2D[] containers = new Node2D[4];
    readonly Ms2.Formats.Pack.PackSet packs;
    readonly UiAssets assets;
    static readonly NodePath ModelPath = "Model";
    readonly Queue<(int Value, int Type)> queue = new();     // m_queue: quest exp for the own PC (DamageQueueParam)
    double lastQueueTime;              // m_nLastQueueTime
    readonly MesoPickupSum mesoSums = new();     // Experimental meso_pickup_sum: each picker's running sum (empty when off)
    double clock;                      // ms
    Camera3D camera;
    Field field;
    Player player;
    DamageTarget self;
    bool observer;                     // m_bObserver (UIDamageText::SetObserver @0x1419139d0, uidamagetext.cpp:564)
    long observedId;                   // m_nObservedId (UIDamageText::SetObservedId @0x1419139f0, uidamagetext.cpp:571)
    static readonly Ms2.Formats.Options.GameOption.Battle defaultBattle = new();

    /// <summary>UIDamageText::m_bObserver: skips show-distance cap and other-damage scale/alpha, and forces User target on the observed caster.</summary>
    public bool Observer => observer;
    /// <summary>UIDamageText::m_nObservedId: the observed fighter's character id whose outgoing PC hits use the User look.</summary>
    public long ObservedId => observedId;

    /// <summary>UIDamageText::SetObserver (@0x1419139d0, uidamagetext.cpp:564).</summary>
    public void SetObserver(bool on) => observer = on;

    /// <summary>UIDamageText::SetObservedId (@0x1419139f0, uidamagetext.cpp:571).</summary>
    public void SetObservedId(long id) => observedId = id;

    // per-hit cost: the looks, the nodes, the clips and the entries are reused, so a hit allocates nothing once warm
    readonly DamageLookCache looks = new();
    readonly char[] text = new char[32];
    // Pooled compact suffix/decimal Labels indexed by charIndex (0='.',1='K',2='M',3='B',4='T') * 5 + styleIndex (0..4):
    // plain array of stacks avoids tuple dictionary keys and allocates 0 bytes per hit once warm.
    readonly Stack<SuffixGlyph>[] suffixPool = new Stack<SuffixGlyph>[25];
    /// <summary>
    /// A movie's pooled glyph nodes by class, and the classes it does not have. Keyed by reference types only, so the
    /// lookups run the shared code the ReadyToRun image holds (a (movie, class) tuple key is compiled at the first hit).
    /// </summary>
    sealed class MoviePool
    {
        public readonly Dictionary<string, Stack<MovieClipNode>> Nodes = new();
        public readonly HashSet<string> Missing = new();
        public void Free() { foreach (var st in Nodes.Values) while (st.TryPop(out var n)) n.Free(); }
    }
    readonly Dictionary<UiMovie, MoviePool> nodePool = new();
    readonly Dictionary<string, Stack<AniSet>> aniPool = new();
    readonly Stack<Num> numPool = new();
    readonly Stack<Clip> clipPool = new();
    // released clips still on the stage, hidden, with their ani in the wrapper, by ani class and container: a node entering
    // the tree costs Godot's enter-tree notifications (each a managed call on a C# node), so a reused clip skips the wrapper's
    // and the ani's and only its number enters
    readonly Dictionary<(string Cls, int Container), Stack<Clip>> keptClips = new();
    readonly Stack<Entry> entryPool = new();

    // GFxMovieDamage's gem fonts (m_90): the font movies by id text
    readonly DamageFonts fonts = new();
    readonly Dictionary<string, UiMovie> fontMovies = new();
    readonly List<int> expired = new();

    // Colour-blind damage grade remapping: one shared Shader + at most 5 shared ShaderMaterials (one per DamageGradeBucket
    // OwnHit..Miss), allocated once and reused by every clip of that grade (zero per-hit allocation, zero material duplication).
    static readonly StringName CbDarkParam = "cb_dark", CbLightParam = "cb_light", CbOutlineParam = "cb_outline_boost";
    static Shader gradeShader;
    // The colour goes out multiplied. Red below zero marks added light, as in the shader of DamageSigns.
    const string GradeShaderCode = @"shader_type canvas_item;
render_mode blend_premul_alpha;
global uniform float ms2_hdr_2d;
uniform vec3 cb_dark = vec3(1.0);
uniform vec3 cb_light = vec3(1.0);
uniform float cb_outline_boost = 0.0;
varying flat float light;
void vertex() {
    light = step(COLOR.r, -1e-6);
    if (light > 0.5) {
        float r = -COLOR.r;
        if (ms2_hdr_2d > 0.5) {
            r *= 12.92;
            r = r <= 0.04045 ? r / 12.92 : pow((r + 0.055) / 1.055, 2.4);
        }
        COLOR.r = r;
    }
}
void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    vec4 c = tex * COLOR;
    if (c.a <= 0.001) {
        COLOR = vec4(0.0);
    } else {
        float lum = dot(c.rgb, vec3(0.299, 0.587, 0.114));
        float outline_mask = smoothstep(0.12, 0.30, lum);
        float hi_mask = smoothstep(0.75, 0.98, lum);
        vec3 graded = mix(cb_dark, cb_light, smoothstep(0.20, 0.85, lum));
        graded = mix(graded, vec3(1.0), hi_mask * 0.45);
        vec3 dark_edge = c.rgb * (1.0 - cb_outline_boost * 0.75);
        COLOR = vec4(mix(dark_edge, graded, outline_mask) * c.a, light > 0.5 ? 0.0 : c.a);
    }
}";
    /// <summary>Every shader form built by this class, for the compile check.</summary>
    internal static IEnumerable<(string Name, string Code)> ShaderForms()
    {
        yield return ("damage grade", GradeShaderCode);
        yield return ("damage numbers", DamageSigns.ShaderCode);
    }

    readonly ShaderMaterial[] gradeMats = new ShaderMaterial[6];
    ReadabilityOptions.ColourBlindMode cbMode;

    /// <summary>Count of shared grade ShaderMaterials currently created on this DamageText (0 when Off, 5 once active).</summary>
    public int SharedGradeMaterialCount
    {
        get
        {
            int n = 0;
            for (int i = 1; i < gradeMats.Length; i++) if (gradeMats[i] != null) n++;
            return n;
        }
    }

    public override void _EnterTree()
    {
        Settings.ColourBlindChanged += OnColourBlindChanged;
        OnColourBlindChanged(Settings.ColourBlind);
    }

    public override void _ExitTree()
    {
        Settings.ColourBlindChanged -= OnColourBlindChanged;
    }

    void OnColourBlindChanged(ReadabilityOptions.ColourBlindMode mode)
    {
        if (cbMode == mode && (mode == ReadabilityOptions.ColourBlindMode.Off || gradeMats[1] != null)) return;
        cbMode = mode;
        if (mode != ReadabilityOptions.ColourBlindMode.Off)
        {
            gradeShader ??= new Shader { Code = GradeShaderCode };
            for (int i = 1; i < gradeMats.Length; i++)
            {
                var mat = gradeMats[i] ??= new ShaderMaterial { Shader = gradeShader };
                var r = ReadabilityOptions.DamageGradeRamp(mode, (ReadabilityOptions.DamageGradeBucket)i);
                mat.SetShaderParameter(CbDarkParam, new Vector3(r.DarkR, r.DarkG, r.DarkB));
                mat.SetShaderParameter(CbLightParam, new Vector3(r.LightR, r.LightG, r.LightB));
                mat.SetShaderParameter(CbOutlineParam, r.OutlineBoost);
            }
        }
        for (int i = 0; i < clips.Count; i++)
            if (!clips[i].Gone) ApplyGradeMaterial(clips[i]);
        if (mode == ReadabilityOptions.ColourBlindMode.Off) FreeGradeMaterials();
    }

    void FreeGradeMaterials()
    {
        for (int i = 1; i < gradeMats.Length; i++)
        {
            gradeMats[i]?.Dispose();
            gradeMats[i] = null;
        }
    }

    ShaderMaterial GradeMaterial(ReadabilityOptions.DamageGradeBucket bucket) =>
        cbMode == ReadabilityOptions.ColourBlindMode.Off || bucket == ReadabilityOptions.DamageGradeBucket.None
            ? null
            : gradeMats[(int)bucket];

    static void SetRootMaterial(CanvasItem ci, Material mat)
    {
        ci.Material = mat;
        ci.UseParentMaterial = mat == null;
    }

    void ApplyGradeMaterial(Clip c)
    {
        if (c.Sign != null) { Paint(c); return; }
        var mat = GradeMaterial(c.GradeBucket);
        if (c.Number != null) SetRootMaterial(c.Number.Node, mat);
        if (c.Copy != null) SetRootMaterial(c.Copy.Node, mat);
        for (int i = 0; i < c.Parts.Count; i++) SetRootMaterial(c.Parts[i].Node, mat);
    }

    /// <summary>Marks every CanvasItem under a freshly built glyph node to inherit its parent's material so setting one
    /// shared ShaderMaterial on the number / crit root recolours every digit sprite with zero per-hit allocation.</summary>
    static void MarkInheritMaterial(Node node)
    {
        if (node is CanvasItem ci && ci.Material == null) ci.UseParentMaterial = true;
        for (int i = 0, n = node.GetChildCount(); i < n; i++) MarkInheritMaterial(node.GetChild(i));
    }

    public DamageText(UiAssets ui, ClientConstants constants, Vector2 window)
    {
        layout = DamageTextLayout.From(constants);
        normals = new(layout.MaxIndex);
        followers = new(layout.MaxIndex);
        Name = "DamageText";
        Layer = MovieLayerHost.WorldCanvasLayer(Ms2.Ui.CommonDepth.Damage);
        MovieLayerHost.Bind(this, Ms2.Ui.CommonDepth.Damage);   // UIDamageText's layer is 8 (m_2c, uidamagetext.cpp:207)
        Offset = UiScale.MovieOrigin;
        packs = ui.Packs;
        assets = ui;
        u = UiScale.For(window);
        lastScaleStep = EffectiveScaleStep();
        buildScale = u * MathF.Max(1f, lastScaleStep / 100f);
        signs = new DamageSigns(this, ui, DropNumbers, RaiseNumbers) { Scale = buildScale };
        if (!signs.Expected) { Classic(); Warm(); }     // else warm once the pictures are read
        OnLoaderCall("loadComplete", "uidamagetext");
        cbMode = Settings.ColourBlind;
        if (cbMode != ReadabilityOptions.ColourBlindMode.Off) OnColourBlindChanged(cbMode);
    }

    readonly DamageSigns signs;
    bool classicRead, warm;

    /// <summary>There is something to draw the numbers with.</summary>
    bool Drawable => signs != null && (signs.Expected || movie != null);

    /// <summary>The movies the numbers are made of when they are nodes ("Original windows"), read at the first use. False without them.</summary>
    bool Classic()
    {
        if (classicRead) return movie != null;
        classicRead = true;
        // DamageTextFactory's containers in their draw order (DamageLook.ListNormal .. MyCritical)
        string[] names = ["m_listNormal", "m_listCritical", "m_myDamageNormal", "m_myDamageCritical"];
        for (int i = 0; i < containers.Length; i++) AddChild(containers[i] = new Node2D { Name = names[i] });
        try { movie = new UiMovie(assets, "uidamagetext"); } catch (Exception e) { GD.PushWarning("damage text movie: " + e.Message); }
        if (movie == null) return false;
        // DamageTextFactory() loads CommonDamageFont.swf into a Loader child once (loadSwf, then onLoadCompleSwf runs
        // DamageTextCommon.init: initNumbers, initAni, initMovieClip, initImageText); its classes are then found by name
        // like the factory's own (getnerateMovieClipFromString's getDefinitionByName)
        try { common = new UiMovie(assets, "commondamagefont"); } catch (Exception e) { GD.PushWarning("damage text font movie: " + e.Message); }
        ReadFonts();
        return true;
    }

    /// <summary>The numbers go off the stage and what draws them is let go: the other way of drawing them takes over, or the layer leaves the tree.</summary>
    void DropNumbers()
    {
        DropPools();
        foreach (var c in clips)
        {
            if (c.Sign != null) { signs.Give(c.Sign); c.Sign = null; continue; }
            Strip(c);
            if (c.Container >= 0) { containers[c.Container].RemoveChild(c.Wrap); c.Container = -1; }
            c.FreeWrap();
        }
        foreach (var c in clipPool) c.FreeWrap();
    }

    /// <summary>The numbers that are on, back on the stage where they were.</summary>
    void RaiseNumbers()
    {
        ReadFonts();
        foreach (var c in clips) if (!c.Gone) Rebuild(c);
    }

    // s_arrSavedFontIds (0x143abb070, gfxmoviedamage.cpp:31): the gem fonts the last damage text held when it went, static
    static readonly List<int> savedFontIds = new();

    /// <summary>
    /// The damage root movie's loader calls (GFxMovieDamage::vfunc_4 @0x140b61200, gfxmoviedamage.cpp:137-185, the
    /// interface of "CommonDamageText.gfx", GFxManager's m_strDamageText): the root movie and its loader are not read here,
    /// so the port raises the calls itself once a movie has been read. "loadInit" hands the loaded root to the swf entity
    /// manager (vfunc_7, which UiMovie's read stands for); "loadComplete" (vfunc_9) of a gem's uidamagefont_&lt;id&gt;
    /// gives the font to the damage text (UIDamageText::LoadFont, done by <see cref="LoadDamageFont"/>), and of the
    /// damage text movie itself, an entity that is no UIDamageFont, reloads the fonts the last one held (FUN_140b621a0
    /// @0x140b621a0, :314: LoadDamageFont of every saved id, then the list is emptied).
    /// </summary>
    void OnLoaderCall(string call, string loaded)
    {
        if (!call.Equals("loadComplete", StringComparison.OrdinalIgnoreCase) || !Drawable) return;   // "loadInit": nothing more
        if (loaded.StartsWith("uidamagefont_", StringComparison.OrdinalIgnoreCase)) return;
        if (savedFontIds.Count == 0) return;
        var ids = savedFontIds.ToArray();
        savedFontIds.Clear();
        foreach (int id in ids) LoadDamageFont(id);
    }

    /// <summary>
    /// One clip of each common look built and released at load: a monster's normal and critical number dealt by the own PC
    /// and a normal number on the own PC. The port's pools and the code they run are then ready before the first hit,
    /// which the client does not need (it has no pool). Public for the checks.
    /// </summary>
    public void Warm()
    {
        warm = true;
        if (!Drawable) return;
        WarmLook(false, 0);
        WarmLook(false, 1);
        WarmLook(true, 0);
    }

    void WarmLook(bool pc, int grade)
    {
        string target = DamageTextNames.TargetKindName(DamageTextNames.TargetKind(pc), true);
        int len = DamageTextNames.ValueChars(12345, grade, text);
        string kind = DamageTextNames.ValueKind(grade);
        var look = looks.Get(kind, target, DamageTextNames.GradeName(grade), null, true);
        var clip = Build(look, text.AsSpan(0, len), DamageLook.IsNumber(kind), "", null, 1, -1);
        if (clip == null) return;
        clips.Remove(clip);
        Kill(clip);
        Release(clip);
    }

    /// <summary>The nodes the pools hold, for the checks: outside the tree, but for the kept clips (hidden in their containers).</summary>
    public int PooledNodes
    {
        get
        {
            int n = numPool.Count + clipPool.Count + (signs?.Kept ?? 0);
            foreach (var st in keptClips.Values) n += st.Count;
            foreach (var mp in nodePool.Values) foreach (var st in mp.Nodes.Values) n += st.Count;
            foreach (var st in aniPool.Values) n += st.Count;
            for (int i = 0; i < suffixPool.Length; i++) if (suffixPool[i] != null) n += suffixPool[i].Count;
            return n;
        }
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete) return;
        // GFxMovieDamage::vfunc_11 (@0x140b61190, gfxmoviedamage.cpp:126), from its destructor: SaveLoadedFontIds before
        // the fonts go, so the next damage text movie's loadComplete loads them again
        if (Drawable) fonts.SaveIds(savedFontIds);
        signs?.End();
        FreePools();
    }

    /// <summary>The HUD goes: the pooled nodes are outside the tree, so the tree's free does not reach them. The kept clips are
    /// in it and go with it.</summary>
    void FreePools()
    {
        keptClips.Clear();
        foreach (var mp in nodePool.Values) mp.Free();
        nodePool.Clear();
        foreach (var st in aniPool.Values) while (st.TryPop(out var set)) set.Ani.Free();
        aniPool.Clear();
        while (numPool.TryPop(out var n)) n.Node.Free();
        while (clipPool.TryPop(out var c)) c.FreeWrap();
        FreeSuffixPool();
        FreeGradeMaterials();
    }

    void FreeSuffixPool()
    {
        for (int i = 0; i < suffixPool.Length; i++)
        {
            if (suffixPool[i] == null) continue;
            while (suffixPool[i].TryPop(out var g)) g.Node.Free();
        }
    }

    public DamageText() { }

    /// <summary>
    /// The window was resized: the movie's new viewport scale (GFxManager::ResizeMovies, GFxMovie::vfunc_7,
    /// gfxmovie.cpp:146), kept alive with its state. The pooled nodes are dropped and the floating numbers are made again
    /// (<see cref="Rebuild"/>), which the client's Scaleform does by drawing them at the new viewport scale.
    /// </summary>
    public void Resize(Vector2 window)
    {
        float nu = UiScale.For(window);
        if (nu == u) return;
        u = nu;
        lastScaleStep = EffectiveScaleStep();
        buildScale = u * MathF.Max(1f, lastScaleStep / 100f);
        RebuildAll();
    }

    int EffectiveScaleStep() =>
        DamageTextNames.EffectiveScaleStep(GameOptions.Current?.InterfaceOption?.DamageTextScaleStep ?? 100, Settings.DamageTextScale);

    /// <summary>When the effective damage text scale step changes live (Interface slider or Experimental override),
    /// refreshes the build scale so vector/text glyphs rasterize crisply up to 200% instead of stretching a 1x raster.</summary>
    void SyncScale(int step)
    {
        if (step == lastScaleStep) return;
        lastScaleStep = step;
        float nb = u * MathF.Max(1f, step / 100f);
        if (nb == buildScale) return;
        buildScale = nb;
        RebuildAll();
    }

    void RebuildAll()
    {
        DropPools();
        if (signs != null) signs.Scale = buildScale;
        for (int i = 0; i < clips.Count; i++) if (!clips[i].Gone) Rebuild(clips[i]);
    }

    /// <summary>The pooled nodes were built at the old scale: dropped, and the shown ones are freed when they are released.</summary>
    void DropPools()
    {
        epoch++;
        foreach (var mp in nodePool.Values) mp.Free();
        foreach (var st in aniPool.Values) while (st.TryPop(out var set)) set.Ani.Free();
        foreach (var st in keptClips.Values) while (st.TryPop(out var c)) Discard(c);
        FreeSuffixPool();
    }

    /// <summary>
    /// A floating number made again at the new scale, as Scaleform draws it again at the new viewport scale: its nodes from what
    /// Build kept, on the same wrapper (place, shown state), at the same frame, with the slot loops at the same age.
    /// </summary>
    void Rebuild(Clip c)
    {
        bool shown = c.Shown;
        Strip(c);
        if (!Assemble(c)) { Kill(c); return; }
        c.Goto(Math.Min((int)c.Frame, c.Last));
        if (shown) c.Place();
    }

    /// <summary>The floating numbers and how many of them were built at the current scale, for the checks.</summary>
    public (int Live, int AtScale) LiveClips()
    {
        int live = 0, at = 0;
        foreach (var c in clips) if (!c.Gone) { live++; if (c.Epoch == epoch && (c.Sign != null || c.Set?.Epoch == epoch)) at++; }
        return (live, at);
    }

    /// <summary>What a floating clip's nodes are, for the checks: the scale its ani and its number's glyphs were built at
    /// (<see cref="MovieClipNode.sx"/>), the ani's frame, the wrapper's shown state and container, and whether the number
    /// sits in the ani.</summary>
    public readonly record struct ClipLook(double AniScale, double GlyphScaleMin, double GlyphScaleMax, int Glyphs, int Frame,
        bool Shown, Node Container, bool NumberInAni);

    /// <summary>The <see cref="ClipLook"/> of each floating number, in clip order, for the checks.</summary>
    public void ClipLooks(List<ClipLook> into)
    {
        into.Clear();
        foreach (var c in clips)
        {
            if (c.Gone) continue;
            if (c.Sign != null) { into.Add(new ClipLook(buildScale, buildScale, buildScale, 0, (int)c.Frame, c.Shown, null, true)); continue; }
            double min = double.MaxValue, max = 0;
            int glyphs = c.Number?.Parts.Count ?? 0;
            for (int i = 0; i < glyphs; i++)
            {
                double s = c.Number.Parts[i].Node.sx;
                min = Math.Min(min, s); max = Math.Max(max, s);
            }
            into.Add(new ClipLook(c.Ani?.sx ?? 0, glyphs > 0 ? min : 0, max, glyphs, c.Ani?.Frame ?? -1, c.Wrap.Visible,
                c.Wrap.GetParent(), c.Ani != null && c.Number != null && c.Ani.IsAncestorOf(c.Number.Node)));
        }
    }

    /// <summary>Each floating number shown and moved to <paramref name="frame"/> (its last frame at most), as a placed number
    /// that has played a while, for the checks.</summary>
    public void ShowAtFrameForCheck(int frame)
    {
        foreach (var c in clips)
        {
            if (c.Gone) continue;
            c.Frame = Math.Min(frame, c.Last);
            c.Goto((int)c.Frame);
            c.Place();
        }
    }

    /// <summary>One number kept floating (Warm releases its own), for the checks: on a monster, or on the player when
    /// <paramref name="pc"/>; <paramref name="gradeName"/> replaces the grade's own name (RecoverCritical). False when it is not built.</summary>
    public bool FloatForCheck(int grade = 0, bool pc = false, string gradeName = null, long value = 12345, float scale = 1f)
    {
        if (!Drawable) return false;
        int len = DamageTextNames.ValueChars(value, grade, text, Settings.DamageNumberFormat);
        string kind = DamageTextNames.ValueKind(grade);
        var look = looks.Get(kind, DamageTextNames.TargetKindName(DamageTextNames.TargetKind(pc), true), gradeName ?? DamageTextNames.GradeName(grade), null, true);
        var bucket = ReadabilityOptions.ClassifyDamageGrade(0, grade, pc);
        return Build(look, text.AsSpan(0, len), DamageLook.IsNumber(kind), "", null, scale, -1, bucket) != null;
    }

    /// <summary>One number of <paramref name="look"/> kept floating with the text as given, for the checks. False when it is not built.</summary>
    internal bool FloatForCheck(DamageLook look, string value, string grade = "", string icon = null, float scale = 1, float alpha = -1,
        ReadabilityOptions.DamageGradeBucket bucket = ReadabilityOptions.DamageGradeBucket.None) =>
        Drawable && Build(look, value.AsSpan(), DamageLook.IsNumber(value), grade, icon, scale, alpha, bucket) != null;

    /// <summary>The colours of <paramref name="mode"/> without the setting, for the checks.</summary>
    internal void ColourBlindForCheck(ReadabilityOptions.ColourBlindMode mode) => OnColourBlindChanged(mode);
    /// <summary>What the engine's way could not draw, for the checks; null when nothing.</summary>
    internal string GapForCheck => signs.Gap;

    /// <summary>Floating number <paramref name="index"/> shown at <paramref name="at"/> on <paramref name="frame"/> of its ani, for the shots.</summary>
    public void PoseForCheck(int index, int frame, Vector2 at)
    {
        var c = clips[index];
        c.Frame = Math.Min(frame, c.Last);
        c.Goto((int)c.Frame);
        c.At = at;
        c.Place();
    }

    /// <summary>
    /// For the checks: one number of the look built and released at once; the movie and class of every node it held, as
    /// "movie/class" (the number's glyphs, then the critical texts and the extra effect), or null when none was built.
    /// </summary>
    public List<string> PartsForCheck(DamageLook look, string value, string grade)
    {
        var clip = Build(look, value.AsSpan(), DamageLook.IsNumber(value), grade, null, 1, -1);
        if (clip == null) return null;
        var l = new List<string>();
        if (clip.Sign != null) signs.NamesOf(clip.Sign, l);
        else for (int i = 0; i < clip.Number.Parts.Count; i++) l.Add(clip.Number.Parts[i].Movie.Name + "/" + clip.Number.Parts[i].Class);
        for (int i = 0; i < clip.Parts.Count; i++) l.Add(clip.Parts[i].Movie.Name + "/" + clip.Parts[i].Class);
        clips.Remove(clip);
        Kill(clip);
        Release(clip);
        return l;
    }

    /// <summary>
    /// UIDamageText::ClearAll (@0x1419135c0, uidamagetext.cpp:523), which a field move runs from GFxMovieDamage::
    /// UnloadExpiredFonts (@0x140b61ce0, gfxmoviedamage.cpp:249, called by CUIService FUN_141ad9dc0 in FUN_141adb900,
    /// uiservice.cpp:1316): the normal and follower lists and their counters are emptied (m_normals, m_ownerFollowers,
    /// m_counter, m_ownerFollowerCounter, their positions and m_queue) and ClearContainer removes every shown number. The
    /// old field's camera and player are dropped with them and found again in the new field. There is no spawn queue
    /// is emptied too; there is no m_bClearing here. Then UnloadExpiredFonts' expiry: every gem font not asked for in the
    /// last 60 s of server time is unloaded (<see cref="DamageFonts.Expire"/>), its movie and its pooled glyphs dropped.
    /// </summary>
    public void ClearAll()
    {
        ReturnEntries(normals);
        ReturnEntries(followers);
        normals.Clear();
        followers.Clear();
        foreach (var c in clips) { Kill(c); Release(c); }       // ClearContainer
        clips.Clear();
        targets.Clear();
        queue.Clear();
        mesoSums.Clear();
        camera = null; field = null; player = null; self = null;
        expired.Clear();
        fonts.Expire(ServerTime(), expired);
        foreach (int id in expired) UnloadFont(fonts.Name(id));
    }

    void ReturnEntries(DamageList<Entry> list)
    {
        for (var n = list.First; n != null; n = n.Next) Free(n.Value);
    }

    static long ServerTime() => Ms2Godot.Net.LiveSession.Instance?.ServerTime ?? 0;

    /// <summary>
    /// GFxMovieDamage::LoadDamageFont (@0x140b61900, gfxmoviedamage.cpp:210) for a gem's font id (CUIService
    /// FUN_141ad9c40, uiservice.cpp:608): nothing without the damage text movie or for id 0; a font already loaded is
    /// restamped; a new one loads its uidamagefont_&lt;id&gt; movie (UIDamageText::LoadFont, DamageTextCommon.loadDamageFont).
    /// The client loads the swf and preloads queued ids one a frame (vfunc_8); here the movie is read at once.
    /// </summary>
    public void LoadDamageFont(int id)
    {
        if (!Drawable || fonts.Load(id, ServerTime()) != DamageFonts.LoadResult.Loaded) return;
        string name = fonts.Name(id);
        if (ReadFont(name)) OnLoaderCall("loadComplete", "uidamagefont_" + name);
    }

    // the engine's pictures of it are read beside the game: its numbers have the plain look until then
    bool ReadFont(string name)
    {
        if (signs.Expected) { signs.LoadFont(name); return true; }
        if (movie == null || fontMovies.ContainsKey(name)) return false;
        try { fontMovies[name] = new UiMovie(assets, "uidamagefont_" + name); return true; }
        catch (Exception e) { GD.PushWarning("damage font " + name + ": " + e.Message); return false; }
    }

    void ReadFonts()
    {
        var ids = new List<int>();
        fonts.SaveIds(ids);
        foreach (int id in ids) ReadFont(fonts.Name(id));
    }

    /// <summary>The gem font is loaded and its movie read: a number may use it.</summary>
    public bool FontLoaded(int id) => fonts.Loaded(id) &&
        (signs.Expected ? signs.FontReady(fonts.Name(id)) : fontMovies.ContainsKey(fonts.Name(id)));

    /// <summary>The words in the look of a loaded font are there too (the checks).</summary>
    internal bool FontWordsRead(int id) => !signs.Engine || signs.FontWordsRead(fonts.Name(id));

    /// <summary>UIDamageText::UnloadFont / unloadDamageFont: the font's movie and the glyphs pooled from it go.</summary>
    void UnloadFont(string name)
    {
        signs?.UnloadFont(name);
        if (!fontMovies.Remove(name, out var m)) return;
        if (nodePool.Remove(m, out var mp)) mp.Free();
    }

    /// <summary>The numbers in the lists and the clips shown, for checks.</summary>
    public int Count => normals.Count + followers.Count + clips.Count;

    /// <summary>For the checks: the numbers on the stage (not removed) showing <paramref name="value"/>, and the gain
    /// numbers in the normals list.</summary>
    public (int Shown, int Gains) GainsForCheck(string value)
    {
        int shown = 0, gains = 0;
        foreach (var c in clips) if (!c.Gone && value.AsSpan().SequenceEqual(c.Value.AsSpan(0, c.ValueLen))) shown++;
        for (var node = normals.First; node != null; node = node.Next) if (node.Value.Type == 1 && node.Value.Live) gains++;
        return (shown, gains);
    }

    /// <summary>A number on an npc; <paramref name="casterMe"/> when the local player dealt it.</summary>
    /// <para><paramref name="gem"/> the caster's gem font id when it shows (<see cref="DamageTextNames.GemShows"/>), 0 for none.</para>
    /// <para><paramref name="mySummon"/> the caster is a pet of the local player (FUN_141911e90's bMySummon): the other-damage scale and alpha skip it.</para>
    /// <para><paramref name="hitPos"/> the record's hit point in client space (kHitPos, a tag 0x11 npc's aimed point); zero for the anchor.</para>
    public void OnNpc(FieldNpcs.Placed n, long value, int grade, bool casterMe = true, int gem = 0, bool mySummon = false,
        System.Numerics.Vector3 hitPos = default)
    {
        if (!Ready() || n?.Root == null) return;
        // a non-zero kHitPos replaces the Eff_Damage anchor (FUN_141911e90); client space (x, y, z up) to the scene's (x, z, -y)
        Vector3? at = hitPos == default ? null : new Vector3(hitPos.X, hitPos.Z, -hitPos.Y);
        Spawn(NpcTarget(n), value, grade, casterMe, gem, true, mySummon, at);
    }

    /// <summary>CNpc::FlushDamageText (@0x141093910): an npc's exp at the end of its death sequence, FUN_141912a80 type 0 on
    /// the npc (its Eff_Body).</summary>
    public void OnNpcExp(FieldNpcs.Placed n, long exp)
    {
        if (!Ready() || n?.Root == null || exp <= 0) return;
        Gain(NpcTarget(n), (int)exp, 0, null);
    }

    DamageTarget NpcTarget(FieldNpcs.Placed n)
    {
        if (!targets.TryGetValue(n.Root, out var t) || t.Gone)
            targets[n.Root] = t = new DamageTarget(n.Root, () => NpcPresence.Dummy(n, "Eff_Damage") ?? n.Root.GlobalPosition, false,
                () => NpcPresence.Dummy(n, "Eff_Body") ?? n.Root.GlobalPosition);
        return t;
    }

    /// <summary>A number on another player (RemoteLayer's target for it); <paramref name="casterMe"/> when the local player dealt it,
    /// <paramref name="user"/> its bUser (<see cref="DamageTextNames.TargetUser"/>): the User look, else the Monster one.</summary>
    public void OnPc(DamageTarget pc, long value, int grade, bool casterMe, int gem = 0, bool user = true, bool mySummon = false)
    {
        if (!Ready() || pc == null || pc.Gone) return;
        if (!targets.TryGetValue(pc.Root, out var t) || t.Gone) targets[pc.Root] = t = pc;
        Spawn(t, value, grade, casterMe, gem, user, mySummon);
    }

    /// <summary>A number on the own PC.</summary>
    public void OnPlayer(long value, int grade)
    {
        if (!Ready() || self == null) return;
        Spawn(self, value, grade, false, 0, true);
    }

    /// <summary>
    /// OnExpUp's number for the own PC (scenestategame.cpp:4152-4170): quest exp (<see cref="DamageTextNames.QuestExp"/>)
    /// waits in the queue (FUN_1419129d0), any other shows now (FUN_141912a80 type 0).
    /// </summary>
    public void OnExp(long exp, int type)
    {
        if (!Ready() || self == null) return;
        if (DamageTextNames.QuestExp(type)) queue.Enqueue(((int)exp, 0));
        else Gain(self, (int)exp, 0, null);
    }

    /// <summary>A meso drop reached its picker (CDropItem::SetState(3), dropitem.cpp:675-684): FUN_141912a80 type 1 on the
    /// picker, another player's target or null for the own PC.</summary>
    public void OnMeso(DamageTarget pc, long meso)
    {
        if (!Ready() || (pc ?? self) is not { } t) return;
        if (!Settings.MesoPickupSum) { Gain(t, (int)meso, 1, null); return; }
        // Experimental meso_pickup_sum: the picker's pickups within MesoPickupSum.WindowMs show as one number, the
        // number for the earlier part taken away and the sum shown in its place
        long sum = mesoSums.Add(t, meso, clock, out var shown, out int gen);
        if (shown is Clip c) TakeBack(c, gen);
        if (Gain(t, (int)sum, 1, null) is { } now) mesoSums.SetShown(t, now, now.Gen);
    }

    /// <summary>A gain number replaced by a newer one: out of its list if it is still there and off the stage, jumped or not.</summary>
    void TakeBack(Clip c, int gen)
    {
        if (c.Gen != gen || c.Gone) return;
        for (var node = normals.First; node != null; node = node.Next)
        {
            var e = node.Value;
            if (e.Clip != c || e.Gen != gen) continue;
            normals.Remove(node);
            normals.Decrement(e.Owner, 1, e.Mine);
            Free(e);
            break;
        }
        Kill(c);
    }

    /// <summary>An item drop of type 3 reached its picker (dropitem.cpp:686-694): FUN_141913060 with the count and the item's
    /// icon path; <paramref name="pc"/> null for the own PC.</summary>
    public void OnItem(DamageTarget pc, int count, string iconPath)
    {
        if (!Ready() || (pc ?? self) is not { } t) return;
        Gain(t, count, 2, iconPath);
    }

    bool Ready()
    {
        if (!Drawable) return false;
        camera ??= GetViewport().GetCamera3D();
        field ??= GetTree().GetFirstNodeInGroup(Field.Group) as Field;
        player ??= GetTree().GetFirstNodeInGroup(Player.Group) as Player;
        if (player != null && (self == null || self.Gone))
        {
            var dummies = EffectDummyTable.Load(packs).Pc(player.Gender);
            var p = player;
            Node3D model = null;
            // the model is looked up while it is not there yet (a player made before its visual)
            Vector3 At(string dummy)
            {
                // a mounted player: its ridee's node only, else the position, never the rider model's (PCBase::FUN_141675150,
                // pcbase.cpp:2973-2984, through GetAnchorPosition, uidamagetext.cpp:682-694)
                if (p.Mount is { } mount) return mount.EffectPoint(dummy) ?? p.GlobalPosition;
                if (model == null || !IsInstanceValid(model)) model = p.Visual?.GetNodeOrNull<Node3D>(ModelPath);
                return DummyAnchor.Point(dummies, dummy, model, p.RootName) ?? p.GlobalPosition;
            }
            self = new DamageTarget(p, () => At("Eff_Damage"), true, () => At("Eff_Body"));
        }
        return camera != null && player != null;
    }

    /// <summary>
    /// FUN_141911e90 (@0x141911e90) after the show test (DamageNumbers.Shows, RemoteLayer): nothing for a target out of
    /// show distance (FUN_141914d40) or a point behind the camera; then the factory's damageText and FUN_1419175c0
    /// (@0x1419175c0): recover grades go to the followers, the others to the normals, the own numbers appended
    /// (bAppend = myDamage), the clip hidden until its first placement.
    /// </summary>
    void Spawn(DamageTarget t, long value, int grade, bool casterMe, int gem, bool user, bool mySummon = false, Vector3? hitAt = null)
    {
        if (!WithinShowDistance(t)) return;
        var pos = hitAt ?? t.Point();
        if (camera.IsPositionBehind(pos)) return;       // world -> screen failed: nothing is created
        bool targetMe = t == self;
        bool mine = targetMe || casterMe;
        string target = DamageTextNames.TargetKindName(DamageTextNames.TargetKind(t.Pc), targetMe || user);
        int len = DamageTextNames.ValueChars(value, grade, text, Settings.DamageNumberFormat);
        string kind = DamageTextNames.ValueKind(grade);
        // obj.gem: the id's text, which the factory finds only once the font is loaded (DamageTextCommon[key + gem])
        string gemName = gem != 0 && FontLoaded(gem) ? fonts.Name(gem) : null;
        var look = looks.Get(kind, target, DamageTextNames.GradeName(grade), gemName, mine);
        var o = GameOptions.Current;
        int scaleStep = EffectiveScaleStep();
        SyncScale(scaleStep);
        float baseScale = scaleStep / 100f;
        int form = (o?.BattleOption ?? defaultBattle).OtherDamageForm;
        // diffScale / diffAlpha (uidamagetext.cpp:386-398): skipped in observer mode, for own damage, or for own pet
        var (scale, alpha) = DamageTextNames.OtherDamageStyle(mine, mySummon, observer, form, baseScale, layout.OtherScale, layout.OtherAlpha);
        var bucket = ReadabilityOptions.ClassifyDamageGrade(0, grade, target == DamageTextNames.User);
        var clip = Build(look, text.AsSpan(0, len), DamageLook.IsNumber(kind), "", null, scale, alpha, bucket);
        if (clip == null) return;
        var e = NewEntry(clip, t, pos);
        e.Type = 0; e.Grade = grade; e.Mine = mine;
        var list = DamageNumbers.IsRecover(grade) ? followers : normals;
        if (list.Insert(mine, e, layout.MaxList) is { } old) Drop(old);
    }

    Entry NewEntry(Clip clip, DamageTarget t, Vector3 pos)
    {
        if (entryPool.TryPop(out var e)) e.Reset();
        else e = new Entry();
        e.Clip = clip; e.Gen = clip.Gen; e.Owner = t; e.Pos = pos;
        return e;
    }

    void Free(Entry e)
    {
        e.Clip = null; e.Owner = null;
        entryPool.Push(e);
    }

    /// <summary>
    /// FUN_141912b20 / FUN_141913060: the show test, the anchor (Eff_Body for exp, FUN_141912a80), nothing when the point
    /// is behind the camera, then damageText / itemIcon and FUN_1419175c0 with type 1, grade 1, appended. Returns the
    /// number's clip, or null when none was shown.
    /// </summary>
    Clip Gain(DamageTarget t, int value, int type, string iconPath)
    {
        var b = GameOptions.Current?.BattleOption ?? defaultBattle;
        if (!DamageTextNames.GainShows(type, b.DisplayGetMeso, b.DisplayGetExp) || !WithinShowDistance(t)) return null;
        var pos = type == 0 ? t.Body() : t.Point();
        if (camera.IsPositionBehind(pos)) return null;
        int len = DamageTextNames.GainValueChars(value, type, text);
        string target = DamageTextNames.TargetKindName(DamageTextNames.TargetKind(t.Pc), true);
        string grade = DamageTextNames.GainGradeName(type);
        var look = looks.Get("", target, grade, null, false, type == 2);
        var clip = Build(look, text.AsSpan(0, len), true, grade, iconPath, 1, -1);
        // FUN_1419175c0 (@0x1419175c0) inserts only when the Invoke gave an object: a thrown DamageMovie init (no Exp glyph)
        // returns none, so no DamageInfo takes a list slot or lifts the others
        if (clip == null) return null;
        var e = NewEntry(clip, t, pos);
        e.Type = 1; e.Grade = 1; e.Mine = t == self;
        if (normals.Insert(true, e, layout.MaxList) is { } old) Drop(old);
        return clip;
    }

    /// <summary>IsWithinShowDistance (@0x1419141a0, uidamagetext.cpp:715-731): always true for PCBase in observer mode;
    /// otherwise the target's distance to the local player (GameObject m_unk_bc) is at most DamageDistance.</summary>
    bool WithinShowDistance(DamageTarget t) =>
        player != null && !t.Gone && (observer || t == self ||
            DamageTextNames.WithinShowDistance(false, false, t.Root.GlobalPosition.DistanceTo(player.GlobalPosition), layout.ShowDistance));

    /// <summary>DamageTextFactory.damageText: the number (DamageMovie) and the ani with its slots filled.</summary>
    Clip Build(DamageLook look, ReadOnlySpan<char> value, bool isNumber, string grade, string iconPath, float scale, float alpha,
        ReadabilityOptions.DamageGradeBucket gradeBucket = ReadabilityOptions.DamageGradeBucket.None)
    {
        if (look.Glyphs == null) return null;
        bool engine = signs.Engine;
        if (!engine && !Classic()) return null;
        Clip clip;
        if (!engine && keptClips.TryGetValue((look.Ani.Class, look.Container), out var kept) && kept.TryPop(out clip))
            containers[look.Container].MoveChild(clip.Wrap, -1);    // drawn over the older numbers, as a new one added last
        else
        {
            clip = clipPool.TryPop(out var pooled) ? pooled : new Clip();
            clip.Container = -1;
        }
        clip.Look = look; clip.IsNumber = isNumber; clip.GradeName = grade; clip.IconPath = iconPath; clip.GradeBucket = gradeBucket; clip.Scale = scale; clip.Alpha = alpha;
        if (clip.Value.Length < value.Length) clip.Value = new char[value.Length];
        value.CopyTo(clip.Value);
        clip.ValueLen = value.Length;
        clip.Gone = false; clip.Frame = 0; clip.Age = 0;
        clip.Shown = false; clip.At = Vector2.Zero; clip.Size = 1;
        if (!Assemble(clip)) { Discard(clip); return null; }
        clips.Add(clip);
        return clip;
    }

    /// <summary>The clip's nodes from what Build kept: the number and the ani with its slots filled. False (nothing left in the clip) when one is missing.</summary>
    bool Assemble(Clip clip)
    {
        var look = clip.Look;
        if (signs.Engine)
        {
            if ((clip.Sign ??= signs.Take(look.Ani.Class, look.Container)) == null) return false;    // perf-ok: the signs' own pool, not LINQ
            if (!Paint(clip)) { signs.Give(clip.Sign); clip.Sign = null; return false; }
            clip.Epoch = epoch;
            clip.Remove = look.Ani.Remove;
            clip.Sign.Show(0);
            return true;
        }
        if (!Classic()) return false;
        var value = new ReadOnlySpan<char>(clip.Value, 0, clip.ValueLen);
        bool isNumber = clip.IsNumber;
        string grade = clip.GradeName, iconPath = clip.IconPath;
        float scale = clip.Scale, alpha = clip.Alpha;
        // a gem font's arrays come from its movie (DamageTextCommon[key + gem]); the ani and the extra effect from this one
        UiMovie glyphs = movie;
        if (look.Font != null && !fontMovies.TryGetValue(look.Font, out glyphs)) return false;
        var number = Number(look, glyphs, value, isNumber, grade, iconPath, out float h);     // the DamageMovie, made before the ani
        if (number == null) return false;
        var set = clip.Set ?? TakeAni(look.Ani.Class);    // a kept clip has its ani
        if (set == null) { FreeNum(number, epoch); return false; }
        clip.Epoch = epoch;
        clip.Set = set; clip.Ani = set.Ani; clip.Remove = look.Ani.Remove;
        clip.Number = number;
        if (set.Dummy1 != null)
        {
            // DamageMovie.copyFrom: the same glyphs at the same places
            if (Number(look, glyphs, value, isNumber, grade, null, out _) is { } copy)
            {
                copy.Node.Modulate = alpha >= 0 ? new Color(1, 1, 1, alpha) : Colors.White;
                Fill(set.Dummy1, copy.Node);
                clip.Copy = copy;
            }
        }
        if (set.Cridmy != null)
        {
            // getCriticalTxt: DamageTextCommon[MonsterCriticalTxt + gem] (loadDamageFont's dmg_mc_monstercri_<id>, in
            // commondamagefont) when the gem's class resolves, else the plain MonsterCriticalTxt (initImageText's
            // dmg_mc_monstercri, also commondamagefont); duplicateMovieClip makes the second of the same class
            UiMovie cm = null;
            string ct = look.FontCritText;
            MovieClipNode crit = ct != null ? Resolve(glyphs, ct, out cm) : null;
            if (crit == null) { ct = look.CritText; crit = ct != null ? Resolve(movie, ct, out cm) : null; }
            if (crit == null) { Strip(clip); return false; }
            set.Cridmy.AddChild(crit);
            clip.Parts.Add(new Part(cm, ct, crit));
            clip.Loop1 = crit;
            if (set.Cridmy1 != null && Take(cm, ct) is { } crit2)
            {
                set.Cridmy1.AddChild(crit2);
                clip.Parts.Add(new Part(cm, ct, crit2));
                clip.Loop2 = crit2;
            }
        }
        if (set.ExSlot != null)
        {
            if (look.ExEffect != null && set.ExNode != null && Resolve(movie, look.ExEffect, out var em) is { } ex)
            {
                set.ExNode.AddChild(ex);
                clip.Parts.Add(new Part(em, look.ExEffect, ex));
                clip.Loop3 = ex;
                set.ExSlot.Hidden = false;
            }
            else set.ExSlot.Hidden = true;
        }
        if (set.MesoSlot != null)
        {
            set.MesoSlot.Override = null;
            if (set.Mesoeff != null && number.Parts.Count > 0 && number.Node.GetChildCount() > 0 && number.Node.GetChild(0) is Node2D first)
            {
                // damageText: mesoeff.x = (m_dmg.x + child 0's x) x 0.8, y = m_dmg.y + child 0's y
                var me = set.Mesoeff;
                set.MesoSlot.Override = new Transform2D(me.Rotation, me.Scale, me.Skew,
                    new Vector2((number.Node.Position.X + first.Position.X) * 0.8f, number.Node.Position.Y + first.Position.Y));
            }
        }
        if (set.Dummy != null) Fill(set.Dummy, number.Node);
        var a = set.Ani;
        a.Position = new Vector2(0, -h / 2);
        a.Scale = new Vector2(scale, scale);
        a.Modulate = alpha >= 0 ? new Color(1, 1, 1, alpha) : Colors.White;
        var wrap = clip.Wrap;
        if (a.GetParent() != wrap) wrap.AddChild(a);
        if (clip.Container < 0)          // a rebuilt clip keeps its place and its shown state
        {
            wrap.Visible = false;        // hidden until its first placement
            containers[look.Container].AddChild(wrap);
            clip.Container = look.Container;
        }
        ApplyGradeMaterial(clip);
        a.GotoFrame(0);
        return true;
    }

    bool Paint(Clip c) => signs.Paint(c.Sign, c.Look, new ReadOnlySpan<char>(c.Value, 0, c.ValueLen), c.IsNumber, c.GradeName, c.IconPath,
        c.Alpha, GradeMaterial(c.GradeBucket));

    /// <summary>A slot's placeholder (child 0) hidden and the number added.</summary>
    static void Fill(MovieClipNode slot, Node2D number)
    {
        if (slot.Children.Count > 0) slot.Children[0].Hidden = true;
        slot.GotoFrame(0);
        slot.AddChild(number);
    }

    /// <summary>A class of a movie at the current scale: one released before, else built. Null for a class not in it.</summary>
    MovieClipNode Take(UiMovie m, string cls)
    {
        if (!nodePool.TryGetValue(m, out var mp)) nodePool[m] = mp = new MoviePool();
        if (mp.Nodes.TryGetValue(cls, out var st) && st.TryPop(out var n))
        {
            n.GotoFrame(0);
            return n;
        }
        if (mp.Missing.Contains(cls)) return null;
        n = m.BuildClass(cls, buildScale);
        if (n == null) mp.Missing.Add(cls);
        else MarkInheritMaterial(n);
        return n;
    }

    /// <summary>
    /// A class by name as getnerateMovieClipFromString finds it (getDefinitionByName over every loaded movie): the movie
    /// <paramref name="first"/> (a gem font's, else uidamagetext), then commondamagefont, then uidamagetext. The data's
    /// three movies share no class name, so the order only saves lookups. <paramref name="from"/> is the movie that has it.
    /// </summary>
    MovieClipNode Resolve(UiMovie first, string cls, out UiMovie from)
    {
        from = first;
        if (Take(first, cls) is { } n) return n;
        if (common != null && common != first && (n = Take(common, cls)) != null) { from = common; return n; }
        if (movie != first && (n = Take(movie, cls)) != null) { from = movie; return n; }
        from = null;
        return null;
    }

    void Give(in Part p, int builtAt)
    {
        var n = p.Node;
        n.GetParent()?.RemoveChild(n);
        if (builtAt != epoch || (p.Movie != movie && p.Movie != common && !fontMovies.ContainsValue(p.Movie))) { n.Free(); return; }
        n.Position = Vector2.Zero;
        SetRootMaterial(n, null);
        if (!nodePool.TryGetValue(p.Movie, out var mp)) nodePool[p.Movie] = mp = new MoviePool();
        if (!mp.Nodes.TryGetValue(p.Class, out var st)) mp.Nodes[p.Class] = st = new Stack<MovieClipNode>();
        st.Push(n);
    }

    AniSet TakeAni(string cls)
    {
        if (aniPool.TryGetValue(cls, out var st) && st.TryPop(out var set)) return set;
        if (movie.BuildClass(cls, buildScale) is not { } a) return null;
        set = new AniSet { Ani = a, Class = cls, Epoch = epoch };
        set.Dummy = a.Direct("dummy")?.Node as MovieClipNode;
        set.Dummy1 = a.Direct("dummy1")?.Node as MovieClipNode;
        set.Cridmy = a.Direct("cridmy")?.Node as MovieClipNode;
        set.Cridmy1 = a.Direct("cridmy1")?.Node as MovieClipNode;
        set.ExSlot = a.Direct("exeff");
        set.ExNode = set.ExSlot?.Node as MovieClipNode;
        set.MesoSlot = a.Direct("mesoeff");
        set.Mesoeff = set.MesoSlot?.Node;
        return set;
    }

    /// <summary>
    /// The clip's nodes back to their pools (or freed when built at an old scale): its numbers, critical texts and extra
    /// effect out of their slots. A clip on the stage with an ani at the current scale is kept there, hidden, with the ani in
    /// its wrapper, for the next number of that ani in that container (<see cref="keptClips"/>); any other has the ani taken
    /// out of its wrapper and the wrapper out of its container. Run once a killed clip leaves the clip list, so a clip is
    /// never released twice.
    /// </summary>
    void Release(Clip c)
    {
        if (c.Sign != null)
        {
            signs.Give(c.Sign);
            c.Sign = null;
            c.Gen++;
            clipPool.Push(c);
            return;
        }
        bool keep = c.Container >= 0 && c.Set != null && c.Set.Epoch == epoch;
        Strip(c, keep);
        c.Hide();
        c.Gen++;
        if (keep)
        {
            var key = (c.Set.Class, c.Container);
            if (!keptClips.TryGetValue(key, out var st)) keptClips[key] = st = new Stack<Clip>();
            st.Push(c);
            return;
        }
        if (c.Container >= 0) { containers[c.Container].RemoveChild(c.Wrap); c.Container = -1; }
        clipPool.Push(c);
    }

    /// <summary>A clip that holds no number back to the plain pool: its nodes to their pools and the wrapper off the stage.</summary>
    void Discard(Clip c)
    {
        Strip(c);
        if (c.Container >= 0) { containers[c.Container].RemoveChild(c.Wrap); c.Container = -1; }
        c.Hide();
        clipPool.Push(c);
    }

    /// <summary>The clip's nodes out of it (Release's first part): back to their pools, or freed when built at an old scale.
    /// With <paramref name="keepAni"/> the ani stays in the wrapper and the clip keeps it.</summary>
    void Strip(Clip c, bool keepAni = false)
    {
        for (int i = 0; i < c.Parts.Count; i++) { SetRootMaterial(c.Parts[i].Node, null); Give(c.Parts[i], c.Epoch); }
        c.Parts.Clear();
        if (c.Number != null) { FreeNum(c.Number, c.Epoch); c.Number = null; }
        if (c.Copy != null) { FreeNum(c.Copy, c.Epoch); c.Copy = null; }
        c.Loop1 = c.Loop2 = c.Loop3 = null;
        if (c.Set != null && !keepAni)
        {
            var set = c.Set;
            if (set.Ani.GetParent() == c.Wrap) c.Wrap.RemoveChild(set.Ani);
            if (set.Epoch != epoch) set.Ani.Free();
            else
            {
                if (!aniPool.TryGetValue(set.Class, out var st)) aniPool[set.Class] = st = new Stack<AniSet>();
                st.Push(set);
            }
            c.Set = null; c.Ani = null;
        }
    }

    void FreeNum(Num n, int builtAt)
    {
        for (int i = 0; i < n.Parts.Count; i++) Give(n.Parts[i], builtAt);
        n.Parts.Clear();
        for (int i = 0; i < n.Suffixes.Count; i++) GiveSuffix(n.Suffixes[i], builtAt);
        n.Suffixes.Clear();
        if (n.Icon != null) { n.Icon.Free(); n.Icon = null; }
        n.Node.GetParent()?.RemoveChild(n.Node);
        n.Node.Modulate = Colors.White;
        SetRootMaterial(n.Node, null);
        numPool.Push(n);
    }

    SuffixGlyph TakeSuffix(int letter, int style)
    {
        int slot = letter * DamageNumberLayout.Styles + style;
        if (suffixPool[slot] is { } st && st.TryPop(out var g)) return g;
        var label = DamageSigns.SuffixLabel(letter, style, buildScale);
        var size = label.GetMinimumSize() / buildScale;
        return new SuffixGlyph { Node = label, Width = size.X, Height = size.Y, Slot = slot };
    }

    void GiveSuffix(SuffixGlyph g, int builtAt)
    {
        var lbl = g.Node;
        lbl.GetParent()?.RemoveChild(lbl);
        if (builtAt != epoch) { lbl.Free(); return; }
        lbl.Position = Vector2.Zero;
        SetRootMaterial(lbl, null);
        (suffixPool[g.Slot] ??= new Stack<SuffixGlyph>()).Push(g);
    }

    /// <summary>DamageMovie.init (<see cref="DamageNumberLayout"/>) as nodes. Null when a glyph it cannot do without is in no loaded movie.</summary>
    Num Number(DamageLook look, UiMovie m, ReadOnlySpan<char> value, bool isNumber, string grade, string iconPath, out float h)
    {
        var num = numPool.TryPop(out var pooled) ? pooled : new Num();
        glyphNodes ??= new GlyphNodes(this);
        (glyphNodes.To, glyphNodes.From) = (num, m);
        bool laid = numberLayout.Lay(look, value, isNumber, grade, iconPath, glyphNodes);
        h = numberLayout.Height;
        if (!laid) { FreeNum(num, epoch); return null; }
        for (int i = 0; i < numberLayout.Count; i++)
        {
            ref readonly var piece = ref numberLayout[i];
            if (piece.Kind == DamagePieceKind.Suffix)
            {
                var label = num.Suffixes[piece.Source].Node;
                label.Position = piece.At;
                num.Node.AddChild(label);
                continue;
            }
            var node = piece.Kind == DamagePieceKind.Icon ? num.Icon : num.Parts[piece.Source].Node;
            node.Position = piece.At;
            num.Node.AddChild(node);
        }
        num.Node.Position = numberLayout.Origin;
        return num;
    }

    readonly DamageNumberLayout numberLayout = new();
    GlyphNodes glyphNodes;

    /// <summary>The glyphs of a number as nodes, given to it as the layout asks for them.</summary>
    sealed class GlyphNodes(DamageText owner) : IDamageGlyphs
    {
        public Num To;
        public UiMovie From;

        public int Glyph(string cls, out Rect2 bounds)
        {
            bounds = default;
            if (cls == null || owner.Resolve(From, cls, out var from) is not { } g) return -1;
            To.Parts.Add(new Part(from, cls, g));
            bounds = g.Bounds;
            return To.Parts.Count - 1;
        }

        public int Suffix(int letter, int style, out Vector2 size)
        {
            var g = owner.TakeSuffix(letter, style);
            To.Suffixes.Add(g);
            size = new Vector2(g.Width, g.Height);
            return To.Suffixes.Count - 1;
        }

        public bool Icon(string path, out Vector2 at, out Rect2 bounds, out float scale)
        {
            (at, bounds, scale) = (default, default, 1);
            if ((To.Icon = owner.ItemIcon(path)) is not { } icon) return false;
            (at, bounds, scale) = (icon.Position, icon.Bounds, icon.Scale.X);
            return true;
        }
    }

    /// <summary>
    /// The ItemMovie's "icon" (dmg_mc_item) taken out of it as gradeText adds it to m_dmg (its place kept), with the item
    /// image (Common.getImgUrl, Resource/Image) under it scaled as onIconLoadComplete does: the icon's scale is its width
    /// before the load over the image's width. Null when the movie has no icon; without the image the icon stays as built.
    /// </summary>
    MovieClipNode ItemIcon(string iconPath)
    {
        if (movie.BuildClass("dmg_mc_item", buildScale) is not { } host) return null;
        host.GotoFrame(0);
        MovieClipNode icon = host.Direct("icon")?.Node as MovieClipNode;
        if (icon != null)
        {
            host.RemoveChild(icon);
            if (IconTexture(assets, iconPath) is { } tex && tex.GetWidth() > 0)
            {
                float k = icon.Bounds.Size.X * icon.Scale.X / tex.GetWidth();
                icon.Scale = new Vector2(k, k);
                icon.AddChild(new Sprite2D { Texture = tex, Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Linear });   // smoothing
            }
        }
        host.Free();
        return icon;
    }

    internal static Texture2D IconTexture(UiAssets assets, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        string entry = path.ToLowerInvariant();
        int at = entry.IndexOf("resource/image/", StringComparison.Ordinal);
        if (at >= 0) entry = entry[(at + "resource/image/".Length)..];
        return assets.ImageFile(entry);
    }

    /// <summary>A number leaves its list: the DamageInfo dtor stops a number not jumped and removes its clip.</summary>
    void Drop(Entry e)
    {
        if (e.RemovesClipOnDrop && e.Live) Kill(e.Clip);
        Free(e);
    }

    /// <summary>The clip removed from the stage: hidden now, its nodes released when it leaves the clip list.</summary>
    static void Kill(Clip c)
    {
        if (c.Gone) return;
        c.Gone = true;
        c.Hide();
    }

    public override void _Process(double delta)
    {
        if (!Drawable) return;
        if (!warm && signs.Read) Warm();
        double real = GameClock.Real(delta);                          // UIDamageText runs on real time (GFx + GetTickCountMs2), not GameTimeClock
        clock += real * 1000;
        camera ??= GetViewport().GetCamera3D();
        if (camera == null) return;
        // the clips play on their own and dispatch RemoveAni at their script frames; the slot clips loop
        double step = real * (signs.Expected ? signs.Fps : movie.Fps);
        int kept = 0;
        for (int i = 0; i < clips.Count; i++)
        {
            var c = clips[i];
            if (!c.Gone)
            {
                int before = (int)c.Frame;
                c.Frame += step;
                int after = Math.Min((int)c.Frame, c.Last);
                for (int f = before + 1; f <= after && !c.Gone; f++) if (Array.IndexOf(c.Remove, f) >= 0) Kill(c);
                if (!c.Gone)
                {
                    c.Age += step;
                    c.Goto(after);
                }
            }
            if (!c.Gone) clips[kept++] = c;
            else Release(c);
        }
        if (kept < clips.Count) clips.RemoveRange(kept, clips.Count - kept);
        // FUN_141916340 before the updates: one queued gain each 200 ms; a target gone drops it without a new wait
        if (queue.Count > 0 && clock >= lastQueueTime + 200)
        {
            var (value, type) = queue.Dequeue();
            if (self != null && !self.Gone) { Gain(self, value, type, null); lastQueueTime = clock; }
        }
        uint now = (uint)clock + 1;     // 0 is DamageInfo's "not started"
        UpdateFollowers(now);
        UpdateNormals(now);
        if (normals.Count == 0 && followers.Count == 0 && targets.Count > 0) PruneTargets();
        if (mesoSums.Count > 0 && clock - mesoSums.LastAt > MesoPickupSum.WindowMs) mesoSums.Clear();     // no sum can grow: let go of the pickers
        else if (mesoSums.Count > 1) mesoSums.PruneExpired(clock);     // others still pick up: let go of the pickers past the window
    }

    /// <summary>The targets whose root is gone leave the map; the others keep their anchors for the next hit.</summary>
    void PruneTargets()
    {
        foreach (var (root, t) in targets) if (t.Gone) goneTargets.Add(root);
        if (goneTargets.Count == 0) return;
        foreach (var r in goneTargets) targets.Remove(r);
        goneTargets.Clear();
    }

    static void Loop(MovieClipNode m, double age)
    {
        if (m != null && m.FrameCount > 1) m.GotoFrame((int)age % m.FrameCount);
    }

    /// <summary>
    /// UpdateNormals (@0x141915990): each entry in list order; one past its 1000 ms (from its first update) leaves the
    /// list. One that may still jump is hidden or placed as <see cref="DamageNormalsPass"/> says (placed only when its
    /// point projects; hiding a shown one sets state 3 and ends its jumping, so it is never shown again); a placed one is
    /// made visible, lifted, jumps ("_next", state 1, no longer moved), shifted by the camera pitch and scaled by its distance.
    /// </summary>
    void UpdateNormals(uint now)
    {
        if (normals.Count == 0) { normals.ClearCounters(); return; }
        var o = GameOptions.Current;
        int scaleStep = EffectiveScaleStep();
        SyncScale(scaleStep);
        var pass = new DamageNormalsPass(layout, scaleStep, (o?.BattleOption ?? defaultBattle).OtherDamageForm,
            Settings.DamageNumberSpread, normals.NextPass());
        for (var node = normals.First; node != null;)
        {
            var next = node.Next;
            var e = node.Value;
            e.Tick(now);
            if (e.Expired) { normals.Remove(node); normals.Decrement(e.Owner, 1, e.Mine); Drop(e); node = next; continue; }
            if (e.CanJump)
            {
                bool hide = pass.Hidden(e, normals);
                e.Begin(now);
                if (!hide)
                {
                    if (!camera.IsPositionBehind(e.Pos))     // world -> screen
                    {
                        var stage = camera.UnprojectPosition(e.Pos);
                        var (lift, jump) = pass.Place(e, normals);
                        stage.X += pass.SpreadX(e) * u;
                        stage.Y -= lift * u;
                        if (jump) Jump(e);
                        stage.Y += PitchShift(e.Pos) * u;
                        if (e.Live) Show(e.Clip, stage, DistanceScale(e.Pos));
                    }
                }
                else if (e.State == 0)
                {
                    e.State = 3;
                    if (e.Live) e.Clip.Hide();
                    e.CanJump = false;
                }
            }
            node = next;
        }
    }

    /// <summary>
    /// UpdateOwnerFollowers (@0x1419153d0): every frame for as long as the entry lives (it does not stop at the jump), at
    /// the owner's Eff_Damage point now. The entry leaves the list when its owner is gone, or out of show distance (the
    /// clip stopped and hidden first); while the point does not project the clip is hidden. It jumps once, over 100 ms
    /// old in state 0, when the owner has a newer number; scaled by FUN_141914c40 (1 for the own PC).
    /// </summary>
    void UpdateFollowers(uint now)
    {
        if (followers.Count == 0) { followers.ClearCounters(); return; }
        for (var node = followers.First; node != null;)
        {
            var next = node.Next;
            var e = node.Value;
            e.Tick(now);
            bool remove = e.Expired;
            if (!remove)
            {
                var t = e.Target;
                if (t.Gone) remove = true;
                else
                {
                    e.Begin(now);
                    if (!WithinShowDistance(t))
                    {
                        if (e.Live) e.Clip.Hide();
                        remove = true;
                    }
                    else
                    {
                        var p = t.Point();
                        if (camera.IsPositionBehind(p)) { if (e.Live) e.Clip.Hide(); }
                        else
                        {
                            var stage = camera.UnprojectPosition(p);
                            if (followers.TryCounter(e.Owner, e.Mine, out var c) && c.Index - e.Index > 0 && e.MayJump) Jump(e);
                            stage.Y += PitchShift(p) * u;            // GetHeightOffset; + PCBase::m_f178 = OffsetPcDamagenumber, 0
                            if (e.Live) Show(e.Clip, stage, t == self ? 1 : DistanceScale(t.Root.GlobalPosition));
                        }
                    }
                }
            }
            if (remove) { followers.Remove(node); followers.Decrement(e.Owner, 1, e.Mine); Drop(e); }
            node = next;
        }
    }

    void Show(Clip c, Vector2 stage, float scale)
    {
        if (c.Gone) return;
        c.At = UiScale.StagePoint(stage, u);
        c.Size = scale * u;
        c.Place();
    }

    /// <summary>gotoAndPlay("_next") on the ani (a no-op on an ani without that label: the clip plays on), state 1, no more jumping.</summary>
    void Jump(Entry e)
    {
        if (e.Live && e.Clip.Next is >= 0 and var next) e.Clip.Frame = next;
        e.State = 1;
        e.CanJump = false;
    }

    /// <summary>FUN_141914a90: 1 unless the point is farther from the camera than the player is.</summary>
    float DistanceScale(Vector3 p)
    {
        if (player == null) return 1;
        var at = player.GlobalPosition;
        if (at == p) return 1;
        var eye = camera.GlobalPosition;
        if (eye.DistanceTo(p) <= eye.DistanceTo(at)) return 1;
        return 0.5f + 0.5f * Mathf.Clamp((layout.ShowDistance - p.DistanceTo(at)) / layout.ShowDistance, 0, 1);
    }

    /// <summary>FUN_1412762d0, as for the name tags (<see cref="PlayerNameTag.PitchShift"/>).</summary>
    float PitchShift(Vector3 anchor) => PlayerNameTag.PitchShift(field, anchor);
}
