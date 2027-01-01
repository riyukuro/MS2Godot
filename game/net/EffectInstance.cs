using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using NMatrix = System.Numerics.Matrix4x4;

namespace Ms2Godot.Net;

/// <summary>The effect shader's parameter names, allocated once: a string literal passed to SetShaderParameter makes a new finalizable StringName on every call.</summary>
static class FxParam
{
    public static readonly StringName HasTex = "has_tex", HeightFog = "height_fog", NoFog = "no_fog", Tex = "tex", HasGlow = "has_glow", GlowTex = "glow_tex", GlowScale = "glow_scale", Tint = "tint",
        Frames = "frames", Alpha = "alpha", BaseR0 = "base_r0", BaseR1 = "base_r1", GlowR0 = "glow_r0", GlowR1 = "glow_r1",
        BaseUv2 = "base_uv2", GlowUv2 = "glow_uv2", BaseClamp = "base_clamp", GlowClamp = "glow_clamp", BaseFilter = "base_filter", GlowFilter = "glow_filter", DetailFilter = "detail_filter",
        HasDetail = "has_detail", DetailOpacity = "detail_opacity", DetailTex = "detail_tex", DetailR0 = "detail_r0", DetailR1 = "detail_r1", DetailUv2 = "detail_uv2", DetailClamp = "detail_clamp",
        Ambient = "mat_ambient", MatDiffuse = "mat_diffuse", LightForm = "light_form", LitNormals = "lit_normals", FresnelBoost = "fresnel_boost", FresnelExponent = "fresnel_exponent", ColorBoost = "color_boost", SkinBand = "skin_band", CycleLit = "cycle_lit", VcEmi = "vc_emi", VcDif = "vc_dif", VcAmb = "vc_amb", VcOpacity = "vc_opacity", MorphW = "morph_w",
        AlphaBoost = "alpha_boost", NormalTex = "normal_tex", NormalR0 = "normal_r0", NormalR1 = "normal_r1", GlossTex = "gloss_tex",
        HoEmi = "ho_emi", HoSpec = "ho_spec", HoPower = "ho_power", AlphaTest = "alpha_test", AlphaRef = "alpha_ref",
        HasDark = "has_dark", DarkTex = "dark_tex", DarkR0 = "dark_r0", DarkR1 = "dark_r1", DarkUv2 = "dark_uv2", DarkClamp = "dark_clamp", DarkFilter = "dark_filter",
        HasDecal = "has_decal", DecalTex = "decal_tex", DecalR0 = "decal_r0", DecalR1 = "decal_r1", DecalUv2 = "decal_uv2", DecalClamp = "decal_clamp", DecalFilter = "decal_filter",
        CbDanger = "cb_danger", CopyRows = "copy_rows", CopyFace = "copy_face", OpacityGroup = "fx_opacity_group",
        SpecularOn = "specular_on", MatSpecular = "mat_specular", SpecPower = "spec_power", HasNormal = "has_normal", NormalClamp = "normal_clamp", NormalFilter = "normal_filter",
        HasGloss = "has_gloss", GlossR0 = "gloss_r0", GlossR1 = "gloss_r1", GlossClamp = "gloss_clamp", GlossFilter = "gloss_filter", HasHair = "has_hair", HairTex = "hair_tex",
        HasEnv = "has_env", EnvTex = "env_tex", EnvU = "env_u", EnvV = "env_v", HasCtrl = "has_ctrl", CtrlTex = "ctrl_tex", Glass = "glass", SoftDepth = "soft_depth",
        TexFlip = "tex_flip", GlowFlip = "glow_flip", DetailFlip = "detail_flip", TexAt = "tex_at", GlowAt = "glow_at", DetailAt = "detail_at";
    public static readonly StringName[] DyeColor = { "color0", "color1", "color2" };
}

/// <summary>
/// A playing effect NIF: its node tree with the transform controllers, its static meshes with the alpha, uv-scroll and flipbook controllers, and its
/// particle systems simulated on the CPU (emitters, gravity, drag and bomb forces, size / color keys over the particle's age, grow and shrink ramps)
/// and drawn as camera-facing or aligned quads (AlignedQuad) in one MultiMesh per system, or for a mesh-particle system as a clone of its master
/// particle per particle, turned and scaled by the mesh-align kernel (MeshAlign, DrawClones). All of it lives in MS2 file space (Z up) under one
/// rotated node. A mesh's morph controller moves its vertices (EffectMorph). The planar and spherical colliders bounce or kill the particles
/// (ParticleColliders). Not simulated: the other forces, spawners (death spawns), emitter-radius / color controllers.
/// </summary>
public sealed partial class EffectInstance : Node3D
{
    sealed class MeshState
    {
        public EffectMesh Def; public MeshInstance3D Node; public ShaderMaterial Mat;
        public ShaderMaterial Glow;                              // its glow-mask twin's material (GlowTwin), or null; per-frame parameters go to both
        public ShaderMaterial Caster;                            // its shadow twin's own material (CasterOf), or null
        public MeshInstance3D Shadow;                            // its shadow twin (CastShadows), or null
        public bool AlphaCast, CastHeld;                         // a blended mesh's twin casts by the material's alpha now (CastByAlpha), and it is held back
        public bool Flip;                                        // it draws in the flip form (FlipForm)
        public FlipState[] Flips; public Texture2D Base; public bool Add;   // the flipbooks on drawn maps (SetupFlips), or null
        public bool NotFinite;                                   // hidden for a non-finite world transform (Place)
        public bool Shown;                                       // the effect shows it (Show)
        public bool ClearAtZero, Drawn;                          // it shows nothing at alpha 0 (ClearsAtZero); Node.Visible as last set (Draw)
        public string BaseKey; public TexMap BaseMap, GlowMap, DetailMap, NormalMap, DarkMap, DecalMap, GlossMap;   // the base map's ModelMesh.Maps key ("base" or "shader0") and the drawn maps
        // working storage of one mesh's step, one for all of them: written whole before each use, and effects are built and stepped
        // on the main thread. The transforms the uv controllers write, their matrix rows, and EffectMesh.Shade's output (Lit the emissive)
        public static readonly TexTransform BaseT = new(), GlowT = new(), DetailT = new(), NormalT = new(), DarkT = new(), DecalT = new(), GlossT = new();
        public static readonly float[] Rows = new float[6];
        public static readonly double[] Lit = new double[3], Dif = new double[3], Amb = new double[3];
        public HoTechnique Ho;                                    // drawn through that _HO technique (EffectMesh.Ho: HoCode), else the standard shader
        public bool HasSkinFrame; public Transform3D SkinFrame;   // a skinned mesh's frame below its node (EffectMesh.SkinFrame)
        // a skinned mesh whose bones move (FollowBones): the skeleton it is drawn on, one bone per skin bind, and which of
        // those bones' nodes animate or face the camera (set again every frame; the others once)
        public Skeleton3D Skel; public bool[] SkinDyn;
        // the skeleton frame and bone worlds last set (PlaceBones sets only what changed), and whether every bone is posed
        // again at the next placement (set while hidden, when nothing is posed)
        public Transform3D LastFrame; public Transform3D[] BoneLast; public bool Repose;
        public bool Static, Placed;                               // no node from it to the root animates or faces the camera: placed once
        // a leader's mesh (SetupCopy): how it gets its place, the billboard above it (-1), its rows, their skin's binds and whether
        // they wait to be written, a still one's place, and its glow twin's node
        public CopyForm Copy; public int Board = -1; public Vector4[] CopyRows; public Transform3D[] CopyBinds; public bool CopyDirty;
        public Transform3D CopyAt = Transform3D.Identity; public MeshInstance3D Twin;
        public EffectMorph Morph; public int MorphTargets;        // the drawn morph and its offset targets (CUSTOM0-3), 0 for none
        public Vector4 LastW;                                     // the morph weights last set (morph_w)
        // the client's alpha key (KeyOf): Keyed for a blended, sorted mesh with a bound, keyed on its bones' spheres
        // (EffectMesh.BoundNodes) with Bones; the bound last given for a skin drawn whole, in the mesh's own space
        public bool Keyed, Bones; public Vector3 GivenC; public float GivenR = float.NaN;
#if MS2_TESTHOOKS
        public Transform3D BoundFrame;                            // where the last placement has the bound (KeyedDraws)
#endif
        // the last value set on each per-frame shader parameter: a parameter is set again only when its value changes. A mesh
        // that is not drawn sets none (Idle): the time and form of its controllers now (At, AtStarted, HoScale), and which of
        // its values wait for the step that draws it again (CatchUpValues)
        public float At, HoScale = 1f; public bool AtStarted, Behind, AlphaBehind, HoBehind;
        public bool Shared;                                       // a clone that draws through the material of all clones (SharedMat)
        // a clone of an animated master mesh (EachOwn): its values are its instance's (Put), its material the one of its
        // flipbook frame (UseFrame); the renderer's instances of its node and of its glow twin's (Twin)
        public CloneShare Each; public Rid At3D, TwinAt3D;
        public SameDraw Same;                                     // an ordinary mesh whose material every copy of the effect draws through (EffectInstance.Same.cs)
        public Vector4 LastTint = Vector4.One; public Vector3 LastAmb, LastDif = Vector3.One, LastSpec; public float LastAlpha = 1f;   // the shader's defaults until set (Start)
        public double[] Spec;                                     // a lit surface's specular colour (Specular), or null for none
        // base r0 r1, glow r0 r1, detail r0 r1, normal r0 r1, dark r0 r1, decal r0 r1, gloss r0 r1 (the shader defaults); LastRows is
        // that one read-only list until a row is set (SetRow)
        static readonly Vector3[] DefaultRows = { new(1, 0, 0), new(0, 1, 0), new(1, 0, 0), new(0, 1, 0), new(1, 0, 0), new(0, 1, 0), new(1, 0, 0), new(0, 1, 0),
            new(1, 0, 0), new(0, 1, 0), new(1, 0, 0), new(0, 1, 0), new(1, 0, 0), new(0, 1, 0) };
        public Vector3[] LastRows = DefaultRows;
        public Vector3 SetRow(int k, Vector3 v)
        {
            if (v == LastRows[k]) return v;
            if (LastRows == DefaultRows) LastRows = (Vector3[])DefaultRows.Clone();
            return LastRows[k] = v;
        }

        /// <summary>Another mesh in this state: its own last values and flipbook frames.</summary>
        public MeshState Another()
        {
            var c = (MeshState)MemberwiseClone();
            if (LastRows != DefaultRows) c.LastRows = (Vector3[])LastRows.Clone();
            if (Flips != null) { c.Flips = new FlipState[Flips.Length]; for (int i = 0; i < Flips.Length; i++) c.Flips[i] = Flips[i].Another(); }
            return c;
        }
    }

    /// <summary>What the clones of one animated master mesh share (<see cref="EachOwn"/>): the state at time 0 a new clone
    /// starts from, and a material (with its glow twin's) for each combination of flipbook frames shown so far, 0 the file's
    /// textures. The values that differ between clones are not in the materials but in the clones' instances (<see cref="Put"/>).</summary>
    sealed class CloneShare
    {
        public EffectInstance Fx; public MeshState Start;
        public readonly Dictionary<int, (ShaderMaterial Mat, ShaderMaterial Glow)> Frames = new();
    }

    /// <summary>One flipbook controller on one drawn map: its frames (shared by a master's clones), the shader parameter of
    /// that map, whether the glow-mask twin draws the map too (base, glow, detail), and the frame last set (At: its
    /// place in T from 1, 0 the file's texture; UseFrame). With an array of its frames (EffectInstance.Flips.cs) the layer of
    /// each frame, the parameter that takes the layer and the layer last set, in place of the textures.</summary>
    sealed class FlipState { public FlipFrames Frames; public ModelBuilder From; public int[] Layers; public StringName AtParam; public int Layer = -1; public FlipAnim Def; public Texture2D[] T; public Variant[] V; public StringName Param; public bool Twin; public Texture2D Last; public int At; public FlipState Another() => (FlipState)MemberwiseClone(); }

    sealed class PSys
    {
        public ParticleSystemDef Def; public MultiMeshInstance3D Node; public MultiMesh MM; public ShaderMaterial Mat;
        public Vector3[] Pos, Vel; public float[] Age, Life, Size, Rot, RotSpeed, Variance; public int Count; public AlignedQuad.TexAnim Tex;
        public double[] Accum;
        public int Cap, LastCount;                                // the MultiMesh's instance count (live particles fit) and last frame's live count
        public ShimmerWatch Watch;                                // a shimmer system's (ShimmerPass.Watch), on the culling box
        public float OutsideShown;                                // a shimmer system's shimmer_outside (WithShimmer)
        public Aabb Box; public bool HasBox;                      // the MultiMesh's CustomAabb: every quad drawn so far, grown only (Step)
        public float[] CopyBuf;                                   // the quads once per copy (DrawCopies), when the effect draws at copies
        public MeshState Shading;                                 // the system's material (ParticleSystemDef.Material) and its shader parameters
        public ParticleColliders.Collider[] Colliders; public int[] Tried; // the active colliders on this step (Step), and the kernel's scratch
        // a mesh-particle system (ParticleSystemDef.MeshParticles; no MultiMesh, no Shading): each live particle's clone, kept
        // in its slot (Swap) and reused by the next particle there (the client's per-generation pool, InitializeParticle);
        // per particle its rotation axis (null without "Has Rotation Axes"); per generation each master node's parent slot
        // in MasterNodes, each master mesh's node slot, and the material its clones share when nothing animates it
        public Clone[] Clones; public System.Numerics.Vector3[] RotAxis;
        public int[][] ParentSlot, MeshSlot; public ShaderMaterial[][] SharedMat, SharedGlow;
        public CloneShare[][] Each;                               // per master mesh what the clones of an animated one share, null for the others
        public bool ClonesOk;                                     // the kernel that ran is ported (SetupClones)
        public bool Refused, Shown = true;                        // the quads' generator refuses the system; Node.Visible as last set
        public double LastScaled = double.NegativeInfinity;      // the reset controller's last scaled time (ParticleSystemDef.ResetCtl)
        // a local-space system whose node moves in the file (a keyframed or billboard node on the way to the root): its
        // particles are carried with the node (Carry), from the node's place in this effect's space at the last step
        public bool FollowNode, HaveSys; public Transform3D LastSys;
        // the client's alpha key (KeyOf): Keyed for a blended, sorted quad system; its world bound in this effect's space
        // (QuadBound; HasKey once one is made)
        public bool Keyed, HasKey; public Vector3 KeyC; public float KeyR;
        // the bound last given to the engine (NativeSort), in this effect's space
        public Vector3 GivenC; public float GivenR = float.NaN;
        // drawn at copies (SetCopies): the copies' culling box, the MultiMesh's CustomAabb (DrawCopies); the key's bound, the
        // merged sphere of the system's bound at every copy (HasCopyKey once one is made, in this effect's space)
#if MS2_TESTHOOKS
        public Basis KeyAxes = Basis.Identity;
#endif
        public Aabb CopyBox; public bool HasCopyBox, HasCopyKey; public Vector3 CopyKeyC; public float CopyKeyR;
        // sequence-driven KFM actor particle overrides (EffectInstance.Sequence.cs): allocated once on BindSequence, null for regular effects
        public KfParticleEmit[] SeqEmits;
        public KfForceActive[] SeqForces;
        public bool[] SeqForceState;
        public Func<double, double>[][] SeqEmitFloats;
        public List<KfTextureTransform> SeqSystemUv;
    }

    /// <summary>One particle's clone of a master particle (NiPSMeshParticleSystem::InitializeParticle,
    /// NiPSMeshParticleSystem.cpp:229-300): its meshes, its nodes' world transforms this frame (MasterNodes order), and the
    /// first and third columns of the rotation last set (PostUpdate reads the particle's current rotation, :408-424).</summary>
    sealed class Clone
    {
        public int Gen; public MeshState[] Meshes; public Transform3D[] World;
        public System.Numerics.Vector3 Prev0, Prev2; public bool Shown;
        /// <summary>The wrappers this clone made and owns (its nodes, and the materials it shares with no other clone), apart
        /// from the effect's own (Own): a clone replaced by one of another generation (StartClone) releases them then, not at
        /// the effect's end. Null for none.</summary>
        public List<GodotObject> Owned;
    }

    readonly EffectScene scene; readonly ModelBuilder mb;
    readonly Node3D z = new() { Name = ZName, Transform = new Transform3D(new Basis(Vector3.Right, -Mathf.Pi / 2), Vector3.Zero) };
    readonly List<MeshState> meshes = new(); readonly List<PSys> systems = new();
    readonly Transform3D[] world; readonly bool[] done;
    // each node's file transform in Godot form, with its orthonormal basis and X scale (the animated pose's rest parts)
    readonly Transform3D[] rest; readonly Basis[] restBasis; readonly float[] restScale;
    // (the scene's, read only: Still)
    int[] dynNodes;                      // the nodes whose world transform changes over time (an animated, billboard, or actor-skeleton node on the way to the root)
    // each node's hidden state on this frame (Hidden) and whether it is worked out yet; visDyn: a node has a vis track, so
    // the states are worked out again each frame (else once)
    readonly bool[] hidden, hidDone; readonly bool visDyn;
    // the effect level of detail (EffectLod): the nodes the Eff_LOD walk culled (null for an effect without the walk or a scene
    // with no tagged node), the step it last ran at, and whether it runs again when the step changes (a zero duration)
    readonly bool[] lodCulled; bool lodRecheck; int lodLevel;
    readonly bool needCam;               // a billboard node or a particle system reads the camera
    readonly bool needAxes;              // a system has NiPSAlignedQuadGenerator quads, or is a world-space mesh-particle system
    readonly bool anyWorld;              // a system with particles is a world-space one (KeepWorld)
    Transform3D lastZg; bool haveZg;     // z's world transform at the last step in the tree (KeepWorld)
    readonly bool useLighting;           // the part's <attachInfo useLighting> (the constructor's)
    readonly bool cycleLit;              // lit by the day and night cycle's hour, as the field (the constructor's; LightDecl)
    readonly bool danger;                // enemy danger marker (RegionSkills / enemy cast effect, OwnerKind 5/6): colour-blind remapped when ms2_cb_mode != 0
    /// <summary>Whether this effect is marked as an enemy danger marker (OwnerKind 5/6) for colour-blind remapping.</summary>
    public bool IsDanger => danger;
    bool regrouping;
    EffectOpacityGroup opacityGroup;   // party / other-player opacity group (ms2_fx_opacity); Full for own, bosses, NPCs, scenery
    /// <summary>The opacity group driving this effect's shader parameter <c>fx_opacity_group</c>.</summary>
    public EffectOpacityGroup OpacityGroup => opacityGroup;
    /// <summary>Updates <c>fx_opacity_group</c> in place on every existing shader material (meshes, glow twins, particles,
    /// and mesh-particle clones) with zero material duplication and zero allocations (e.g. on mid-fight party join/leave).</summary>
    public void SetOpacityGroup(EffectOpacityGroup group)
    {
        if (opacityGroup == group && !regrouping) return;
        opacityGroup = group;
        regrouping = true;   // until all of it is in the group: when a material cannot be made, the next call goes through it again
        int v = (int)group;
        for (int i = 0; i < meshes.Count; i++)
        {
            var ms = meshes[i];
            if (ms.Same != null) { Reshare(ms); continue; }
            ms.Mat?.SetShaderParameter(FxParam.OpacityGroup, v);
            ms.Glow?.SetShaderParameter(FxParam.OpacityGroup, v);
        }
        for (int i = 0; i < systems.Count; i++)
        {
            var ps = systems[i];
            ps.Mat?.SetShaderParameter(FxParam.OpacityGroup, v);
            if (ps.SharedMat != null)
                for (int g = 0; g < ps.SharedMat.Length; g++)
                {
                    var sm = ps.SharedMat[g];
                    if (sm != null)
                        for (int j = 0; j < sm.Length; j++) sm[j]?.SetShaderParameter(FxParam.OpacityGroup, v);
                    var sg = ps.SharedGlow?[g];
                    if (sg != null)
                        for (int j = 0; j < sg.Length; j++) sg[j]?.SetShaderParameter(FxParam.OpacityGroup, v);
                }
            if (ps.Each != null)
                foreach (var row in ps.Each)
                    foreach (var e in row)
                        if (e != null)
                            foreach (var (_, (em, eg)) in e.Frames) { em.SetShaderParameter(FxParam.OpacityGroup, v); eg?.SetShaderParameter(FxParam.OpacityGroup, v); }
            if (ps.Clones != null)
                for (int c = 0; c < ps.Clones.Length; c++)
                {
                    var cl = ps.Clones[c];
                    if (cl?.Meshes == null) continue;
                    for (int j = 0; j < cl.Meshes.Length; j++)
                    {
                        var cm = cl.Meshes[j];
                        if (cm.Each != null) continue;
                        cm.Mat?.SetShaderParameter(FxParam.OpacityGroup, v);
                        cm.Glow?.SetShaderParameter(FxParam.OpacityGroup, v);
                    }
                }
        }
        regrouping = false;
    }
    /// <summary>Distinct ShaderMaterials currently owned by this effect's meshes and particle systems (for material-count verification).</summary>
    public int MaterialCount
    {
        get
        {
            var seen = new HashSet<ShaderMaterial>();
            foreach (var ms in meshes) { if (ms.Mat != null) seen.Add(ms.Mat); if (ms.Glow != null) seen.Add(ms.Glow); }
            foreach (var ps in systems)
            {
                if (ps.Mat != null) seen.Add(ps.Mat);
                if (ps.SharedMat != null) foreach (var row in ps.SharedMat) if (row != null) foreach (var m in row) if (m != null) seen.Add(m);
                if (ps.SharedGlow != null) foreach (var row in ps.SharedGlow) if (row != null) foreach (var m in row) if (m != null) seen.Add(m);
                if (ps.Each != null) foreach (var row in ps.Each) foreach (var e in row) if (e != null) foreach (var (_, (em, eg)) in e.Frames) { seen.Add(em); if (eg != null) seen.Add(eg); }
            }
            return seen.Count;
        }
    }
    Vector3 worldX = new(1, 0, 0), worldZ = new(0, 0, 1);
    Basis lastAxesBasis; bool haveAxes;
    bool glows;                          // a mesh of it was given a glow twin (GlowTwin)
    bool inTree, shown = true;           // shown: z's Visible as last set (a new node is visible)
    readonly Random rng;
    float emitUntil, life;
    float t;
    NifEffectFade fade;
    public bool Finished { get; private set; }
    /// <summary>CNifEffectParam::m_bNotForceStop (nifeffectparam.cpp:374): kept on CEffectService::FUN_1411a6060
    /// when not looping (CNifEffect::vfunc_5, :888-893).</summary>
    public bool NotForceStop;
    /// <summary>CNifEffectParam::m_bOffFadeOut (nifeffectparam.cpp:377): CNifEffect::vfunc_6 (:899-902) ignores fade-out.</summary>
    public bool OffFadeOut;
    /// <summary>CEffect::m_b2c (loop attribute): a looping part returns 0 from vfunc_11 so it still stops on vfunc_5.</summary>
    public bool LoopPart;
    /// <summary>CNifEffectParam::m_nAttachType == 1 (Node / attachToNode): vfunc_11 moves it under the world effect root.</summary>
    public bool AttachNode;
    /// <summary>Whether <see cref="StartFadeOut"/> is actively ramping alpha down.</summary>
    public bool IsFading => fade.Active;
    /// <summary>Current fade alpha multiplier in [0, 1] (1 when not fading).</summary>
    public float FadeScale => fade.Scale;

    float externalAlpha = 1f;

    /// <summary>SetNodeAlpha (@0x14098b3e0, alphaanimation.cpp:478-545) on a node holding this effect, the one node factor
    /// (0..1) its callers hand down: CTailEffectObject::SetAlpha (taileffectobject.cpp:372-386, :224), CRandomTargetEffect::
    /// Create (randomtargeteffect.cpp:175) and a scene-graph fade over an object's attached effects (world/TriggerFade). Each
    /// mesh of the effect's graph whose material has no NiAlphaController (HasAlphaControllerProperty, :414-424) takes its
    /// material alpha (or the _HO block's ho_emi.w) times the factor, at once and on every frame after (the effect shaders
    /// all blend, so no blending change is needed); a factor of 1 or more restores it. A particle system is flagged 0x400
    /// (FUN_14098dfc0, :392-395) and skipped, and a mesh-particle system's clones live in its m_spParticleContainer
    /// (NiPSMeshParticleSystem.cpp:129), not under the node, so the walk reaches neither. A hidden (AppCulled) mesh takes the
    /// factor too: the client skips it unless forced, but its callers set the factor again on every blink or fade frame and
    /// force the restore, so a mesh shown mid-fade draws the same either way. The factor multiplies the effect's fade-out
    /// (<see cref="StartFadeOut"/>); a restart (<see cref="Restart"/>, a new CNifEffect) drops it.</summary>
    public float ExternalAlpha
    {
        get => externalAlpha;
        set
        {
            float a = Math.Clamp(value, 0f, 1f);
            if (a == externalAlpha) return;
            externalAlpha = a;
            FadeCasters(a < 1f);
            foreach (var ms in meshes) if (ms.Def.Alpha == null) PartAlpha(ms);
        }
    }

    /// <summary>A graph mesh's material alpha at the current time with the fade and the node factor.</summary>
    void PartAlpha(MeshState ms)
    {
        float scale = fade.Scale * externalAlpha;
        if (ms.Ho != null)
        {
            if (Idle(ms)) { ms.At = t; ms.HoScale = scale; ms.HoBehind = true; }
            else HoShade(ms, t, false, true, scale);
            return;
        }
        float a = (float)ms.Def.Opacity(t, false) * scale;
        SetAlpha(ms, a);
    }

    /// <summary>CNifEffect::vfunc_6 (@0x14154af40, nifeffectparam.cpp:899-918): fades every material's alpha to 0 over
    /// <paramref name="seconds"/>, then ends the effect. Ignored when <see cref="OffFadeOut"/> is set.</summary>
    public void StartFadeOut(float seconds)
    {
        if (Finished || OffFadeOut) return;
        fade.Start(seconds, false);
        if (fade.Duration <= 1e-6f)
        {
            Finished = true;
            if (Release != null) Release(this); else QueueFree();
        }
    }
    public int ParticlesEmitted;
    /// <summary>The effect xml's startDelay: set, a positive one is the wait before it starts; a negative one starts it at once
    /// that far into its timeline (<see cref="EffectPart.NifStart"/>), so it ends as the client's at start + duration. Read,
    /// the wait left.</summary>
    public float Delay
    {
        get => waitLeft;
        set { (waitLeft, float skip) = EffectPart.NifStart(value); if (skip > 0) t = skip; }
    }
    float waitLeft;
    /// <summary>A bipedLoop part's period (<see cref="EffectPart.LoopPeriod"/>), 0 for none: CNifEffect::vfunc_9 (@0x14154a7e0,
    /// nifeffectparam.cpp:831-843) takes the elapsed time back by the duration and starts every controller again there
    /// (FUN_141851f90 @0x141851f90), the emitters' among them. The live particles age on, and a system with a
    /// NiPSResetOnLoopCtlr empties, as its time goes back (<see cref="Advance"/>).</summary>
    public float LoopPeriod;
    /// <summary>The part's own time: what its controllers and particles have run, from 0 (or from the skip of a negative
    /// <see cref="Delay"/>).</summary>
    public float Clock => t;
    /// <summary>Whether its nodes are shown as last set (hidden while it waits out a start delay or is off view).</summary>
    public bool Drawn => shown;
    /// <summary>When above 0, the simulation is skipped while the effect is hidden or a sphere of this radius (world units)
    /// around it is out of its camera's view: an item's idle effect, a part the client does not make out of view
    /// (CNifEffect::vfunc_3, nifeffectparam.cpp:763-772). The clock runs on meanwhile (a timed part still ends on time), and
    /// the particle systems start again from rest when it comes back into view, as the part the client makes then.</summary>
    public float OffViewRadius;
    /// <summary>What drives a field effect shows it (world/FieldEffects.Show); it is out of its range (FieldEffects.Clip).</summary>
    internal bool OwnShown = true, OutOfRange;
    /// <summary>A trigger stopped its entity's animations (world/TriggerFade.Target.Stopped): shown, it is drawn and not run.</summary>
    internal bool Stopped;

    /// <summary>For the checks: its meshes, particle systems and live particles.</summary>
    internal int MeshCount => meshes.Count;
    internal int SystemCount => systems.Count;
    internal int LiveParticles { get { int n = 0; foreach (var ps in systems) n += ps.Count; return n; } }

    /// <summary>The step and the longest time <see cref="CatchUp"/> runs the particle systems for.</summary>
    const float CatchUpStep = 1f / 15, CatchUpMost = 2f;

    /// <summary>
    /// The effect was not run for <paramref name="missed"/> seconds and is shown again: its clock takes them whole, as an
    /// APP_TIME controller does, and its particle systems run the last of them, a particle's lifespan, so they are as full as if
    /// they had run on (the client's emitters give the particles of the gap their ages, NiPSEmitter.cpp:134-143).
    /// </summary>
    internal void CatchUp(double missed)
    {
        if (Finished || !(missed > 0)) return;
        if (waitLeft > 0)
        {
            // the wait for its start runs on too
            double wait = waitLeft;
            waitLeft = (float)Math.Max(0, wait - missed);
            if ((missed -= wait) <= 0) return;
        }
        float run = 0;
        foreach (var ps in systems)
            foreach (var e in ps.Def.Emitters) run = Math.Max(run, (float)(e.Lifespan + e.LifespanVar / 2));
        run = Math.Min(run, CatchUpMost);
        if (run < missed)
        {
            t += (float)(missed - run);
            foreach (var ps in systems) ps.Count = 0;
        }
        else run = (float)missed;
        int steps = (int)Math.Ceiling(run / CatchUpStep);
        for (int i = 0; i < steps && !Finished; i++) Advance(run / steps);
    }

    bool offView;
    Viewport viewport;
    /// <summary>Placement in file space (Z up): translate, rotate, scale from the effect xml.</summary>
    public Transform3D FileSpace
    {
        set { var zt = ZUpT * value; z.Transform = zLocal = zt; rootAt = zt.Origin; }
    }
    static readonly Transform3D ZUpT = new(new Basis(Vector3.Right, -Mathf.Pi / 2), Vector3.Zero), YUpT = ZUpT.AffineInverse();
    Transform3D zLocal = ZUpT;           // z's placement in this node as FileSpace set it (the root's local transform)

    /// <summary>
    /// The root's movement (EffectNode::m_spMovement): the part's &lt;lerp type="bird"&gt; (CNifEffect::vfunc_3,
    /// nifeffectparam.cpp:693-702 sets it on the root of every nif part), null for none. Each step
    /// (EffectNode::UpdateWorldData @0x1411a3720, effectservice.cpp:967-970) the root's world transform, parent times local,
    /// goes through <see cref="BirdMovement.Update"/> and its result is the root's world: the root trails its node and turns
    /// toward its flight. Its scale stays the first world's (UpdateMovement keeps m_kTransform's scale). The step then runs
    /// after the hosts that move (<see cref="OnGroundPriority"/>). Set <see cref="Ms2.Formats.World.BirdMovement.For"/> of the
    /// part; null for a part without it.
    /// </summary>
    public Ms2.Formats.World.BirdMovement Bird
    {
        get => bird;
        set
        {
            bird = value; bird?.Reset();
            if (value == null) z.Transform = zLocal;
            ProcessPriority = onGround || bird != null ? OnGroundPriority : 0;
        }
    }
    Ms2.Formats.World.BirdMovement bird;
    Basis birdScale = Basis.Identity;    // the first world basis with its rotation taken out (kept as UpdateMovement keeps the scale)

    /// <summary>The bird's step (<see cref="Bird"/>): the root's world from this node's world and its local placement, moved,
    /// and set as z's world. In client space: Godot's world is ZUp times the client's (EffectObjectNode.Step).</summary>
    void Follow(float dt)
    {
        var w = YUpT * GlobalTransform * zLocal;
        var q = w.Basis.GetRotationQuaternion();
        bool first = !bird.Started;
        bird.Update(dt, new System.Numerics.Vector3(w.Origin.X, w.Origin.Y, w.Origin.Z), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
        if (first) birdScale = new Basis(q).Inverse() * w.Basis;
        var p = bird.Translate; var r = bird.Rotate;
        z.GlobalTransform = ZUpT * new Transform3D(new Basis(new Quaternion(r.X, r.Y, r.Z, r.W)) * birdScale, new Vector3(p.X, p.Y, p.Z));
    }
    Vector3 rootAt;                      // the effect root's point in this node's frame (z's origin), kept for the onGround snap

    /// <summary>
    /// CEffectNode::SetOnGround (effectservice.cpp:1008), which CNifEffect sets from the part's onGround
    /// (nifeffectparam.cpp:715), and its use in CEffectNode::UpdateWorldData (@0x1411a3720, effectservice.cpp:941-988): each
    /// frame, after the parent's transform and the root's movement, the root's world translate is cast 60 straight down and
    /// set to the hit plus the lift (<see cref="EffectGround.OnGround"/>); rotation and scale are kept, and a miss keeps the
    /// unsnapped translate. Here every step of the effect (<see cref="Tick"/>) snaps the root from <paramref name="place"/>,
    /// the placement in its parent the caller would set without the snap, so a root on a moving node (a bone, an actor's
    /// node or dummy, a weapon) or one whose ground changes follows the ground. The step runs after the hosts that copy
    /// their parent's world (SeparateNode3D, EffectDummyNode3D at 1000). Set it after <see cref="FileSpace"/>; the
    /// transform is assigned only when the snapped placement changes.
    /// </summary>
    /// <summary>Whether this instance snaps to the ground each frame (<see cref="SetOnGround"/>).</summary>
    public bool IsOnGround => onGround;

    public void SetOnGround(bool on, Transform3D place)
    {
        onGround = on; groundPlace = place; groundSet = false;
        ProcessPriority = on || bird != null ? OnGroundPriority : 0;
    }

    /// <summary><see cref="SetOnGround"/> on, and the snap at the start (for the view test and the first frame) under
    /// <paramref name="host"/>, the parent it joins next. Set <see cref="FileSpace"/> first.</summary>
    public void PlaceOnGround(Transform3D place, Node3D host)
    {
        SetOnGround(true, place);
        Transform = groundLast = EffectGround.OnGround(place, host, rootAt); groundSet = true;
    }

    /// <summary>After the hosts that follow their parent's world (priority 1000).</summary>
    public const int OnGroundPriority = 1001;
    bool onGround, groundSet;
    Transform3D groundPlace, groundLast;
    Node3D groundHost;                   // the parent, taken on entering the tree

    /// <summary>Whether the root is snapped each step (<see cref="SetOnGround"/>).</summary>
    public bool OnGround => onGround;

    /// <summary>
    /// Moves the effect under <paramref name="parent"/> with its world placement kept, as CNifEffect::vfunc_11 takes an attach
    /// type 1 part off its node (@0x14154b1b0, nifeffectparam.cpp:946-967): a new node at the node's world transform holds
    /// the root, whose local placement and onGround stay. An onGround root's unsnapped placement (<see cref="SetOnGround"/>)
    /// goes into the new parent's frame too, so its snap goes on from the same world place, not from the old node's offset.
    /// </summary>
    public void MoveUnder(Node3D parent)
    {
        var toNew = parent.GlobalTransform.AffineInverse();
        if (onGround && GetParent() is Node3D old) { groundPlace = toNew * old.GlobalTransform * groundPlace; groundSet = false; }
        var world = GlobalTransform;
        GetParent()?.RemoveChild(this);
        Transform = toNew * world;   // set before it enters the tree again, so its _EnterTree reads the world basis it keeps
        parent.AddChild(this);
    }

    void SnapToGround()
    {
        if (groundHost is not { } host) return;
        var t = EffectGround.OnGround(groundPlace, host, rootAt);
        if (groundSet && t == groundLast) return;
        groundLast = t; groundSet = true;
        Transform = t;
    }

    static readonly ShaderStore partShaders = new();
    static readonly ShaderStore meshShaders = new();
    // An effect mesh's built ArrayMesh, one per EffectMesh (the scenes are cached per file): every instance of the effect
    // draws the same vertices with its own material (MaterialOverride), and nothing here changes a built mesh, so a
    // footstep or cast effect replayed by each player shares it instead of building the arrays (and a surface material) again.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EffectMesh, ArrayMesh> builtMeshes = new();
    /// <summary>The line meshes built (ModelBuilder.BuildLineMesh), one per line list mesh of a loaded scene.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelMesh, ArrayMesh> builtLines = new();
    // the same with their bone indices and weights, for the skinned meshes drawn on their bones (FollowBones)
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EffectMesh, ArrayMesh> builtSkinMeshes = new();
    // each flipbook's frames and their Variants (SetupFlips): the effects of one builder share them, as they share its
    // textures, and the last one to go lets go of them (FlipFrames.Users): the cache drops a texture nothing draws. A builder
    // that drops what a screen no longer uses (ModelBuilder.Keeps) has none here: its effects make their own
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelBuilder, System.Runtime.CompilerServices.ConditionalWeakTable<FlipAnim, FlipFrames>> builtFlips = new();
    List<(FlipAnim Def, FlipFrames Frames)> usedFlips;   // those this effect draws with, each counted once

    sealed class FlipFrames
    {
        public Texture2D[] T; public Variant[] V;
        ModelBuilder.FlipBook book; bool asked;
        /// <summary>The effects that draw with them.</summary>
        public int Users;

        /// <summary>An effect that drew with them goes; after the last one nothing is held, and the next one asks again.</summary>
        public void Leave()
        {
            if (--Users > 0) return;
            if (V != null) for (int k = 0; k < V.Length; k++) V[k].Dispose();
            T = null; V = null; book = null; asked = false;
        }

        /// <summary>All frames in one array, null when they cannot be.</summary>
        public ModelBuilder.FlipBook Book(ModelBuilder mb, FlipAnim f)
        {
            if (!asked) { asked = true; book = mb.EffectFlips(f.Sources); }
            return book;
        }

        /// <summary>The frames as textures of their own (<see cref="T"/>, <see cref="V"/>), made at the first call. The builder is
        /// lent, not kept: the scene, which outlives a field, would keep that field's builder and its textures.</summary>
        public void Load(ModelBuilder mb, FlipAnim f)
        {
            if (T != null) return;
            var src = f.Sources;
            T = new Texture2D[src.Length]; V = new Variant[src.Length];
            for (int k = 0; k < src.Length; k++)
                if (src[k] != null && (T[k] = mb.Texture(src[k])) != null) V[k] = Variant.From(T[k]);
        }
    }

    FlipFrames FramesOf(FlipAnim f)
    {
        usedFlips ??= new();
        foreach (var (def, used) in usedFlips) if (def == f) return used;
        var fl = mb.Keeps ? new FlipFrames() : builtFlips.GetOrCreateValue(mb).GetValue(f, static _ => new FlipFrames());
        fl.Users++;
        usedFlips.Add((f, fl));
        return fl;
    }
    // Textures and colours are taken raw (no source_color): the colour buffer holds gamma values (field_lit.gdshader).
    static readonly string MeshCode = @"shader_type spatial;
render_mode unshaded, MESHSTATE, BLEND;
uniform sampler2D tex : repeat_enable, filter_linear_mipmap;
uniform bool has_tex = true;
uniform sampler2D glow_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_glow = false;
uniform float glow_scale = 1.0;
uniform sampler2D detail_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_detail = false;
uniform bool detail_opacity = false;
uniform vec3 detail_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 detail_r1 = vec3(0.0, 1.0, 0.0);
uniform bool detail_uv2 = false;
uniform int detail_clamp = 0;
uniform sampler2D dark_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_dark = false;
uniform vec3 dark_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 dark_r1 = vec3(0.0, 1.0, 0.0);
uniform bool dark_uv2 = false;
uniform int dark_clamp = 0;
uniform int dark_filter = 1;
uniform sampler2D decal_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_decal = false;
uniform vec3 decal_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 decal_r1 = vec3(0.0, 1.0, 0.0);
uniform bool decal_uv2 = false;
uniform int decal_clamp = 0;
uniform int decal_filter = 1;
uniform vec3 mat_ambient = vec3(0.0);
global uniform vec3 ms2_ambient;       // the scene's ambient light colour * dimmer (Field.cs)
uniform vec3 base_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 base_r1 = vec3(0.0, 1.0, 0.0);
uniform vec3 glow_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 glow_r1 = vec3(0.0, 1.0, 0.0);
uniform bool base_uv2 = false;
uniform bool glow_uv2 = false;
uniform int base_clamp = 0;
uniform int glow_clamp = 0;
uniform int base_filter = 1;
uniform int glow_filter = 1;
uniform int detail_filter = 1;
uniform float alpha = 1.0;
uniform vec4 tint = vec4(1.0);
// the terms the vertex colour (COLOR) stands in for: EffectMesh.VertexColors
uniform bool vc_emi = false;
uniform bool vc_dif = false;
uniform bool vc_amb = false;
uniform bool vc_opacity = false;
uniform bool alpha_boost = false;
FOGDECL
LIGHTDECL
MORPHDECL
#ifdef FX_SURFACE
varying vec3 surf_normal;
varying vec3 surf_tangent;
varying vec3 surf_binormal;
varying vec3 light_spec;
void vertex() {
    MORPHVERT FOGVERT
    surf_normal = lit_normals ? mat3(MODEL_MATRIX) * NORMAL : vec3(0.0);
    surf_tangent = mat3(MODEL_MATRIX) * TANGENT; surf_binormal = mat3(MODEL_MATRIX) * BINORMAL;
    vec3 la = vec3(0.0), ld = vec3(0.0), ls = vec3(0.0);
#if !defined(FX_LIT_PIXEL) && !defined(FX_LIT_CHARACTER)
    light_vert(fog_world, lit_normals ? normalize(surf_normal) : vec3(0.0), INV_VIEW_MATRIX[3].xyz, CAMERA_VISIBLE_LAYERS, la, ld, ls);
#endif
    light_amb = la; light_dif = ld; light_spec = ls;
}
#else
void vertex() { MORPHVERT FOGVERT vec3 la, ld, ls; light_vert(fog_world, lit_normals ? normalize(mat3(MODEL_MATRIX) * NORMAL) : vec3(0.0), INV_VIEW_MATRIX[3].xyz, CAMERA_VISIBLE_LAYERS, la, ld, ls); light_amb = la; light_dif = ld; }
#endif
MAPDECL
void fragment() {
    vec4 t = has_tex ? map_tex(tex, map_uv(base_uv2 ? UV2 : UV, base_r0, base_r1), base_clamp, base_filter) : vec4(1.0);
    // A pixel whose opacity is 0 leaves what is behind it as it is under a blend by the opacity with no depth write, or
    // where the alpha test drops it (the mark's condition, MeshFormCode), so it ends at the first map that makes it so instead of
    // reading the other maps: most of a pillar's or a ring's pixels are such.
    float own = tint.a * (vc_opacity ? COLOR.a : alpha);
    if (CLEARED && block_clear(t.a * own)) discard;
    // The texture colour is built as the client's pixel shader builds it (NiStandardMaterial::HandlePreLightTextureApplication,
    // NiStandardMaterial.cpp:5469-5560, which MS2StandardMaterial::GeneratePixelShadeTree calls, ms2standardmaterial.cpp:333):
    // the dark map's colour first (HandleDarkMap, :4592-4600, an rgb sample with nothing before it), which the base map's
    // colour multiplies (HandleBaseMap, :4501-4527, APPLY_MULTIPLY; the opacity is the base map's alpha alone), then the
    // detail map, then each decal map lerps the colour to its own by its alpha (HandleDecalMap, :4959-4967, APPLY_LERP;
    // InsertTexture, :4730-4734)
    if (has_dark) t.rgb *= map_tex(dark_tex, map_uv(dark_uv2 ? UV2 : UV, dark_r0, dark_r1), dark_clamp, dark_filter).rgb;
    // the detail map multiplies the base colour by twice its colour, and under an MS2StandardMaterial the opacity by its
    // alpha (detail_opacity: EffectMesh.DetailOpacity; MS2StandardMaterial::HandleDetailMap, ms2standardmaterial.cpp:681-694,
    // its opacity at :342-343); the default NiStandardMaterial takes the colour only (NiStandardMaterial.cpp:4765-4774)
    if (has_detail) {
        vec4 d = map_tex(detail_tex, map_uv(detail_uv2 ? UV2 : UV, detail_r0, detail_r1), detail_clamp, detail_filter);
        t.rgb *= d.rgb * 2.0;
        if (detail_opacity) t.a *= d.a;
        if (CLEARED && block_clear(t.a * own)) discard;
    }
    if (has_decal) {
        vec4 dc = map_tex(decal_tex, map_uv(decal_uv2 ? UV2 : UV, decal_r0, decal_r1), decal_clamp, decal_filter);
        t.rgb = mix(t.rgb, dc.rgb, dc.a);
    }
    // the texture colour times the diffuse coefficient: emissive (tint) + ambient * the ambient accumulator + diffuse * the
    // diffuse accumulator, the lights' per vertex, or per pixel under a character material or with a normal map (the forms
    // FX_LIT_CHARACTER and FX_LIT_PIXEL, SurfaceForm) (LightDecl; EffectMesh.Shade, LightForm)
    // The coefficient is not saturated (EffectMesh.Shade), and the shader passes the colour on as it is
    // (HandleMS2FinalPixelOutputs @0x14274fd00, ms2standardmaterial.cpp:758-792; CompositeFinalRGBColor and CompositeFinalRGBAColor,
    // NiStandardMaterialNodeLibrary.cpp:3057-3106); the target saturates it (SceneTargetOut below).
    // The vertex colour takes the place of the terms EffectMesh.VertexColors names (Shade leaves those out of tint and
    // mat_ambient), and its alpha that of the material alpha (NiStandardMaterial::HandleInitialSpecAmbDiffEmissiveColor, NiStandardMaterial.cpp:4377-4450).
#ifdef FX_SURFACE
    // The rest of the surface as character_lit.gdshader draws it for a model (the client's shader is the same one): the dye
    // of the colour control map (HandleCustomMaps, ms2standardmaterial.cpp:667-676, types 1-3), the normal map in the mesh's
    // tangent frame, the specular times the gloss map (NiStandardMaterial.cpp:3779-3788), the hair's tangent map, and the
    // spherical environment map (HandleMS2PostLightTextureApplication, ms2standardmaterial.cpp:1502-1540).
    if (has_ctrl) {
        vec4 c = texture(ctrl_tex, UV);
        t.rgb = mix(t.rgb, color0 * c.r + color1 * c.g + color2 * (1.0 - c.r), c.a);
    }
    vec3 eye = INV_VIEW_MATRIX[3].xyz, n = lit_normals ? normalize(surf_normal) : vec3(0.0), ht = vec3(0.0);
    vec3 l_amb = light_amb, l_dif = light_dif, spec = light_spec;
    if (has_normal || has_hair) {
        vec3 tg = normalize(surf_tangent), bn = normalize(surf_binormal);
        if (has_normal) {
            vec3 m = map_tex(normal_tex, map_uv(UV, normal_r0, normal_r1), normal_clamp, normal_filter).rgb * 2.0 - 1.0;
            n = normalize(tg * m.x + bn * m.y + n * m.z);
        }
        if (has_hair) {
            vec2 d = texture(hair_tex, UV).rg * 2.0 - 1.0;
            ht = normalize(tg * d.x + bn * d.y);
        }
    }
#if defined(FX_LIT_CHARACTER)
    light_char(fog_world, n, eye, -INV_VIEW_MATRIX[2].xyz, ht, CAMERA_VISIBLE_LAYERS, l_amb, l_dif, spec);
#elif defined(FX_LIT_PIXEL)
    light_vert(fog_world, n, eye, CAMERA_VISIBLE_LAYERS, l_amb, l_dif, spec);
#endif
    vec3 gloss = has_gloss ? clamp(map_tex(gloss_tex, map_uv(UV, gloss_r0, gloss_r1), gloss_clamp, gloss_filter).rgb, 0.0, 1.0) : vec3(1.0);
    spec *= mat_specular * gloss;
    if (has_env) {
        vec3 r = normalize(reflect(-normalize(eye - fog_world), n));
        vec2 euv = vec2(0.5 * dot(normalize(mat3(MODEL_MATRIX) * env_u), r) + 0.5, -0.5 * dot(normalize(mat3(MODEL_MATRIX) * env_v), r) + 0.5);
        spec += clamp(texture(env_tex, euv).rgb, 0.0, 1.0) * gloss * env_tint(CAMERA_VISIBLE_LAYERS);
    }
#else
    vec3 l_amb = light_amb, l_dif = light_dif;
#endif
    vec3 coef = tint.rgb + mat_ambient * l_amb + mat_diffuse * l_dif;
    if (vc_emi) coef += COLOR.rgb;
    if (vc_dif) coef += COLOR.rgb * l_dif;
    if (vc_amb) coef += COLOR.rgb * l_amb;
#ifdef FX_SURFACE
    // ColorBoost scales the whole composite before the texture (HandleColorBoost, ms2standardmaterial.cpp:652; as character_lit)
    coef *= color_boost;
#endif
    vec3 col = t.rgb * coef;
    // a glow map adds its colour whatever the material colour is, times its weight (glow_scale: EffectMesh.GlowScale)
    if (has_glow) col += map_tex(glow_tex, map_uv(glow_uv2 ? UV2 : UV, glow_r0, glow_r1), glow_clamp, glow_filter).rgb * glow_scale;
#ifdef FX_SURFACE
    col += spec;
#endif
    if (cb_danger && ms2_cb_mode != 0) col = ms2_cb_remap(col, ms2_cb_mode);
    // The opacity: an opacity above 1 (the 02020120 crystals' material alpha 1.2, their ring's controller peak 1.5) only
    // counts through MS2AlphaBoostMaterial; the target saturates the opacity the blend takes
    float a = max(t.a * own, 0.0);
#ifdef FX_SURFACE
    // MS2GlassMaterial's highlights raise its opacity before the alpha test (CalculateDiffuseOnlyAlpha @0x14275c3e0,
    // ms2materialnodelibrary.cpp:1457-1524; ms2glassmaterial.cpp:48-82)
    if (glass) a = clamp(a + (spec.r + spec.g + spec.b) / 3.0, 0.0, 1.0);
#endif
    // MS2AlphaBoostMaterial (alpha_boost: EffectMesh.AlphaBoost) multiplies the fogged colour by an opacity above 1
    // (ms2standardmaterial.cpp:774-790; the node, ms2materialnodelibrary.cpp:839-846): the depth fog's colour as well
    float k = alpha_boost && a > 1.0 ? a : 1.0;
    // SceneTargetOut: the client draws the scene into an 8-bit target, CreateRenderTargetSurface (@0x1416a3cd0,
    // postprocessingservice.cpp:1519-1556) hard-codes D3DFMT_A8R8G8B8 for it (CreateOffscreenTarget @0x1416a3bb0; FUN_1416ac3b0,
    // :2056, binds it in LinkEffects); a float format only holds the post steps' copy of it (CopyTargetToTexture @0x1416abb30).
    // So the colour, after the depth fog, and the opacity the blend takes are saturated: a colour above 1 at a low opacity
    // lifts what is behind it evenly instead of tinting it with its hue. The 8-bit target also saturates each blend's
    // result: the transparent pass blends in an 8-bit target (project setting rendering/transparency/saturate_each_blend,
    // engine patch 0037), so an additive stack above 1 under a later mix layer keeps the client's colour (alpha_render
    // fx_stack_saturated).
    FOG = vec4(0.0);
    ALBEDO = clamp(mix(ms2_fog_apply(col, CAMERA_VISIBLE_LAYERS) * k, ms2_fog_color * k, fog_share), 0.0, 1.0);
    ALPHA = clamp(a, 0.0, 1.0);
}";
    static readonly string PartCode = @"shader_type spatial;
render_mode unshaded, PARTCULL, depth_draw_never, BLEND;
uniform sampler2D tex : repeat_enable, filter_linear_mipmap;
uniform bool has_tex = true;
uniform vec2 frames = vec2(1.0, 1.0);
uniform vec3 base_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 base_r1 = vec3(0.0, 1.0, 0.0);
uniform int base_clamp = 0;
uniform int base_filter = 1;
uniform sampler2D detail_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_detail = false;
uniform bool detail_opacity = false;
uniform vec3 detail_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 detail_r1 = vec3(0.0, 1.0, 0.0);
uniform int detail_clamp = 0;
uniform int detail_filter = 1;
uniform sampler2D glow_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_glow = false;
uniform float glow_scale = 1.0;
uniform vec3 glow_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 glow_r1 = vec3(0.0, 1.0, 0.0);
uniform int glow_clamp = 0;
uniform int glow_filter = 1;
uniform sampler2D dark_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_dark = false;
uniform vec3 dark_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 dark_r1 = vec3(0.0, 1.0, 0.0);
uniform int dark_clamp = 0;
uniform int dark_filter = 1;
uniform sampler2D decal_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_decal = false;
uniform vec3 decal_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 decal_r1 = vec3(0.0, 1.0, 0.0);
uniform int decal_clamp = 0;
uniform int decal_filter = 1;
uniform vec3 mat_ambient = vec3(0.0);
global uniform vec3 ms2_ambient;
uniform float alpha = 1.0;
uniform vec4 tint = vec4(1.0);
uniform bool vc_emi = false;
uniform bool vc_dif = false;
uniform bool vc_amb = false;
uniform bool vc_opacity = false;
uniform bool alpha_boost = false;
varying vec2 cell;
FOGDECL
LIGHTDECL
// the quad's normal is its x axis cross its y axis (AlignedQuad.Quad: the aligned normal; a facing quad's camera right
// cross up, the facing generator's normal, NiPSFacingQuadGenerator.cpp:340-341)
// FX_PIXEL: a character material's light per pixel, as the mesh shader's. FX_SOFT: SoftParticlesMaterial's fade in front of
// the scene behind the quad, 1 - its share where the scene is nearer than soft_depth behind (SoftParticlesMaterial,
// ms2materialnodelibrary's GetParticleOpacity: saturate((scene view depth - the particle's) / ParticleDepth), times the
// opacity, softparticlesmaterial.cpp:241-275); nothing drawn behind (the far plane) leaves the quad whole.
#ifdef FX_PIXEL
varying flat vec3 quad_normal;
void vertex() { cell = INSTANCE_CUSTOM.xy; FOGVERT quad_normal = normalize(cross(MODEL_MATRIX[0].xyz, MODEL_MATRIX[1].xyz)); }
#else
void vertex() {
    cell = INSTANCE_CUSTOM.xy; FOGVERT
    vec3 la, ld, ls;
    light_vert(fog_world, normalize(cross(MODEL_MATRIX[0].xyz, MODEL_MATRIX[1].xyz)), INV_VIEW_MATRIX[3].xyz, CAMERA_VISIBLE_LAYERS, la, ld, ls);
    light_amb = la; light_dif = ld;
}
#endif
#ifdef FX_SOFT
uniform sampler2D scene_depth : hint_depth_texture, filter_nearest, repeat_disable;
uniform float soft_depth = 400.0;
float soft_share(vec2 screen, float view_z, mat4 inv_proj) {
    float d = texture(scene_depth, screen).r;
    if (d <= 0.0) return 1.0;
    vec4 v = inv_proj * vec4(screen * 2.0 - 1.0, d, 1.0);
    return clamp((view_z - v.z / v.w) / soft_depth, 0.0, 1.0);
}
#endif
MAPDECL
void fragment() {
    // the quad's texture coordinate (the flipbook cell's), then each map's own transform, clamp and filter modes as
    // the mesh shader's (MapDecl); the detail map multiplies the colour by twice its colour, and under an MS2StandardMaterial the
    // opacity by its alpha (detail_opacity: ParticleSystemDef.DetailOpacity; MS2StandardMaterial::HandleDetailMap,
    // ms2standardmaterial.cpp:681-694, :342-343; NiStandardMaterial::HandleDetailMap, NiStandardMaterial.cpp:4765-4774,
    // takes the colour only)
    vec2 uv = UV / frames + cell;
    vec4 t = has_tex ? map_tex(tex, map_uv(uv, base_r0, base_r1), base_clamp, base_filter) : vec4(1.0);
    // a pixel of no opacity ends early, as the mesh shader's
    float own = tint.a * (vc_opacity ? COLOR.a : alpha);
    if (CLEARED && block_clear(t.a * own)) discard;
    // the dark map's colour times the base map's, then the detail, then the decal by its alpha, as the mesh shader's (MeshCode)
    if (has_dark) t.rgb *= map_tex(dark_tex, map_uv(uv, dark_r0, dark_r1), dark_clamp, dark_filter).rgb;
    if (has_detail) {
        vec4 d = map_tex(detail_tex, map_uv(uv, detail_r0, detail_r1), detail_clamp, detail_filter);
        t.rgb *= d.rgb * 2.0;
        if (detail_opacity) t.a *= d.a;
        if (CLEARED && block_clear(t.a * own)) discard;
    }
    if (has_decal) {
        vec4 dc = map_tex(decal_tex, map_uv(uv, decal_r0, decal_r1), decal_clamp, decal_filter);
        t.rgb = mix(t.rgb, dc.rgb, dc.a);
    }
    // the mesh shader's colour terms (MeshCode, EffectMesh.Shade): the particle's key colour is its vertex colour
    // (ParticleSystemDef.Material), so the material gives the terms the vertex colour mode leaves (AMB_DIFF: the emissive).
    // The quads have normals (NiPSAlignedQuadGenerator.cpp:181-195, NiPSFacingQuadGenerator.cpp:152-164), so the
    // directional light reaches them (LightDecl)
#ifdef FX_PIXEL
    vec3 l_amb, l_dif, l_spec;
    light_char(fog_world, normalize(quad_normal), INV_VIEW_MATRIX[3].xyz, -INV_VIEW_MATRIX[2].xyz, vec3(0.0), CAMERA_VISIBLE_LAYERS, l_amb, l_dif, l_spec);
#else
    vec3 l_amb = light_amb, l_dif = light_dif;
#endif
    vec3 coef = tint.rgb + mat_ambient * l_amb + mat_diffuse * l_dif;
    if (vc_emi) coef += COLOR.rgb;
    if (vc_dif) coef += COLOR.rgb * l_dif;
    if (vc_amb) coef += COLOR.rgb * l_amb;
    // the quads draw through a standard material (ParticleSystemDef.DetailOpacity), whose colour and opacity go out as they
    // are (CompositeFinalRGBAColor, NiStandardMaterialNodeLibrary.cpp:3057-3106) and the target saturates (SceneTargetOut)
    coef *= color_boost;     // 1 but for a character material: HandleColorBoost, as the mesh shader's
    vec3 col = t.rgb * coef;
    // the glow map adds its colour after the lighting (NiStandardMaterial::HandlePostLightTextureApplication,
    // NiStandardMaterial.cpp:5617-5700, HandleGlowMap :4816-4824), as the mesh shader's
    if (has_glow) col += map_tex(glow_tex, map_uv(uv, glow_r0, glow_r1), glow_clamp, glow_filter).rgb * glow_scale;
    if (cb_danger && ms2_cb_mode != 0) col = ms2_cb_remap(col, ms2_cb_mode);
    float a = max(t.a * own, 0.0);
#ifdef FX_SOFT
    a *= soft_share(SCREEN_UV, VERTEX.z, INV_PROJECTION_MATRIX);
#endif
    float k = alpha_boost && a > 1.0 ? a : 1.0;     // MS2AlphaBoostMaterial, as the mesh shader's
    // the 8-bit target saturates the fogged colour and the opacity (SceneTargetOut, in the mesh shader)
    FOG = vec4(0.0);
    ALBEDO = clamp(mix(ms2_fog_apply(col, CAMERA_VISIBLE_LAYERS) * k, ms2_fog_color * k, fog_share), 0.0, 1.0);
    ALPHA = clamp(a, 0.0, 1.0);
}";
    // A block naming an _HO technique (HoTechnique, which gives the formulas and the sampler modes) draws through that
    // effect pass, for a mesh and for a particle system's quads alike: DISSOLVE, GLOW, WRAP (the base map wraps), VC (c0
    // times the vertex colour, COLOR: a particle's key colour), GLOWVC (c1 times it) and PARTICLE (the quad's flipbook cell,
    // as PartCode's) are the technique's defines. ho_emi is c0 (MATERIALEMISSIVE: the emissive and the material alpha),
    // ho_spec c1's colour (MATERIALSPECULAR), ho_power the distortion (MATERIALPOWER, the glossiness). The pass reads only
    // texcoord 0, whatever uv set the map names. There is no lighting (UsesNiLightState 0) and no height fog: the pass
    // writes its colour and the fixed-function depth fog of the render state applies (NiDX9RenderState::UpdateRenderState,
    // NiDX9RenderState.cpp:434-447). The render state also gives the blend and the alpha test (ApplyAlpha, :449-476):
    // WRITE_ALPHA writes ALPHA (blending off draws the pass opaque), and alpha_test is the NiAlphaProperty test function
    // (TEST_ALWAYS 0 .. TEST_NEVER 7, NiAlphaProperty.h:47-57; -1 off) against alpha_ref, its threshold / 255.
    // A map the block lacks reads the texture the effect lends it (EffectMesh.Lent: the one the effect's other blocks of
    // that file carry), else (0, 0, 0, 1), a NULL texture's value (hint_default_black).
    // The NiAlphaProperty alpha test (NiDX9RenderState::ApplyAlpha, NiDX9RenderState.cpp:450-475: ALPHATESTENABLE,
    // ALPHAFUNC, ALPHAREF from the same property as the blend): alpha_test is the function (TEST_ALWAYS 0 .. TEST_NEVER 7,
    // NiAlphaProperty.h:47-57; -1 off, AlphaTest) against alpha_ref, the threshold / 255, on the saturated opacity.
    // HoCode carries it, and so does every form of the mesh shader (MeshShader, WithAlphaTest).
    const string AlphaTestCode = @"uniform int alpha_test = -1;
uniform float alpha_ref = 0.0;
bool alpha_pass(float a) {
    a = clamp(a, 0.0, 1.0);
    switch (alpha_test) {
        case 0: return true;
        case 1: return a < alpha_ref;
        case 2: return a == alpha_ref;
        case 3: return a <= alpha_ref;
        case 4: return a > alpha_ref;
        case 5: return a != alpha_ref;
        case 6: return a >= alpha_ref;
        case 7: return false;
    }
    return true;
}";
    static readonly string HoCode = @"shader_type spatial;
render_mode unshaded, MESHSTATE, BLEND;
DEFINES
#if defined(WRAP)
uniform sampler2D tex : repeat_enable, filter_linear, hint_default_black;
#else
uniform sampler2D tex : repeat_disable, filter_linear, hint_default_black;
#endif
uniform sampler2D detail_tex : repeat_enable, filter_linear, hint_default_black;
uniform vec3 base_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 base_r1 = vec3(0.0, 1.0, 0.0);
uniform vec3 detail_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 detail_r1 = vec3(0.0, 1.0, 0.0);
#if defined(DISSOLVE)
uniform sampler2D gloss_tex : repeat_disable, filter_linear, hint_default_black;
#else
uniform sampler2D normal_tex : repeat_enable, filter_linear, hint_default_black;
uniform vec3 normal_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 normal_r1 = vec3(0.0, 1.0, 0.0);
uniform float ho_power = 0.0;
#endif
#if defined(GLOW)
uniform sampler2D glow_tex : repeat_enable, filter_linear, hint_default_black;
uniform vec3 glow_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 glow_r1 = vec3(0.0, 1.0, 0.0);
uniform vec3 ho_spec = vec3(0.0);
#endif
uniform vec4 ho_emi = vec4(0.0, 0.0, 0.0, 1.0);
#if defined(PARTICLE)
uniform vec2 frames = vec2(1.0, 1.0);
varying vec2 cell;
#endif
FOGDECL
MORPHDECL
void vertex() {
#if defined(PARTICLE)
    cell = INSTANCE_CUSTOM.xy;
#endif
    MORPHVERT FOGVERT }
vec2 rows(vec2 uv, vec3 r0, vec3 r1) { return vec2(dot(r0, vec3(uv, 1.0)), dot(r1, vec3(uv, 1.0))); }
" + AlphaTestCode + @"
void fragment() {
#if defined(PARTICLE)
    vec2 uv = UV / frames + cell;
#else
    vec2 uv = UV;
#endif
    vec4 c0 = ho_emi;
#if defined(VC)
    c0 *= COLOR;
#endif
#if defined(DISSOLVE)
    float x = 2.0 * c0.a + texture(detail_tex, rows(uv, detail_r0, detail_r1)).r - 1.0;
    vec4 b = texture(tex, rows(uv, base_r0, base_r1));
    vec3 col = b.rgb * c0.rgb + texture(gloss_tex, vec2(1.0 - 2.0 * x, 0.0)).rgb;
    float a = x * b.a;
#else
    float n = texture(normal_tex, rows(uv, normal_r0, normal_r1)).r * ho_power;
    vec4 b = pow(texture(tex, rows(uv, base_r0, base_r1) + n), vec4(1.8));
    vec3 col = b.rgb * c0.rgb;
#if defined(GLOW)
    vec3 c1 = ho_spec;
#if defined(GLOWVC)
    c1 *= COLOR.rgb;
#endif
    col += texture(glow_tex, rows(uv, glow_r0, glow_r1) + n).rgb * c1 * 10.0;
#endif
    float a = clamp(texture(detail_tex, rows(uv, detail_r0, detail_r1)).r * b.a * c0.a * 5.0, 0.0, 1.0);
#endif
    if (!alpha_pass(a)) discard;
    if (cb_danger && ms2_cb_mode != 0) col = ms2_cb_remap(col, ms2_cb_mode);
    float fx_oa = ms2_fx_owner_alpha();
    if (fx_oa <= 0.001) discard;
    // the depth fog, then the target's saturation (SceneTargetOut)
    FOG = vec4(0.0);
    ALBEDO = clamp(mix(col, ms2_fog_color, fog_share), 0.0, 1.0);
#if defined(ONE)
    ALBEDO *= fx_oa;
    ALPHA = 0.0;
#elif defined(ADD)
    ALBEDO *= fx_oa;
    ALPHA = a;
#elif defined(WRITE_ALPHA)
    ALPHA = a * fx_oa;
#else
    if (fx_oa < 0.999) ALPHA = fx_oa;
#endif
}";
    static readonly ShaderStore hoShaders = new();

    /// <summary>The shader of an _HO technique (HoCode) for a mesh (render modes as RenderModes) or a particle system
    /// (<paramref name="particle"/>: the quads' modes, as PartCode's), with the block's blend: none (opaque), additive or mix.</summary>
    static Shader HoShader(HoTechnique h, string state, bool particle, bool blendOn, bool add, bool unweighted, int morphTargets = 0, bool each = false)
    {
        string key = h.Name + " " + state + (particle ? " particle" : "") + (!blendOn ? " opaque" : unweighted ? " one" : add ? " add" : " mix") + (morphTargets > 0 ? " morph" + morphTargets : "") + (each ? EachName : "");
        return hoShaders.Of(key, (h, state, particle, blendOn, add, unweighted, morphTargets, each), static f =>
            new Shader { Code = WithEach(HoFormCode(f.h, f.state, f.particle, f.blendOn, f.add, f.unweighted, f.morphTargets), f.each), ResourceName = f.h.Name });   // the name: the technique (tests)
    }

    /// <summary>The code of an _HO technique's shader form (<see cref="HoShader"/>).</summary>
    static string HoFormCode(HoTechnique h, string state, bool particle, bool blendOn, bool add, bool unweighted, int morphTargets)
    {
        var defs = new System.Text.StringBuilder();
        void Def(bool on, string name) { if (on) defs.Append("#define ").Append(name).Append('\n'); }
        Def(h.Dissolve, "DISSOLVE"); Def(h.Glow, "GLOW"); Def(h.Wrap, "WRAP"); Def(h.VertexColor, "VC"); Def(h.GlowVertexColor, "GLOWVC");
        Def(particle, "PARTICLE"); Def(blendOn, "WRITE_ALPHA"); Def(unweighted, "ONE"); Def(blendOn && add && !unweighted, "ADD");
        string code = WithFog(HoCode).Replace("DEFINES", defs.ToString()).Replace("MESHSTATE", state).Replace("BLEND", unweighted ? "blend_premul_alpha" : add ? "blend_add" : "blend_mix");
        return WithMorph(code, morphTargets);
    }

    // the alpha test of an NiAlphaProperty's flags as HoCode's alpha_test (bit 9 on, the function in bits 10-12), -1 off
    static int AlphaTest(int alphaFlags) => alphaFlags >= 0 && (alphaFlags & 0x200) != 0 ? (alphaFlags >> 10) & 7 : -1;

    // The client's fog for an effect's meshes and particle systems. A NIF effect carries no NiFogProperty (none of the
    // effect pack's nifs has one), so its meshes take the default fog property ApplyEffect::SetFog sets for the field
    // (applyeffect.cpp:586-622: NiFogProperty::ms_spDefault), and their materials are the field's: MS2StandardMaterial
    // (CalculateBiasedFog, ms2standardmaterial.cpp:535-584), or a plain NiStandardMaterial (the renderer's default), whose
    // CalculateFog takes the same FogStartEnd and gakFogBias with the same linear-z formula (NiStandardMaterial.cpp:5074-5131,
    // NiStandardMaterialNodeLibrary.cpp:1663-1792). So the depth fog is ms2_fog.gdshaderinc's, per vertex, and ApplyFog
    // lerps to the fog colour by it in every blend mode. But PrepareLoadedNif runs FUN_141567b60 on every effect nif as on a
    // model (nifeffectparam.cpp:2338; unit_141567000.cpp:349-424): a "nofog" tag, flag 0x400 or an own blended dest-ONE
    // alpha property attaches a fog-off property to that subtree, which draws with FOG_NONE (no_fog: ModelMesh.NoFog, a
    // system's Material.Mesh.NoFog). Flag 0x400 is IS_PARTICLE_SYSTEM, which NiPSParticleSystem::LoadBinary sets on every
    // particle system after reading the file's flags (NiPSParticleSystem.cpp:1282, exe 0x141e9afd0), so every particle
    // system draws without the depth fog, whatever its blend (NifModel.ParticleSystemFlag); its mesh particles inherit that
    // property state (NiPSMeshParticleSystem.cpp:270). The pillar capture (02000110, eff_com_recovery.nif) draws all four of
    // its systems, the SRCALPHA / INVSRCALPHA PArray01 and leaf too, without the depth fog (FOGENABLE FALSE, no g_FogColor):
    // the blended two keep the height fog in the pixel shader, the dest-ONE bling ones have none; its meshes have both. The height
    // fog comes first, but not on meshes whose dest blend is ONE (NiStandardMaterial::GenerateDescriptor,
    // NiStandardMaterial.cpp:687-697; the Godot height_fog flag). The glow and shimmer passes have no fog
    // (ms2glowmaterial.cpp:126, ms2shimmermaterial.cpp:52); the ribbon, swoosh, beam and lightning effects turn it off on
    // their own meshes (NiFogProperty SetFog(false)), and are not drawn here.
    const string FogDecl = @"#include ""res://shaders/ms2_fog.gdshaderinc""
global uniform vec3 ms2_hfog_color;
global uniform vec3 ms2_hfog;
global uniform int ms2_cb_mode;
uniform bool cb_danger = false;
global uniform vec4 ms2_fx_opacity;
uniform int fx_opacity_group = 0;
float ms2_fx_owner_alpha() {
    if (fx_opacity_group == 1) return ms2_fx_opacity.x;
    if (fx_opacity_group == 2) return ms2_fx_opacity.y;
    if (fx_opacity_group == 3) return ms2_fx_opacity.z;
    if (fx_opacity_group == 4) return ms2_fx_opacity.w;
    return 1.0;
}
vec3 ms2_cb_remap(vec3 c, int mode) {
    if (mode == 1) return vec3(c.r + 0.05 * c.g + 0.10 * c.b, 0.80 * c.r + 0.70 * c.g + 0.16 * c.b, 0.04 * c.r + 0.95 * c.g + c.b);
    if (mode == 2) return vec3(c.r + 0.08 * c.g + 0.34 * c.b, 0.62 * c.r + 0.76 * c.g + 0.20 * c.b, 0.04 * c.r + 0.98 * c.g + c.b);
    if (mode == 3) return vec3(0.88 * c.r + 0.04 * c.g + 0.86 * c.b, 0.04 * c.r + 0.86 * c.g + 0.34 * c.b, 0.06 * c.r + 0.68 * c.g + 0.72 * c.b);
    float lum = dot(c, vec3(0.299, 0.587, 0.114));
    return max(mix(vec3(lum), c, 1.65), vec3(0.0)) * 1.35;
}
uniform bool height_fog = true;
uniform bool no_fog = false;
varying vec3 fog_world;
vec3 ms2_fog_apply(vec3 c, uint layers) {
    if ((layers & FOG_LAYER) != 0u && height_fog) {
        float hf = ms2_hfog_share(fog_world.y, ms2_hfog);
        c = mix(c, ms2_hfog_color, hf);
    }
    return c;
}";
    const string FogVert = "fog_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; fog_share = no_fog ? 0.0 : ms2_fog_share(VIEW_MATRIX, fog_world, CAMERA_VISIBLE_LAYERS);";

    // The field's lights on an effect block (EffectMesh.LightForm): the ambient and diffuse accumulators the material's
    // ambient and diffuse terms (or the vertex colour in their place) multiply. ms2_ambient is the ambient light
    // (SCM_DEF_AMBIENTLIGHT); the directional light adds sun * N.L to the diffuse and its ambient colour to the ambient
    // (form 1, Gamebryo's Light) or sun * N.L + its ambient colour * (1 - N.L) to the diffuse (form 2, MS2Light), both per
    // vertex (light_vert: neither material asks for the pixel shader without a normal map; with one it runs per pixel). Form 3, the
    // character materials (light_char, per pixel), is MS2CharacterLight as character_lit has it: the half-Lambert of the
    // camera's light direction plus the rim, and the skin type's band.
    // The field's point and spot lights (ms2_lights.gdshaderinc) go through the same fragments: AttachEntityLight
    // (effectservice.cpp:1780-1810) attaches every light entity of the field to an effect root, whatever its range. Form 1
    // attenuates the light's ambient colour too, forms 2 and 3 do not.
    // Without normals (lit_normals false) all but the ambient light is dropped; form 0 (LightingE) takes no light.
    // While the day and night cycle runs (ms2_fx_own 1, Field.DayNight) the effects take the field's own light colours
    // (ms2_fx_*), not the hour's, the field's own lamps without the hour's boost (ms2_fx_lamp) and none of the cycle's own lamps
    // (flag 4), so skill effects, markers and drop beams read the same at night; the effects placed in the field and the weather (cycle_lit, EffectInstance's cycleLit) take the
    // hour's as the scene around them.
    // Through a window's camera (WINDOW_LAYER, Ui.AvatarView.WindowLayer) none of the field's lights reach them:
    // UIModelView::vfunc_12 (uimodelview.cpp:195-230) takes the lights off the view's nodes and attaches its own pair, so what
    // hangs on the model is lit as the model is (vfunc_14, :292-316; Ui.PortraitView.OwnLights has the same values). The user
    // portrait's pair (PORTRAIT_LAYER, Ui.PortraitView.PortraitLayer) differs in its direction only (UIPortrait::vfunc_14, uiportrait.cpp:129-142).
    // The specular (FX_SURFACE, EffectMesh.Surface) is each fragment's own, as character_lit's: Blinn-Phong with the view vector
    // under Light (cut at N.L 0) and MS2CharacterLight (cut at the half-Lambert's 0; the hair averages it with its tangent
    // map's), and N.L to the power under MS2Light, whose view vector nothing binds.
    const string LightHead = @"#include ""res://shaders/ms2_lights.gdshaderinc""
global uniform vec3 ms2_sun_color;
global uniform vec3 ms2_sun_ambient;
global uniform vec3 ms2_sun_dir;
global uniform float ms2_fx_own;
global uniform vec3 ms2_fx_ambient;
global uniform vec3 ms2_fx_sun_color;
global uniform vec3 ms2_fx_sun_ambient;
global uniform float ms2_fx_lamp;
#ifdef FX_SURFACE
global uniform vec3 ms2_sun_specular;
global uniform vec3 ms2_fx_sun_specular;
global uniform vec3 ms2_env_tone;
uniform bool specular_on = false;
uniform vec3 mat_specular = vec3(0.0);
uniform float spec_power = 1.0;
uniform sampler2D normal_tex : hint_normal, repeat_enable, filter_linear_mipmap;
uniform bool has_normal = false;
uniform vec3 normal_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 normal_r1 = vec3(0.0, 1.0, 0.0);
uniform int normal_clamp = 0;
uniform int normal_filter = 1;
uniform sampler2D gloss_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_gloss = false;
uniform vec3 gloss_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 gloss_r1 = vec3(0.0, 1.0, 0.0);
uniform int gloss_clamp = 0;
uniform int gloss_filter = 1;
uniform sampler2D hair_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_hair = false;
uniform sampler2D env_tex : repeat_disable, filter_linear_mipmap;
uniform bool has_env = false;
uniform vec3 env_u = vec3(1.0, 0.0, 0.0);
uniform vec3 env_v = vec3(0.0, 1.0, 0.0);
uniform sampler2D ctrl_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_ctrl = false;
uniform vec3 color0 = vec3(1.0, 0.0, 0.0);
uniform vec3 color1 = vec3(0.0, 1.0, 0.0);
uniform vec3 color2 = vec3(0.0, 0.0, 1.0);
uniform bool glass = false;
#endif
uniform vec3 mat_diffuse = vec3(1.0);
uniform int light_form = 1;
uniform bool lit_normals = true;
uniform bool cycle_lit = false;
uniform float fresnel_boost = 5.0;
uniform float fresnel_exponent = 4.0;
uniform float color_boost = 1.0;
uniform bool skin_band = false;
const uint WINDOW_LAYER = 4194304u;    // 1 << 22, AvatarView.WindowLayer
const uint PORTRAIT_LAYER = 8388608u;  // 1 << 23, PortraitView.PortraitLayer
varying vec3 light_amb;
varying vec3 light_dif;
bool light_own() { return ms2_fx_own > 0.5 && !cycle_lit; }
void light_sun(uint layers, out vec3 amb, out vec3 sun, out vec3 sun_amb, out vec3 dir) {
    bool own = light_own();
    sun = own ? ms2_fx_sun_color : ms2_sun_color; sun_amb = own ? ms2_fx_sun_ambient : ms2_sun_ambient; dir = ms2_sun_dir;
    amb = own ? ms2_fx_ambient : ms2_ambient;
    if ((layers & WINDOW_LAYER) != 0u) {
        amb = sun = vec3(0.9); sun_amb = vec3(0.0);
        dir = (layers & PORTRAIT_LAYER) != 0u ? vec3(1.0, 0.0, 0.0) : vec3(-0.3600, -0.9142, 0.1860);
    }
}
int light_lamps(uint layers) { return (layers & WINDOW_LAYER) != 0u ? 0 : int(ms2_light_count); }
#ifdef FX_SURFACE
vec3 light_sun_spec(uint layers) { return (layers & WINDOW_LAYER) != 0u ? vec3(0.9) : light_own() ? ms2_fx_sun_specular : ms2_sun_specular; }
// the environment map's factor: the first directional light's specular where the pixel shader has the lights
// (ms2standardmaterial.cpp:1534-1538: a character material, or MS2Light with a normal map), else the cycle's tone
vec3 env_tint(uint layers) {
#if defined(FX_LIT_PIXEL) || defined(FX_LIT_CHARACTER)
    if (light_form >= 2) return light_sun_spec(layers);
#endif
    return (layers & WINDOW_LAYER) != 0u || light_own() ? vec3(1.0) : ms2_env_tone;
}
float spec_vert(vec3 l, vec3 n, vec3 v) {
    float ndl = dot(n, l);
    return ndl > 0.0 ? pow(max(1e-5, light_form == 1 ? dot(n, normalize(l + v)) : ndl), spec_power) : 0.0;
}
float spec_char(vec3 l, vec3 n, vec3 v, vec3 ht) {
    if (dot(n, l) <= -1.0) return 0.0;
    vec3 h = normalize(l + v);
    float s = pow(max(1e-5, dot(n, h)), spec_power);
    if (has_hair) { float th = dot(ht, h); s = 0.5 * (s + pow(max(1e-5, 1.0 - th * th), spec_power)); }
    return s;
}
#endif
void lamp_vert(vec3 p, vec3 n, vec3 v, bool own, vec4 r0, vec4 r1, vec4 r2, vec4 r3, vec4 r4, vec4 r5, inout vec3 amb, inout vec3 dif, inout vec3 spec) {
    if (own && (int(r0.w) & 4) != 0) return;
    float k = own && (int(r0.w) & 8) != 0 ? ms2_fx_lamp : 1.0;
#ifdef FX_SURFACE
    if (specular_on) {
        vec3 sl;
        float sa = ms2_light_at(p, r0, r1, r2, r3, r4, r5, sl);
        spec += r3.rgb * (spec_vert(sl, n, v) * sa * k);
    }
#endif
    if (light_form != 1) { dif += ms2_point_light(p, n, r0, r1, r2, r3, r4, r5) * k; return; }
    vec3 l;
    float att = ms2_light_at(p, r0, r1, r2, r3, r4, r5, l) * k;
    dif += r1.rgb * (max(dot(l, n), 0.0) * att);
    amb += r2.rgb * att;
}
void lamp_char(vec3 p, vec3 n, vec3 v, vec3 ht, float rim, bool own, vec4 r0, vec4 r1, vec4 r2, vec4 r3, vec4 r4, vec4 r5, inout vec3 dif, inout vec3 spec) {
    if (own && (int(r0.w) & 4) != 0) return;
    vec3 l;
    float k = own && (int(r0.w) & 8) != 0 ? ms2_fx_lamp : 1.0;
    float att = ms2_light_at(p, r0, r1, r2, r3, r4, r5, l) * k, ndl = dot(l, n), hl = 0.5 * ndl + 0.5, i = hl * hl + rim;
    dif += r1.rgb * (i * att) + r2.rgb * ((1.0 - i) * k);
    if (skin_band) dif += r1.rgb * SKIN_COLOR * (max(0.0, smoothstep(-1.0, 1.0, ndl) - smoothstep(0.0, 1.0, ndl)) * att);
#ifdef FX_SURFACE
    if (specular_on) spec += r3.rgb * (spec_char(l, n, v, ht) * att);
#endif
}
void light_vert(vec3 p, vec3 n, vec3 eye, uint layers, out vec3 amb, out vec3 dif, out vec3 spec) {
    amb = vec3(0.0); dif = vec3(0.0); spec = vec3(0.0);
    if (light_form == 0) return;
    vec3 sun, sun_amb, dir;
    light_sun(layers, amb, sun, sun_amb, dir);
    if (!lit_normals) return;
    float ndl = max(dot(n, -dir), 0.0);
    if (light_form == 1) { amb += sun_amb; dif = sun * ndl; }
    else dif = sun * ndl + sun_amb * (1.0 - ndl);
    vec3 v = normalize(eye - p);
#ifdef FX_SURFACE
    if (specular_on) spec = light_sun_spec(layers) * spec_vert(-dir, n, v);
#endif
    int count = light_lamps(layers);
    bool own = light_own();
LAMPSVERT
}
void light_char(vec3 p, vec3 n, vec3 eye, vec3 fwd, vec3 ht, uint layers, out vec3 amb, out vec3 dif, out vec3 spec) {
    dif = vec3(0.0); spec = vec3(0.0);
    vec3 sun, sun_amb, dir;
    light_sun(layers, amb, sun, sun_amb, dir);
    if (light_form == 0) { amb = vec3(0.0); return; }
    if (!lit_normals) return;
    // SetSunDirection @0x14107b050 (unit_14107ac30_tcreatecharinfo.cpp:262-281) in closed form, as character_lit's: the
    // camera's flat direction and its direction, both turned 30 degrees down
    float h = length(fwd.xz), ct = 0.8660254, st = 0.5;
    vec3 flat_dir = normalize(vec3(fwd.x, 0.0, fwd.z) + vec3(1e-5, 0.0, 0.0));
    vec3 l = vec3(0.0, st * h, 0.0) - flat_dir * ct;
    vec3 rim_dir = fwd * ct + (flat_dir * (h * fwd.y) - vec3(0.0, h * h, 0.0)) * st;
    vec3 v = normalize(eye - p);
    float rim = max(0.0, -dot(rim_dir, n)) * fresnel_boost * pow(1.0 - min(abs(dot(n, v)), 1.0), fresnel_exponent);
    float ndl = dot(l, n), hl = 0.5 * ndl + 0.5, i = hl * hl + rim;
    dif = sun * i + sun_amb * (1.0 - i);
    if (skin_band) dif += sun * SKIN_COLOR * max(0.0, smoothstep(-1.0, 1.0, ndl) - smoothstep(0.0, 1.0, ndl));
#ifdef FX_SURFACE
    if (specular_on) spec = light_sun_spec(layers) * spec_char(l, n, v, ht);
#endif
    int count = light_lamps(layers);
    bool own = light_own();
LAMPSCHAR
}";

    // the loops over the field's lights, written out (Godot has no array global uniforms; ms2_lights.gdshaderinc), each
    // stopping at the first light the field does not have; one loop over the light table on the Mobile renderer
    static string Lamps(string call, string tail) =>
        $"#if defined(STANDIN)\n#elif defined(MS2_LIGHT_TABLE)\n    for (int li = 0; li < count; li++) {{ {call}, own, MS2_LIGHT_ROWS(li), {tail}); }}\n#else\n"
        + string.Join("\n", Enumerable.Range(0, FieldLights.MaxLights).Select(i =>
            $"    if (count < {i + 1}) return;\n    {call}, own, {string.Join(", ", Enumerable.Range(0, 6).Select(r => $"ms2_l{i}_{r}"))}, {tail});")) + "\n#endif";

    static readonly string LightDecl = LightHead.Replace("SKIN_COLOR", "vec3(1.0, 0.2, 0.2)")
        .Replace("LAMPSVERT", Lamps("lamp_vert(p, n, v", "amb, dif, spec")).Replace("LAMPSCHAR", Lamps("lamp_char(p, n, v, ht, rim", "dif, spec"));

    // A map's sample (MAPDECL): its texture transform's rows (map_uv), then the clamp and filter modes (TexMap.Clamp /
    // Filter) through ms2_map_tex's map_tex, the sampler states the client sets from them, shared with the model shaders.
    internal const string MapDecl = @"vec2 map_uv(vec2 uv, vec3 r0, vec3 r1) { return vec2(dot(r0, vec3(uv, 1.0)), dot(r1, vec3(uv, 1.0))); }
#include ""res://shaders/ms2_map_tex.gdshaderinc""";

    // FogDecl / FogVert in place of the FOGDECL / FOGVERT marks: the height fog goes into the colour, the depth fog
    // through FOG (as character_lit; the colour buffer holds gamma values); LightDecl in place of LIGHTDECL, MapDecl in
    // place of MAPDECL
    internal static string WithFog(string code) => code.Replace("FOGDECL", FogDecl).Replace("FOGVERT", FogVert).Replace("LIGHTDECL", LightDecl).Replace("MAPDECL", MapDecl);

    // the engine's bAdditive for the height fog: an NiAlphaProperty whose dest blend is ONE, blending on or not
    // (NiStandardMaterial.cpp:690-692)
    static bool DestOne(int alphaFlags) => alphaFlags >= 0 && ((alphaFlags >> 5) & 15) == 0;

    /// <summary>A particle system's shader: its _HO technique's (EffectMesh.Ho on Material), else the standard quad shader,
    /// with the culled side of the system's draw mode (ReadSystem's ModelData.ReadDrawState) under the placement's world
    /// (<paramref name="mirrored"/>, FaceCulls.UnderWorld). The quads never write depth.</summary>
    static Shader PartShader(ParticleSystemDef d, bool mirrored) => PartShader(d, mirrored, SoftParticles);

    static Shader PartShader(ParticleSystemDef d, bool mirrored, bool soft)
    {
        string cull = CullMode(d.Material.Mesh.Cull.UnderWorld(mirrored));
        if (d.Material.Ho is { } ho) return HoShader(ho, cull + ", depth_draw_never", true, BlendOn(d.AlphaFlags), d.Additive, Unweighted(d.AlphaFlags));
        bool shimmer = d.Material.Mesh.Shimmer;
        bool one = Unweighted(d.AlphaFlags);
        var form = !shimmer && d.Material.CharacterMaterial ? QuadForm.Pixel : !shimmer && soft && d.Material.SoftParticles ? QuadForm.Soft : QuadForm.Plain;
        return QuadShader(cull, shimmer, d.Additive, one, form);
    }

    static Shader QuadShader(string cull, bool shimmer, bool add, bool one, QuadForm form)
    {
        string key = cull + (shimmer ? " shimmer" : one ? " one" : add ? " add" : " mix") + (form == QuadForm.Plain ? "" : " " + form);
        return partShaders.Of(key, (cull, shimmer, add, one, form), static f =>
        {
            var s = new Shader { Code = PartFormCode(f.cull, f.shimmer, f.add, f.one, f.form) };
            return f.shimmer ? ShaderStore.OnLayer(s, Field.ShimmerLayer) : s;
        });
    }

    /// <summary>The particle quads' shaders any effect can take (<see cref="PlayShaders"/>): the plain and the shimmer form,
    /// each blend, with both cull sides (every system culls one: the list of the data's forms). Any thread.</summary>
    internal static IEnumerable<Shader> QuadShaders()
    {
        foreach (var cull in new[] { CullMode(FaceCull.Back), CullMode(FaceCull.Front) })
        {
            foreach (var (_, add, one) in Blends) yield return QuadShader(cull, false, add, one, QuadForm.Plain);
            yield return QuadShader(cull, true, false, false, QuadForm.Plain);
        }
    }

    /// <summary>The standard quad shader's forms: plain, the character materials' (their light per pixel) and
    /// SoftParticlesMaterial's (<see cref="SoftParticles"/>).</summary>
    enum QuadForm { Plain, Pixel, Soft }

    /// <summary>The graphic option advancedEffect (GameOption.xml only, off by default), which also turns the depth of field on:
    /// SoftParticlesManager is enabled by it (gameoptionstruct.cpp:1987; SetEnabled @0x141773940) and every effect nif registers
    /// with it as it loads (CNifEffect, nifeffectparam.cpp:797), so the systems naming SoftParticlesMaterial (three) fade in
    /// front of the scene. With it off the client leaves those systems out altogether (RegisterModel culls them,
    /// softparticlesmanager.cpp:147, and the click that shows them is off); here they draw without the fade. Set by the field.</summary>
    internal static bool SoftParticles;

    /// <summary>The code of a particle system's standard quad shader form (<see cref="PartShader"/>).</summary>
    static string PartFormCode(string cull, bool shimmer, bool add, bool one, QuadForm form = QuadForm.Plain) => shimmer
        ? WithShimmer(WithFog(PartCode), true).Replace("CLEARED", "false").Replace("PARTCULL", cull + ", fog_disabled").Replace("BLEND", "blend_mix")
        : WithBlend(WithFog(WithDefine(PartCode, form switch { QuadForm.Pixel => "FX_PIXEL", QuadForm.Soft => "FX_SOFT", _ => null })).Replace("CLEARED", one ? "false" : "true").Replace("PARTCULL", cull), add, one);   // the quads write no depth

    /// <summary>The render mode of a face cull (every FaceCull has its own arm: a new one throws here and in
    /// <see cref="Culls"/> until it is mapped, not draw as back-face culled).</summary>
    internal static string CullMode(FaceCull c) => c switch
    {
        FaceCull.Back => "cull_back", FaceCull.Front => "cull_front", FaceCull.None => "cull_disabled",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    /// <summary>Every cull render mode a mesh can take (<see cref="CullMode"/> over every FaceCull; the mirrored world's
    /// swap, FaceCulls.UnderWorld, only picks among them).</summary>
    internal static readonly string[] Culls = Enum.GetValues<FaceCull>().Select(CullMode).ToArray();

    const string NoDepthWrite = "depth_draw_never";
    static string RenderState(string cull, bool zWrite, bool zTest)
    {
        string depth = zWrite ? "depth_draw_always" : NoDepthWrite;
        return zTest ? $"{cull}, {depth}" : $"{cull}, {depth}, depth_test_disabled";
    }

    /// <summary>Every render mode line <see cref="RenderModes"/> can return: each cull, z write on and off, z test on and
    /// off. The shader compile check builds every one (ShaderForms, ModelBuilder.CharacterForms).</summary>
    internal static IEnumerable<string> RenderModeStates() =>
        from cull in Culls from write in new[] { true, false } from test in new[] { true, false } select RenderState(cull, write, test);

    /// <summary>The (add, unweighted) pair <see cref="WithBlend"/> takes for a blend form: the one the shader builders
    /// derive from the NiAlphaProperty flags (BlendForms.Of). Opaque has none.</summary>
    internal static (bool Add, bool One) BlendPair(BlendForm f) => f switch
    {
        BlendForm.Mix => (false, false), BlendForm.Add => (true, false), BlendForm.AddUnweighted => (false, true),
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>Every blend a blended effect shader takes, one per non-opaque BlendForm.</summary>
    internal static readonly (string Name, bool Add, bool One)[] Blends =
        Enum.GetValues<BlendForm>().Where(f => f != BlendForm.Opaque).Select(f => (f switch { BlendForm.Mix => "mix", BlendForm.Add => "add", _ => "one" }, BlendPair(f).Add, BlendPair(f).One)).ToArray();

    /// <summary>A mesh's render modes from its NiZBufferProperty and NiStencilProperty (the nearest up the graph, ModelMesh.ZFlags
    /// / DrawMode). Z write on = depth_draw_always (the portals' outer shells are 15, their glow shells 13: test, no write); z test
    /// off = depth_test_disabled. The test function is TEST_LESSEQUAL in every one checked (the default, NiZBufferProperty.inl:22),
    /// which is Godot's own test. The draw mode maps to D3D culling as NiDX9RenderState does for the right-handed
    /// camera (NiDX9RenderState::ApplyStencil, NiDX9RenderState.cpp:592, mapping :380-388): CCW_OR_BOTH and CCW cull the back faces as the field meshes do (field_lit's
    /// cull_back), CW the front, BOTH none (the portals' NiStencilProperty 19840 is DRAW_BOTH with the stencil test off).
    /// The stencil test itself is not drawn: no effect NIF sets the stencil enable bit (RenderStateTests.NoEffectEnablesStencil).
    /// The field meshes cull the same way (ModelBuilder.CullDefine).
    /// Under a mirrored world (<paramref name="mirrored"/>, a negative determinant: an x-mirrored end effect basis) the culled
    /// side swaps (<see cref="FaceCulls.UnderWorld"/>): D3D9 keeps the render state's cull mode whatever the world matrix,
    /// while Godot flips the culled side of a mirrored instance.</summary>
    internal static string RenderModes(ModelMesh m, bool mirrored = false)
    {
        return RenderState(CullMode(m.Cull.UnderWorld(mirrored)), m.ZWrite, m.ZTest);
    }

    /// <param name="morphTargets">The offset targets of the mesh's morph (EffectMorph), 0 for none: the vertex adds each
    /// one (CUSTOM0-3) times its weight (morph_w), before the fog reads the vertex.</param>
    static Shader MeshShader(ModelMesh m, bool add, bool mirrored = false, int morphTargets = 0, SurfaceForm surface = SurfaceForm.None, bool each = false, bool flip = false)
    {
        if (m.Shimmer) return ShimmerShader(CullMode(m.Cull.UnderWorld(mirrored)), morphTargets, surface, each);
        bool one = Unweighted(m.AlphaFlags);
        return MeshShader(RenderModes(m, mirrored), add, one, morphTargets, surface, each, flip);
    }

    static Shader ShimmerShader(string cull, int morphTargets, SurfaceForm surface, bool each)
    {
        // the haze writes no depth (ms2_shimmer.gdshaderinc leaves it out behind the scene in fastshimmer mode 0)
        string sstate = cull + ", depth_draw_never, fog_disabled";
        string skey = sstate + " shimmer" + SurfaceName(surface) + (morphTargets > 0 ? " morph" + morphTargets : "") + (each ? EachName : "");
        return meshShaders.Of(skey, (sstate, morphTargets, surface, each), static f => ShaderStore.OnLayer(new Shader { Code = WithEach(MeshShimmerFormCode(f.sstate, f.morphTargets, f.surface), f.each) }, Field.ShimmerLayer));
    }

    static Shader MeshShader(string state, bool add, bool one, int morphTargets, SurfaceForm surface, bool each, bool flip = false)
    {
        string key = state + (one ? " one" : add ? " add" : " mix") + SurfaceName(surface) + (morphTargets > 0 ? " morph" + morphTargets : "") + (each ? EachName : "") + (flip ? FlipName : "");
        return meshShaders.Of(key, (state, add, one, morphTargets, surface, each, flip), static f => new Shader { Code = WithFlip(WithEach(MeshFormCode(f.state, f.add, f.one, f.morphTargets, f.surface), f.each), f.flip) });
    }

    /// <summary>The mesh forms a one-sided mesh takes under a mirrored world, the plain ones in each blend with and without z
    /// write and the other ones a hundred meshes of the data or more have (the glow mask's, the haze's, a lit surface's, an animated
    /// particle mesh's; tests/effect_replay.tscn counts them): an effect on a mirrored node (a hit on a body that faces the other way) takes them, and its load only readied the straight ones
    /// (<see cref="ReadyShaders"/>). The first such hit of a session translated its form on the main thread, 5 to 9 ms. Any
    /// thread (<see cref="PlayShaders"/>).</summary>
    internal static IEnumerable<Shader> MirroredMeshShaders()
    {
        foreach (bool zWrite in new[] { false, true })
            foreach (var (_, add, one) in Blends)
                foreach (bool each in new[] { false, true }) yield return MeshShader(RenderState(CullMode(FaceCull.Front), zWrite, true), add, one, 0, SurfaceForm.None, each);
        string side = CullMode(FaceCull.Front), blended = RenderState(side, false, true), written = RenderState(side, true, true);
        yield return MaskShader(blended, true, 0, false);
        yield return MaskShader(written, true, 0, false);
        yield return MaskShader(written, false, 0, false);
        yield return MaskShader(blended, true, 0, true);
        yield return ShimmerShader(side, 0, SurfaceForm.None, false);
        yield return ShimmerShader(side, 0, SurfaceForm.Vertex, false);
        yield return MaskShader(written, true, 0, true);
        yield return MaskShader(written, false, 0, true);
        yield return ShimmerShader(side, 0, SurfaceForm.None, true);
        yield return MeshShader(blended, false, false, 0, SurfaceForm.None, false, true);
        yield return MeshShader(blended, true, false, 0, SurfaceForm.None, false, true);
        yield return MaskShader(blended, true, 0, false, true);
        foreach (var lit in new[] { SurfaceForm.Vertex, SurfaceForm.Pixel, SurfaceForm.Character }) yield return MeshShader(blended, false, false, 0, lit, false);
        yield return MeshShader(written, false, false, 0, SurfaceForm.Vertex, false);
        yield return MeshShader(written, false, false, 0, SurfaceForm.Character, false);
    }

#if MS2_TESTHOOKS
    /// <summary>The checks: the shader forms the meshes of <paramref name="scene"/> take on a mirrored node and
    /// <see cref="PlayShaders"/> did not ready, each with its kind.</summary>
    internal static IEnumerable<string> MirroredNotReady(EffectScene scene)
    {
        foreach (var em in scene.Meshes)
        {
            if (em.Mesh == null || em.Mesh.Cull == FaceCull.None) continue;
            int morphs = MorphTargetsOf(em);
            bool each = EachOwn(em) || DrawsSame(em);
            string kind = (em.Ho != null ? "technique" : em.Mesh.Shimmer ? "shimmer" + SurfaceName(SurfaceFormOf(em)) : SurfaceFormOf(em) != SurfaceForm.None ? SurfaceName(SurfaceFormOf(em)).Trim() : morphs > 0 ? "morph" : "plain") + (each ? EachName : FlipForm(em) ? FlipName : "");
            string modes = $" [{RenderModes(em.Mesh, true)}] {(Unweighted(em.Mesh.AlphaFlags) ? "one" : Adds(em.Mesh) ? "add" : "mix")}";
            if (!ShaderStore.IsReady(ShaderOf(em, Adds(em.Mesh), true, morphs, each))) yield return kind + modes;
            if (em.GlowMask && !ShaderStore.IsReady(MaskShader(em.Mesh, true, morphs, each, FlipForm(em)))) yield return "mask " + kind + modes;
        }
    }
#endif

    // The form for the clones of an animated master mesh (EachOwn): the values the controllers move are the instance's, not the
    // material's. At most 14 of the 16 an instance can have (std: the opacity, three colours, five maps' rows). A value the
    // text does not have (the mask's colours, the technique's dark map) is passed over.
    const string EachName = " each";
    static readonly System.Text.RegularExpressions.Regex EachValues = new(
        @"^uniform (?=\w+ (alpha|tint|mat_diffuse|mat_ambient|ho_emi|ho_spec|(base|glow|detail|normal|dark|decal)_r[01])\b)",
        System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static string WithEach(string code, bool each) => each ? EachValues.Replace(code, "instance uniform ") : code;

    /// <summary>Whether the clones of a master mesh share their materials with their moving values on their instances
    /// (<see cref="CloneShare"/>): an animated one whose values have places there (<see cref="OnInstance"/>). A particle's values go
    /// by its own age, so with a material each a system of a hundred particles wrote a hundred materials a frame, and bound their
    /// textures anew at each flipbook frame. The compatibility renderer's table of such values is small and fixed
    /// (<see cref="InstanceUniformCensus"/>): there each clone keeps its own material.</summary>
    static bool EachOwn(EffectMesh em) => em.Master && MeshAnimated(em) && OnInstance(em);
    static readonly bool SmallTable = RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility";
#if MS2_TESTHOOKS
    /// <summary>The checks: every clone of an animated master draws through its own material, as before.</summary>
    internal static bool OwnMaterials;
#else
    const bool OwnMaterials = false;
#endif

    /// <summary>The shader with a form's define (null: none). FX_SURFACE is the mesh shader of the blocks with a lit surface
    /// (<see cref="EffectMesh.Surface"/>: the character materials, a normal map, a specular, an environment map), its own form so
    /// the other meshes do not carry it; with it goes where its lights run (<see cref="SurfaceForm"/>).</summary>
    static string WithDefine(string code, string define) => define == null ? code : code.Replace("shader_type spatial;", "shader_type spatial;\n#define " + define);

    /// <summary>What a mesh's shader has of a lit surface (<see cref="EffectMesh.Surface"/>), and where its lights run
    /// (<see cref="EffectMesh.PixelLit"/>): in the vertices, per pixel, or per pixel with the character materials' light. A form
    /// each and not a value: the loops over the field's lights are most of the shader, and one with all three in it is more
    /// than small graphics chips take well, whatever it runs.</summary>
    enum SurfaceForm { None, Vertex, Pixel, Character }

    static SurfaceForm SurfaceFormOf(EffectMesh em) =>
        !em.Surface ? SurfaceForm.None : em.CharacterMaterial ? SurfaceForm.Character : em.PixelLit ? SurfaceForm.Pixel : SurfaceForm.Vertex;

    static string SurfaceName(SurfaceForm f) => f switch
    {
        SurfaceForm.None => "", SurfaceForm.Vertex => " surface", SurfaceForm.Pixel => " surface pixel", SurfaceForm.Character => " surface character",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    static string SurfaceDefines(SurfaceForm f) => f switch
    {
        SurfaceForm.None => null, SurfaceForm.Vertex => "FX_SURFACE", SurfaceForm.Pixel => "FX_SURFACE\n#define FX_LIT_PIXEL",
        SurfaceForm.Character => "FX_SURFACE\n#define FX_LIT_CHARACTER", _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>The code of an effect mesh's shimmer form (<see cref="MeshShader"/>).</summary>
    static string MeshShimmerFormCode(string state, int morphTargets, SurfaceForm surface) =>
        WithShimmer(WithMorph(WithFog(WithDefine(MeshCode, SurfaceDefines(surface))), morphTargets), false).Replace("CLEARED", "false").Replace("MESHSTATE", state).Replace("BLEND", "blend_mix");

    /// <summary>The code of an effect mesh's standard shader form (<see cref="MeshShader"/>).</summary>
    static string MeshFormCode(string state, bool add, bool one, int morphTargets, SurfaceForm surface) => MeshFormCode(MeshCode, state, add, one, morphTargets, surface);
    static string MeshFormCode(string source, string state, bool add, bool one, int morphTargets, SurfaceForm surface)
    {
        string code = WithMorph(WithFog(WithDefine(source, SurfaceDefines(surface))), morphTargets).Replace("MESHSTATE", state);
        // where a pixel of no opacity may end early (CLEARED): any under a blend by the opacity that writes no depth, else
        // the ones the alpha test drops; a glass block's highlights raise the opacity later
        string cleared = one || !state.Contains(NoDepthWrite) ? "!alpha_pass(0.0)" : "true";
        code = code.Replace("CLEARED", surface == SurfaceForm.None ? cleared : $"!glass && {cleared}");
        return WithBlend(WithAlphaTest(code), add, one);
    }

    // The colour tail the mesh and quad shaders end with, which a shimmer mesh (ModelMesh.Shimmer) replaces
    const string SceneTail = @"    FOG = vec4(0.0);
    ALBEDO = clamp(mix(ms2_fog_apply(col, CAMERA_VISIBLE_LAYERS) * k, ms2_fog_color * k, fog_share), 0.0, 1.0);
    ALPHA = clamp(a, 0.0, 1.0);
}";

    /// <summary>A shimmer mesh's form of the mesh or quad shader (<paramref name="code"/>, its marks filled but MESHSTATE /
    /// PARTCULL and BLEND): the client never draws these meshes as colour (ms2renderlistprocessor.cpp:198, :693; a glow map's
    /// mask still joins the glow pass, <see cref="GlowTwin"/>); its shimmer pass draws their colour (MS2ShimmerMaterial: the colour terms times the base map, the capture's height fog
    /// colour 0) and opacity into the offset texture, which the final pass reads (ms2_shimmer.gdshaderinc). So the fragment
    /// writes that colour and opacity into ShimmerPass's target (the only camera that draws the shimmer layer), and is left
    /// out when fastshimmer mode 1 leaves its object out or mode 0's scene is in front of it. Mode 1 tests a mesh's world
    /// translate and a particle system's world bound centre (unit_14150c5e0.cpp:108-110): for <paramref name="particles"/>
    /// the shimmer_outside instance uniform, the verdict of ShimmerPass's near test on the centre of the quads' box, which
    /// Step works out each frame while mode 1 is on (ShimmerPass.NearTest) and sets only when it changes; the client's bound
    /// (NiPSBoundUpdater::UpdateBound) is the same box of the particles and their sizes, merged over its update skip.</summary>
    static string WithShimmer(string code, bool particles)
    {
        if (!code.Contains(SceneTail)) throw new InvalidOperationException("the effect shader lost its colour tail");
        return code.Replace("void vertex() {", particles
                ? "#include \"res://shaders/ms2_shimmer.gdshaderinc\"\ninstance uniform float shimmer_outside;\nvoid vertex() { shimmer_far = ms2_shimmer.x == 1.0 ? shimmer_outside : 0.0;"
                : "#include \"res://shaders/ms2_shimmer.gdshaderinc\"\nvoid vertex() { shimmer_far = ms2_shimmer_far(MODEL_MATRIX[3].xyz);")
            .Replace(SceneTail, @"    if (shimmer_far > 0.5 || ms2_shimmer_hidden(VERTEX, INV_VIEW_MATRIX)) discard;
    float fx_oa = ms2_fx_owner_alpha();
    if (fx_oa <= 0.001) discard;
    ALBEDO = clamp(col, 0.0, 1.0);
    ALPHA = clamp(a, 0.0, 1.0) * fx_oa;
}");
    }

    /// <summary>What decides a mesh's shader, or with <paramref name="Mask"/> its glow twin's. The shaders found so far by it: their
    /// store's key is a text put together for each lookup, which was a tenth of what building an effect allocated.</summary>
    readonly record struct MeshForm(HoTechnique Ho, FaceCull Cull, bool ZWrite, bool ZTest, bool Shimmer, int Alpha, bool Add, int Morphs, SurfaceForm Surface, bool Each, bool Mask, bool Flip);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<MeshForm, Shader> formShaders = new();
    static MeshForm FormOf(ModelMesh m, bool mirrored, int morphTargets, bool each) =>
        new(null, m.Cull.UnderWorld(mirrored), m.ZWrite, m.ZTest, m.Shimmer, m.AlphaFlags, false, morphTargets, SurfaceForm.None, each, false, false);

    // an effect mesh's shader: its _HO technique's (EffectMesh.Ho), else the standard one
    static Shader ShaderOf(EffectMesh em, bool add, bool mirrored, int morphTargets, bool each = false)
    {
        bool flip = !each && FlipForm(em);
        var f = FormOf(em.Mesh, mirrored, morphTargets, each) with { Ho = em.Ho, Add = add, Surface = SurfaceFormOf(em), Flip = flip };
        return formShaders.TryGetValue(f, out var s) ? s : formShaders[f] = MakeShaderOf(em, add, mirrored, morphTargets, each, flip);
    }

    static Shader MakeShaderOf(EffectMesh em, bool add, bool mirrored, int morphTargets, bool each, bool flip) => em.Ho is { } h
        ? HoShader(h, RenderModes(em.Mesh, mirrored), false, BlendOn(em.Mesh.AlphaFlags), add, Unweighted(em.Mesh.AlphaFlags), morphTargets, each)
        : MeshShader(em.Mesh, add, mirrored, morphTargets, SurfaceFormOf(em), each, flip);

    static bool BlendOn(int alphaFlags) => alphaFlags >= 0 && (alphaFlags & 1) != 0;

    // a mesh that blends over ONE, and the offset targets its morph moves in the vertex shader (0: none, or more than it can take)
    static bool Adds(ModelMesh m) => BlendOn(m.AlphaFlags) && DestOne(m.AlphaFlags);
    static int MorphTargetsOf(EffectMesh em) => em.Morph is { } mo && mo.Anim.Count <= ModelBuilder.EffectMorphTargets ? mo.Anim.Count : 0;

    /// <summary>On the worker that read <paramref name="scene"/>: the shaders an instance of it draws with
    /// (<see cref="ShaderOf"/>, <see cref="MaskShader"/>, <see cref="PartShader"/>), translated
    /// (<see cref="ShaderStore.Ready"/>), so that the main thread's materials take them at no cost, and their pipelines compiled.</summary>
    /// <param name="straight">the forms of an upright placement</param>
    /// <param name="turned">those of a mirrored one, for an effect that is turned along a hit's direction (<see cref="EffectPreload.Turned"/>)</param>
    /// <param name="leads">one that can play as a leader for its copies too (EffectInstance.Shared.cs), in materials of its own</param>
    internal static void ReadyShaders(EffectScene scene, bool casts = false, bool straight = true, bool turned = false, bool leads = false)
    {
        if (scene == null || !EngineCalls.Enter()) return;
        var draws = new List<(Shader, ulong)>();
        try
        {
            void Take(Shader s, ulong format)
            {
                ShaderStore.Ready(s);
                if (!draws.Contains((s, format))) draws.Add((s, format));
            }
            if (straight) FormsOf(scene, false, SoftParticles, casts, Take, true, leads);
            if (turned) FormsOf(scene, true, SoftParticles, casts, Take, true, leads);
        }
        finally { EngineCalls.Leave(); }
        ModelBuilder.ReadyDraws(draws);
    }

    /// <summary>The forms an instance of <paramref name="scene"/> draws in, each with its vertex format: every mesh's own, its
    /// glow mask's and its shadow twin's, and every particle system's. Any thread. The list of all forms is made from it too
    /// (<see cref="ShaderFormList"/>).</summary>
    /// <param name="mirrored">under a mirrored world, whose culled side is the other one</param>
    /// <param name="soft">with the option <see cref="SoftParticles"/> follows</param>
    /// <param name="casts">with the shadow twins of <see cref="CastShadows"/></param>
    /// <param name="played">of an effect that is played, whose copies draw an ordinary mesh through one material
    /// (<see cref="DrawsSame"/>); without, one placed in the field</param>
    /// <param name="leads">with <paramref name="played"/>: a leader's as well, which has materials of its own</param>
    internal static void FormsOf(EffectScene scene, bool mirrored, bool soft, bool casts, Action<Shader, ulong> take, bool played = false, bool leads = false)
    {
        void Mesh(EffectMesh em)
        {
            if (em?.Mesh == null) return;
            int morphs = MorphTargetsOf(em);
            ulong format = ModelBuilder.FormOf(em.Mesh, uv2: true, vertexColor: em.Ho?.VertexColor ?? em.VertexColors.Any, effectMorphs: morphs);
            bool same = played && DrawsSame(em);
            if (same) Draws(true);
            if (!same || leads) Draws(EachOwn(em));
            void Draws(bool each)
            {
                take(ShaderOf(em, Adds(em.Mesh), mirrored, morphs, each), format);
                if (GlowPass.InFields && em.GlowMask) take(MaskShader(em.Mesh, mirrored, morphs, each, FlipForm(em)), format);
            }
            if (casts && Casts(em)) take(CasterShader(CullMode(em.Mesh.Cull.UnderWorld(mirrored)), AlphaTest(em.Mesh.AlphaFlags) >= 0 && em.Mesh.Textures.ContainsKey("base"), morphs), format);
        }
        foreach (var em in scene.Meshes) Mesh(em);
        foreach (var d in scene.Systems)
        {
            // a mesh particle system's masters are among the meshes
            if (d.Emitters.Count > 0 && !d.MeshParticles) take(PartShader(d, mirrored, soft), QuadFormat);
        }
    }

    // a QuadMesh's vertex format (every PrimitiveMesh's)
    internal const ulong QuadFormat = (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion | (ulong)(Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatNormal
        | Mesh.ArrayFormat.FormatTangent | Mesh.ArrayFormat.FormatTexUV | Mesh.ArrayFormat.FormatIndex);

    // The blend of an effect block's NiAlphaProperty as the renderer hands its factors to D3D (NiDX9RenderState::ApplyAlpha,
    // NiDX9RenderState.cpp:450-464; ModelMesh.Blend): a source over ONE adds src * a (blend_add); ONE / ONE (Unweighted,
    // source factor 0 in flag bits 1-4) adds the colour as it is, whatever its opacity: blend_premul_alpha (src + dst *
    // (1 - ALPHA)) with the alpha out at 0, as the character meshes' ONE form (ModelBuilder.CharacterForm). The fireworks'
    // streaks and flares (flags 4097) fade their key alpha to 0 over the life with the colour still lit: weighted by it,
    // they drew a faint sparkle in place of the starburst.
    static bool Unweighted(int alphaFlags) => BlendForms.Of(alphaFlags) == BlendForm.AddUnweighted;
    const string AlphaOut = "    ALPHA = clamp(a, 0.0, 1.0);\n}";
    // The alpha test (AlphaTestCode) in a mesh or quad shader (its marks filled but BLEND): the fragment is discarded where
    // the test fails on its opacity, in every blend form, as D3D runs the test from the same NiAlphaProperty whatever the
    // blend (NiDX9RenderState::ApplyAlpha, NiDX9RenderState.cpp:450-475), and a dropped fragment writes neither colour nor
    // depth. Drawn unweighted (WithBlend's ONE / ONE form) a fragment it drops would add its full colour: the ONE / ONE
    // meshes with the test on (flags 4609 / 12801: Bg/Common/Eff_Co_LapentaLight_01.nif, the blue luke attack foot and
    // bcast effects, material alpha 0 or texture alpha gates) drew planes the client leaves out. Weighted (blend_add,
    // blend_mix) it drew its faint part under a threshold above 0 (the Henesys fountain's spray, GREATER 125; 20-60
    // weighted blocks a data set), and a block writing depth (ZWrite) wrote it where nothing was drawn.
    static string WithAlphaTest(string code)
    {
        if (!code.Contains(AlphaOut) || !code.Contains("void fragment() {")) throw new InvalidOperationException("the effect shader lost its fragment or alpha out");
        return code.Replace("void fragment() {", AlphaTestCode + "\nvoid fragment() {").Replace(AlphaOut, "    if (!alpha_pass(a)) discard;\n" + AlphaOut);
    }
    static string WithBlend(string code, bool add, bool unweighted)
    {
        if (!code.Contains(AlphaOut)) throw new InvalidOperationException("the effect shader lost its alpha out");
        if (unweighted)
            return code.Replace("BLEND", "blend_premul_alpha").Replace(AlphaOut, "    float fx_oa = ms2_fx_owner_alpha();\n    if (fx_oa <= 0.001) discard;\n    ALBEDO *= fx_oa;\n    ALPHA = 0.0;\n}");
        if (add)
            return code.Replace("BLEND", "blend_add").Replace(AlphaOut, "    float fx_oa = ms2_fx_owner_alpha();\n    if (fx_oa <= 0.001) discard;\n    ALBEDO *= fx_oa;\n    ALPHA = clamp(a, 0.0, 1.0);\n}");
        return code.Replace("BLEND", "blend_mix").Replace(AlphaOut, "    float fx_oa = ms2_fx_owner_alpha();\n    if (fx_oa <= 0.001) discard;\n    ALPHA = clamp(a, 0.0, 1.0) * fx_oa;\n}");
    }

    // The glow mask an effect mesh draws into the glow target (GlowPass), the client's MS2GlowMaterial over the same mesh:
    // rgb = the glow map's alpha, times the detail map's alpha with a detail map (HandleGlowColor @0x1427761b0), lerped
    // to the height fog colour by the height fog share (MS2GlowMaterial_ps_3_0_DX9.cache @0x8c / @0x327; the depth fog is
    // off); alpha = the base map's alpha times the material (or vertex) alpha, without the detail alpha the colour pass's
    // MS2StandardMaterial takes. The healing pillar's column and ring masks read so in the client's capture: PS 0x3c9ac3f0
    // `oC0.w = Base.a * v0.w; oC0.rgb = lerp(c0, Detail.a * Glow.a, fog)` and PS 0x3c9dcc30 `oC0.rgb = Glow.a`. The draw
    // keeps the colour pass's blend, z and cull states and samplers (MS2MaterialSwapProcessor swaps the material only).
    // No depth fog and no lights; unshaded, the target keeps the value as written (field_glow).
    static readonly string MaskCode = @"shader_type spatial;
render_mode unshaded, MESHSTATE, MASKBLEND;
uniform sampler2D tex : repeat_enable, filter_linear_mipmap;
uniform bool has_tex = true;
uniform sampler2D glow_tex : repeat_enable, filter_linear_mipmap;
uniform sampler2D detail_tex : repeat_enable, filter_linear_mipmap;
uniform bool has_detail = false;
uniform vec3 detail_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 detail_r1 = vec3(0.0, 1.0, 0.0);
uniform bool detail_uv2 = false;
uniform int detail_clamp = 0;
uniform vec3 base_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 base_r1 = vec3(0.0, 1.0, 0.0);
uniform vec3 glow_r0 = vec3(1.0, 0.0, 0.0);
uniform vec3 glow_r1 = vec3(0.0, 1.0, 0.0);
uniform bool base_uv2 = false;
uniform bool glow_uv2 = false;
uniform int base_clamp = 0;
uniform int glow_clamp = 0;
uniform int base_filter = 1;
uniform int glow_filter = 1;
uniform int detail_filter = 1;
uniform float alpha = 1.0;
uniform bool vc_opacity = false;
global uniform vec4 ms2_fx_opacity;
uniform int fx_opacity_group = 0;
float ms2_fx_owner_alpha() {
    if (fx_opacity_group == 1) return ms2_fx_opacity.x;
    if (fx_opacity_group == 2) return ms2_fx_opacity.y;
    if (fx_opacity_group == 3) return ms2_fx_opacity.z;
    if (fx_opacity_group == 4) return ms2_fx_opacity.w;
    return 1.0;
}
global uniform vec3 ms2_hfog_color;
global uniform vec3 ms2_hfog;
varying vec3 fog_world;
MORPHDECL
void vertex() { MORPHVERT fog_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
MAPDECL
void fragment() {
    float fx_oa = ms2_fx_owner_alpha();
    if (fx_oa <= 0.001) discard;
    MASKALPHA
    float g = map_tex(glow_tex, map_uv(glow_uv2 ? UV2 : UV, glow_r0, glow_r1), glow_clamp, glow_filter).a * fx_oa;
    if (has_detail) g *= map_tex(detail_tex, map_uv(detail_uv2 ? UV2 : UV, detail_r0, detail_r1), detail_clamp, detail_filter).a;
    float hf = ms2_hfog.z;
    if (fog_world.y > ms2_hfog.x) {
        hf = 0.0;
    } else if (fog_world.y > ms2_hfog.y) {
        hf = ms2_hfog.z * (1.0 - (fog_world.y - ms2_hfog.y) / (ms2_hfog.x - ms2_hfog.y));
    }
    ALBEDO = mix(vec3(g), ms2_hfog_color, hf);
}";
    static readonly ShaderStore maskShaders = new();

    // the mask shader for a mesh's render modes: blend_mix with the opacity for a SRCALPHA / INVSRCALPHA mesh, no blend for an opaque one
    static Shader MaskShader(ModelMesh m, bool mirrored, int morphTargets, bool each = false, bool flip = false)
    {
        var f = FormOf(m, mirrored, morphTargets, each) with { Mask = true, Flip = flip };
        return formShaders.TryGetValue(f, out var s) ? s : formShaders[f] = MaskShader(RenderModes(m, mirrored), BlendOn(m.AlphaFlags), morphTargets, each, flip);
    }

    static Shader MaskShader(string state, bool blend, int morphTargets, bool each, bool flip = false)
    {
        string key = state + (blend ? " mix" : " opaque") + (morphTargets > 0 ? " morph" + morphTargets : "") + (each ? EachName : "") + (flip ? FlipName : "");
        return maskShaders.Of(key, (state, blend, morphTargets, each, flip), static f => ShaderStore.OnLayer(new Shader { Code = WithFlip(WithEach(MaskFormCode(f.state, f.blend, f.morphTargets), f.each), f.flip) }, GlowPass.Bit));
    }

    /// <summary>The code of an effect mesh's glow mask shader form (<see cref="MaskShader"/>).</summary>
    static string MaskFormCode(string state, bool blend, int morphTargets) => MaskFormCode(MaskCode, state, blend, morphTargets);
    static string MaskFormCode(string source, string state, bool blend, int morphTargets) =>
        WithMorph(source.Replace("MAPDECL", MapDecl), morphTargets).Replace("MESHSTATE", state)
            .Replace(", MASKBLEND", blend ? ", blend_mix" : "")
            .Replace("MASKALPHA", blend ? "ALPHA = clamp((has_tex ? map_tex(tex, map_uv(base_uv2 ? UV2 : UV, base_r0, base_r1), base_clamp, base_filter).a : 1.0) * (vc_opacity ? COLOR.a : alpha), 0.0, 1.0) * fx_oa;" + (state.Contains(NoDepthWrite) ? "\n    if (block_clear(ALPHA)) discard;" : "") : "");

    /// <summary>
    /// Every shader form the effect meshes and particle systems can be drawn in, by the code the builders above make (the
    /// real compile check, ShaderCompileCheck): the mesh, quad, glow mask and _HO technique shaders over every render mode
    /// <see cref="RenderModes"/> gives (cull side, z write, z test), every blend, the shimmer forms and every morph target count.
    /// </summary>
    internal static IEnumerable<(string Name, string Code)> ShaderForms()
    {
        var culls = Culls;
        var states = RenderModeStates().ToList();
        var blends = Blends;
        for (int morph = 0; morph <= MorphTerms.Length; morph++)
        {
            foreach (var st in states)
            {
                foreach (var (bn, add, one) in blends)
                    foreach (var surface in Enum.GetValues<SurfaceForm>())
                        yield return ($"effect mesh{SurfaceName(surface)} [{st}] {bn} morph{morph}", MeshFormCode(st, add, one, morph, surface));
                yield return ($"effect mask [{st}] opaque morph{morph}", MaskFormCode(st, false, morph));
                yield return ($"effect mask [{st}] mix morph{morph}", MaskFormCode(st, true, morph));
                if (morph > 0) continue;
                foreach (var (bn, add, one) in blends) yield return ($"effect mesh [{st}] {bn} morph0{EachName}", WithEach(MeshFormCode(st, add, one, 0, SurfaceForm.None), true));
                yield return ($"effect mask [{st}] opaque morph0{EachName}", WithEach(MaskFormCode(st, false, 0), true));
                yield return ($"effect mask [{st}] mix morph0{EachName}", WithEach(MaskFormCode(st, true, 0), true));
                foreach (var (bn, add, one) in blends) yield return ($"effect mesh [{st}] {bn} morph0{FlipName}", WithFlip(MeshFormCode(st, add, one, 0, SurfaceForm.None), true));
                yield return ($"effect mask [{st}] opaque morph0{FlipName}", WithFlip(MaskFormCode(st, false, 0), true));
                yield return ($"effect mask [{st}] mix morph0{FlipName}", WithFlip(MaskFormCode(st, true, 0), true));
            }
            foreach (var c in culls)
                foreach (var surface in Enum.GetValues<SurfaceForm>().Where(f => f != SurfaceForm.Character))   // a shimmer block has no character material
                    yield return ($"effect mesh shimmer{SurfaceName(surface)} [{c}] morph{morph}", MeshShimmerFormCode(c + ", depth_draw_never, fog_disabled", morph, surface));
            if (morph == 0)
                foreach (var c in culls) yield return ($"effect mesh shimmer [{c}] morph0{EachName}", WithEach(MeshShimmerFormCode(c + ", depth_draw_never, fog_disabled", 0, SurfaceForm.None), true));
        }
        foreach (var c in culls)
        {
            foreach (var (bn, add, one) in blends)
                foreach (var form in Enum.GetValues<QuadForm>())
                    yield return ($"effect quad [{c}] {bn}{(form == QuadForm.Plain ? "" : " " + form)}", PartFormCode(c, false, add, one, form));
            yield return ($"effect quad shimmer [{c}]", PartFormCode(c, true, false, false));
        }
        foreach (var f in CasterForms()) yield return f;
        foreach (var f in CopyShaderForms()) yield return f;
        foreach (var h in HoTechnique.All)
            foreach (var particle in new[] { false, true })
            {
                // a mesh's morph target count is the number of its morph's deltas (MorphTargets, 1-4); a particle system's quad
                // shader (PartShader) is always built without morph targets
                var hoStates = particle ? culls.Select(c => c + ", depth_draw_never").ToList() : states;
                foreach (var st in hoStates)
                    foreach (var morph in particle ? new[] { 0 } : Enumerable.Range(0, MorphTerms.Length + 1))
                    {
                        if (!particle && morph == 0)
                        {
                            yield return ($"effect ho {h.Name} [{st}] opaque morph0{EachName}", WithEach(HoFormCode(h, st, false, false, false, false, 0), true));
                            foreach (var (bn, add, one) in blends)
                                yield return ($"effect ho {h.Name} [{st}] {bn} morph0{EachName}", WithEach(HoFormCode(h, st, false, true, add, one, 0), true));
                        }
                        yield return ($"effect ho {h.Name} {(particle ? "particle " : "")}[{st}] opaque morph{morph}", HoFormCode(h, st, particle, false, false, false, morph));
                        foreach (var (bn, add, one) in blends)
                            yield return ($"effect ho {h.Name} {(particle ? "particle " : "")}[{st}] {bn} morph{morph}", HoFormCode(h, st, particle, true, add, one, morph));
                    }
            }
    }

    /// <summary>An effect mesh with a glow map joins the glow pass as a field mesh does (ModelBuilder.AddGlowTwin): a twin
    /// under its node on the glow layer, drawing the glow mask (MaskCode) with the colour pass's maps, transforms and opacity.
    /// The meshes are the client's glow-click ones (EffectMesh.GlowMask), shimmer meshes too (GitHub issue #191): the glow click
    /// walks the visible array through NiShaderSortProcessor (SetUseMS2List(0), CreateGlowClick @0x1416a92e0,
    /// postprocessingservice.cpp:2834; MS2MaterialSwapProcessor::PreRenderProcessList @0x1414cfc00,
    /// ms2materialswapprocessor.cpp:79-90), and only MS2RenderListProcessor leaves shimmer objects out
    /// (ms2renderlistprocessor.cpp:198, :693). The capture draws Magic Armor's shimmer sphere into the glow target as it does
    /// the hex sphere, with the same pixel shader; the shimmer option does not switch it (SetShimmer only switches click 6 and
    /// step 12, gameoptionstruct.cpp:2095-2108). The particle systems never join: the client's
    /// NiPSParticleSystem::LoadBinary sets NiAVObject flag 0x400 on every system it streams (exe 0x141e9b64e), and the
    /// glow-click predicate turns 0x400 objects away first (FUN_1414cffc0 through FUN_14098dfc0,
    /// ms2materialswapprocessor.cpp:158-170). A mesh particle's clones do join: the swap runs on each object of the visible
    /// array (MS2MaterialSwapProcessor, ms2materialswapprocessor.cpp:100-115), where the clones stand as their own meshes
    /// (the particle container's OnVisible, NiPSMeshParticleSystem.cpp:459-463), copies of a master (Clone, :223, :263) that
    /// is a plain mesh without flag 0x400. <paramref name="shared"/> is the mask material of a clone sharing its colour
    /// material (SharedMat); the twin then draws through it and sets nothing on it. Returns the twin's material, or null.</summary>
    ShaderMaterial GlowTwin(MeshState ms, ShaderMaterial shared = null)
    {
        var m = ms.Def.Mesh;
        if (!GlowPass.Wanted || !ms.Def.GlowMask || mb.Texture(m.Textures["glow"]) == null) return null;
        var gm = shared;
        if (gm == null)
        {
            gm = Own(new ShaderMaterial { Shader = ms.Copy != CopyForm.Still ? CopyMaskShader(m, ms.Copy == CopyForm.Skin) : MaskShader(m, mirrored, ms.MorphTargets, ms.Each != null, ms.Flip), RenderPriority = ms.Mat.RenderPriority });
            foreach (var name in MaterialCopy.UniformNames(gm.Shader))
            {
                using var v = ms.Mat.GetShaderParameter(name);   // a texture's Variant is tracked: disposed, not left to the finalizer
                if (v.VariantType != Variant.Type.Nil) gm.SetShaderParameter(name, v);
            }
        }
        ms.Glow = gm;
        var twin = Own(new MeshInstance3D { Mesh = ms.Node.Mesh, MaterialOverride = gm, Name = NodeName(ms.Def.Mesh.Name ?? "mesh", "_glow"), Layers = GlowPass.Bit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (ms.Node.Skin != null) { twin.Skin = ms.Node.Skin; twin.Skeleton = TwinBones; }   // drawn on the same bones (FollowBones)
        ms.Node.AddChild(twin);
        ms.Twin = twin;
        glows = true;
        GlowPass.Stir();
        if (ms.Each != null) ms.TwinAt3D = twin.GetInstance();
        Draw(ms);
        return gm;
    }

    static readonly string[] MorphTerms = { "morph_w.x * CUSTOM0.xyz", "morph_w.y * CUSTOM1.xyz", "morph_w.z * CUSTOM2.xyz", "morph_w.w * CUSTOM3.xyz" };

    // NiMorphingKernel (NiMorphingKernel.cpp:30-40) for relative targets: target 0 (VERTEX) plus each weighted offset
    static string WithMorph(string code, int targets) => targets == 0
        ? code.Replace("MORPHDECL", "").Replace("MORPHVERT", "")
        : code.Replace("MORPHDECL", "uniform vec4 morph_w = vec4(0.0);")
              .Replace("MORPHVERT", "VERTEX += " + string.Join(" + ", MorphTerms.Take(targets)) + ";");

    static float Rad(float x) => x;

    /// <summary>What a scene's nodes and systems give every effect of it, worked out for the first one and read only.</summary>
    sealed class Still
    {
        public readonly Transform3D[] Rest; public readonly Basis[] RestBasis; public readonly float[] RestScale;
        public readonly bool[] Dyn; public readonly int[] DynNodes;
        public readonly bool NeedCam, NeedAxes, AnyWorld, VisDyn;

        public Still(EffectScene scene)
        {
            int count = scene.Nodes.Count;
            Rest = new Transform3D[count]; RestBasis = new Basis[count]; RestScale = new float[count];
            for (int i = 0; i < count; i++)
            {
                Rest[i] = ModelBuilder.ToGodot(scene.Nodes[i].Local);
                // a nif node whose stored transform is not finite (the pink bean guitar's play effect has one) keeps it: a NaN matrix draws
                // nothing, and Basis.Scale throws on it, so its rest basis and scale are taken without that call (the stored S for the scale)
                if (Rest[i].IsFinite()) { RestBasis[i] = Rest[i].Basis.Orthonormalized(); RestScale[i] = Rest[i].Basis.Scale.X; }
                else { RestBasis[i] = Rest[i].Basis; RestScale[i] = (float)scene.Nodes[i].Local.S; }
            }
            var dyn = new bool?[count];
            bool Moves(int i) => i >= 0 && (dyn[i] ??= scene.Nodes[i].Anim != null || scene.Nodes[i].Billboard || Moves(scene.Nodes[i].Parent));
            Dyn = Enumerable.Range(0, count).Select(Moves).ToArray();
            DynNodes = Enumerable.Range(0, count).Where(i => Dyn[i]).ToArray();
            NeedCam = scene.Nodes.Any(n => n.Billboard) || scene.Systems.Any(d => d.Emitters.Count > 0 && !d.MeshParticles);
            NeedAxes = scene.Systems.Any(d => d.Aligned || (d.MeshParticles && d.WorldSpace));
            AnyWorld = scene.Systems.Any(d => d.WorldSpace && d.Emitters.Count > 0);
            VisDyn = scene.Nodes.Any(n => n.Vis != null);
        }
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EffectScene, Still> stills = new();

    /// <param name="useLighting">The part's &lt;attachInfo useLighting&gt; (EffectPart.UseLighting): false draws every block
    /// unlit (EffectMesh.PartLightForm).</param>
    /// <param name="effectLod">The effect is a CNifEffect (an effect part of type nif): its model's Eff_LOD tags cull the nodes
    /// above the effect step (<see cref="EffectLod"/>) when it is made, and again when the step changes if its duration is still 0
    /// after the nif's controller time was taken (CNifEffect::vfunc_3 :739-744, vfunc_9 :856-859). Map effects and the other scene
    /// effects do not walk the tags.</param>
    /// <param name="partDuration0">The part's own duration is 0 (<paramref name="duration"/> may be a stand-in for it).</param>
    /// <param name="cycleLit">Lit by the day and night cycle's hour as the field around it (the field's placed effects and its
    /// weather); otherwise the effect keeps the field's own light colours while the cycle runs (LightDecl).</param>
    /// <param name="danger">Enemy danger marker (RegionSkills telegraph or enemy-owned cast effect, OwnerKind 5/6): sets
    /// the shader's <c>cb_danger</c> parameter once so colour-blind presets remap it live via <c>ms2_cb_mode</c>.</param>
    /// <param name="opacityGroup">Party / other-player opacity group (<see cref="EffectOpacityOptions"/>): sets the shader's
    /// <c>fx_opacity_group</c> parameter once so <c>ms2_fx_opacity</c> dims it live without extra materials.</param>
    /// <param name="only">The first and the end of the scene's meshes this instance has, null for all: one that is drawn once to be made
    /// ready (<see cref="EffectPreload"/>) is made in parts. The lines and particles are with the first.</param>
    public EffectInstance(EffectScene scene, ModelBuilder mb, float duration, int seed, bool useLighting = true, bool effectLod = false, bool partDuration0 = false, bool cycleLit = false, bool danger = false, EffectOpacityGroup opacityGroup = EffectOpacityGroup.Full, bool leads = false, (int From, int End)? only = null)
    {
        this.scene = scene; this.mb = mb; this.useLighting = useLighting; this.cycleLit = cycleLit; this.danger = danger; this.opacityGroup = opacityGroup; this.leads = leads; rng = new Random(seed); turbulence = ParticleForces.RandomState(seed);
        AddChild(z);
        try
        {
            world = new Transform3D[scene.Nodes.Count]; done = new bool[scene.Nodes.Count];
            hidden = new bool[scene.Nodes.Count]; hidDone = new bool[scene.Nodes.Count];
            if (effectLod && scene.AnyLod) { lodCulled = new bool[scene.Nodes.Count]; ApplyLod(); }
            SetLife(duration, partDuration0);
            var still = stills.GetValue(scene, static s => new Still(s));
            rest = still.Rest; restBasis = still.RestBasis; restScale = still.RestScale;
            dynNodes = still.DynNodes;
            needCam = still.NeedCam; needAxes = still.NeedAxes; anyWorld = still.AnyWorld; visDyn = still.VisDyn;
            // every skinned emitter source's matrix cache is made here: an emitter with several refs picks one per particle, so
            // a ref first picked late would otherwise make its cache (and grow the table) inside a frame
            foreach (var d in scene.Systems)
                foreach (var e in d.Emitters)
                    if (e.MeshSources != null)
                        foreach (var s in e.MeshSources)
                            if (s is { Skinned: true } && !(skinCaches ??= new()).ContainsKey(s))
                            {
                                var c = new SkinCache { Bones = new NMatrix[s.BoneNodes.Length], BoneStamp = new int[s.BoneNodes.Length] };
                                Array.Fill(c.BoneStamp, -1);
                                skinCaches[s] = c;
                            }
            Build(still, only);
        }
        catch { Abandoned(); throw; }
    }

    /// <summary>The effect's meshes, lines and particle systems, as they stand at time 0.</summary>
    void Build(Still still, (int From, int End)? only)
    {
        bool Dyn(int i) => i >= 0 && still.Dyn[i];
        for (int at = only?.From ?? 0, end = Math.Min(only?.End ?? int.MaxValue, scene.Meshes.Count); at < end; at++)
        {
            var em = scene.Meshes[at];
            // a master particle's meshes are drawn only as the particles' clones (EffectMesh.Master, DrawClones)
            if (em.Master) continue;
            bool follow = FollowsBones(em, Dyn, out bool moving);
            bool same = !leads && !cycleLit && DrawsSame(em);
            var ms = same ? BuildSame(em, follow) : BuildMeshState(em, null, follow);
            KeyOf(ms, false);
            ms.Static = !Dyn(em.Node) && !moving;
            ms.Node.Visible = false;              // shown by the first Place
            if (follow && !leads)
            {
                FollowBones(ms);
                ms.SkinDyn = new bool[em.SkinNodes.Length];
                for (int k = 0; k < ms.SkinDyn.Length; k++) ms.SkinDyn[k] = Dyn(em.SkinNodes[k]);
                z.AddChild(ms.Skel);
            }
            else z.AddChild(ms.Node);
            if (same) StartSame(ms);
            else GlowTwin(ms);
            meshes.Add(ms);
            joining = null;
        }
        // a line list mesh (EffectScene.Lines: a portal's proxy outline) draws as the field draws one
        // (ModelBuilder.BuildLineMesh), at its node's rest place. STILL-OPEN: a line mesh under a keyed, billboard or
        // culled node keeps that rest place; the two placed (the portal models spotlight.nif and triggerproxy_sound.nif) have
        // none, only unplaced tool models do (billboard: ambientlight.nif, pointlight.nif, selectgizmo.nif)
        bool first = only is not { From: > 0 };
        foreach (var (lm, node) in scene.Lines)
        {
            if (!first) break;
            var w = Transform3D.Identity;
            for (int k = node; k >= 0; k = scene.Nodes[k].Parent) w = rest[k] * w;
            var lines = builtLines.GetValue(lm, ModelBuilder.BuildLineMesh);   // before the node: nobody would own the node of a mesh that fails
            z.AddChild(Own(new MeshInstance3D { Mesh = lines, Transform = w, Name = NodeName(lm.Name ?? "lines", "_lines"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }));
        }
        foreach (var d in scene.Systems)
        {
            if (!first) break;
            if (d.Emitters.Count == 0) continue;
            var ps = new PSys { Def = d, FollowNode = !d.WorldSpace && Dyn(d.Node) };
            int n = d.MaxParticles;
            ps.Pos = new Vector3[n]; ps.Vel = new Vector3[n]; ps.Age = new float[n]; ps.Life = new float[n]; ps.Size = new float[n]; ps.Rot = new float[n]; ps.RotSpeed = new float[n]; ps.Variance = new float[n]; ps.Tex = new AlignedQuad.TexAnim(d);
            ps.Accum = new double[d.Emitters.Count];
            int nc = 0;
            foreach (var c in d.ColliderList) if (c.Active) nc++;
            if (nc > 0) { ps.Colliders = new ParticleColliders.Collider[nc]; ps.Tried = new int[nc]; }
            if (d.MeshParticles) { SetupClones(ps); systems.Add(ps); continue; }
            // the quads draw through the system's _HO technique (EffectMesh.Ho on Material), else the standard shader
            var ho = d.Material.Ho;
            var mat = Own(new ShaderMaterial { Shader = PartShader(d, mirrored) });
            if (danger) mat.SetShaderParameter(FxParam.CbDanger, true);
            if (opacityGroup != EffectOpacityGroup.Full) mat.SetShaderParameter(FxParam.OpacityGroup, (int)opacityGroup);
            if (d.Material.Mesh.NoFog) mat.SetShaderParameter(FxParam.NoFog, true);
            // a SORTING_OFF system (an NiSortAdjustNode above it, ReadDrawState) goes to the no-sort list with the meshes
            // (BuildMeshState); the others are keyed in the alpha list by their bound (QuadBound)
            if (d.Material.Mesh.NoSort) mat.RenderPriority = NoSortPriority;
            ps.Keyed = !d.Material.Mesh.NoSort && !d.Material.Mesh.Shimmer && d.Material.Mesh.Blend != BlendForm.Opaque
                       && (d.HasBoundUpdater || d.Bound != null);
            var tex = d.Texture != null ? mb.Texture(d.Texture) : null;
            if (ps.Tex.On) Start(mat, FxParam.Frames, new Vector2(d.FramesAcross, d.FramesDown), Vector2.One);
            ps.Mat = mat;
            // the base and detail maps' transforms and clamp modes (ParticleSystemDef.Material's Maps; ReadSystem)
            var pm = d.Material.Mesh;
            var baseMap = pm.Maps.GetValueOrDefault("base") ?? pm.Maps.Values.Where(x => x.ShaderIndex >= 0 && x.File == d.Texture).OrderBy(x => x.ShaderIndex).FirstOrDefault();
            // the base map's Maps key, for the uv and flip controllers naming it (AnimateUv, FlipParam)
            string baseKey = pm.Maps.ContainsKey("base") ? "base" : baseMap != null ? pm.Maps.First(kv => kv.Value == baseMap).Key : "base";
            if (ho != null)
            {
                ps.Shading = new MeshState { Def = d.Material, Mat = mat, Ho = ho, Base = tex, BaseKey = baseKey, BaseMap = baseMap };
                HoSetup(ps.Shading, pm);
            }
            else
            {
                Start(mat, FxParam.HasTex, tex != null, true);
                if (DestOne(d.AlphaFlags)) mat.SetShaderParameter(FxParam.HeightFog, false);
                if (tex != null) SetTexture(mat, FxParam.Tex, tex);
                var detailMap = pm.Maps.GetValueOrDefault("detail");
                var glowMap = pm.Maps.GetValueOrDefault("glow");
                // A glow flipbook whose static texture is missing still binds its first frame, as on the mesh path.
                var gtex = MapTexture(d.Material, "glow");
                if (gtex == null) glowMap = null;
                else
                {
                    mat.SetShaderParameter(FxParam.HasGlow, true); SetTexture(mat, FxParam.GlowTex, gtex); MapModes(mat, glowMap, FxParam.GlowClamp, FxParam.GlowFilter);
                    if (d.Material.GlowScale != 1f) mat.SetShaderParameter(FxParam.GlowScale, d.Material.GlowScale);
                }
                var dtex = detailMap?.File != null ? mb.Texture(detailMap.File) : null;
                if (dtex == null) detailMap = null;
                else { mat.SetShaderParameter(FxParam.HasDetail, true); SetTexture(mat, FxParam.DetailTex, dtex); if (d.DetailOpacity) mat.SetShaderParameter(FxParam.DetailOpacity, true); }
                // the dark and decal maps on the quad's one texture coordinate, as the detail and glow maps
                var darkMap = pm.Maps.GetValueOrDefault("dark");
                var ktex = darkMap?.File != null && !pm.Shimmer ? mb.Texture(darkMap.File) : null;   // not under MS2ShimmerMaterial, as the meshes
                if (ktex == null) darkMap = null;
                else { mat.SetShaderParameter(FxParam.HasDark, true); SetTexture(mat, FxParam.DarkTex, ktex); MapModes(mat, darkMap, FxParam.DarkClamp, FxParam.DarkFilter); }
                var decalMap = pm.Maps.GetValueOrDefault("decal0");
                var ctex = decalMap?.File != null ? mb.Texture(decalMap.File) : null;
                if (ctex == null) decalMap = null;
                else { mat.SetShaderParameter(FxParam.HasDecal, true); SetTexture(mat, FxParam.DecalTex, ctex); MapModes(mat, decalMap, FxParam.DecalClamp, FxParam.DecalFilter); }
                if (baseMap != null) MapModes(mat, baseMap, FxParam.BaseClamp, FxParam.BaseFilter);
                if (detailMap != null) MapModes(mat, detailMap, FxParam.DetailClamp, FxParam.DetailFilter);
                // The quads are drawn through the material the system block names (most name MS2StandardMaterial), or the
                // renderer's default NiStandardMaterial when it names none (NiRenderer::NiRenderer, NiRenderer.cpp:49-54; nothing in
                // the client calls SetDefaultMaterial; ParticleSystemDef.DetailOpacity), or MS2AlphaBoostMaterial in their place
                // (EffectMesh.AlphaBoost): their colour is the standard material's, as a mesh's: the key colour stands in for the terms of the NiVertexColorProperty mode (EffectMesh.VertexColors;
                // NiStandardMaterial::HandleInitialSpecAmbDiffEmissiveColor, NiStandardMaterial.cpp:4377-4450). Nearly every
                // system is AMB_DIFF with E_A_D (flags 40): the emissive is added to the key colour times the light, so a dark key
                // colour over a dark texture still shows the emissive.
                // SoftParticlesMaterial (three systems name it) fades in front of the scene (SoftParticles); its depth is the
                // object's "SoftDepth" number, else the attribute's default 400 (ms2materiallibrary.cpp:297-307)
                if (SoftParticles && d.Material.SoftParticles && pm.ExtraFloats.TryGetValue("SoftDepth", out float sd)) mat.SetShaderParameter(FxParam.SoftDepth, sd);
                ps.Shading = new MeshState { Def = d.Material, Mat = mat, Base = tex, BaseKey = baseKey, BaseMap = baseMap, GlowMap = glowMap, DetailMap = detailMap, DarkMap = darkMap, DecalMap = decalMap };
                SetRows(ps.Shading, baseMap?.Transform, 0, WriteDefaults);
                SetRows(ps.Shading, glowMap?.Transform, 1, WriteDefaults);
                SetRows(ps.Shading, detailMap?.Transform, 2, WriteDefaults);
                SetRows(ps.Shading, darkMap?.Transform, 4, WriteDefaults);
                SetRows(ps.Shading, decalMap?.Transform, 5, WriteDefaults);
                var vcu = d.Material.VertexColors;
                if (vcu.Emissive) mat.SetShaderParameter(FxParam.VcEmi, true);
                if (vcu.Diffuse) mat.SetShaderParameter(FxParam.VcDif, true);
                if (vcu.Ambient) mat.SetShaderParameter(FxParam.VcAmb, true);
                if (vcu.Opacity) mat.SetShaderParameter(FxParam.VcOpacity, true);
                if (d.Material.AlphaBoost) mat.SetShaderParameter(FxParam.AlphaBoost, true);
                LightSetup(mat, d.Material);
                if (cycleLit) mat.SetShaderParameter(FxParam.CycleLit, true);
                Shade(ps.Shading, 0, false, WriteDefaults);
                Start(mat, FxParam.Alpha, ps.Shading.LastAlpha = (float)d.Material.Opacity(0, false), 1f);
            }
            // the texture transform controllers on the system's maps (NiTextureTransformController::SetInternalMap takes the
            // property's map or shader map at its slot, NiTextureTransformController.inl:37-62, whatever geometry owns the
            // property) and its flipbooks run as a mesh's (AnimateUv, StepFlips; Advance)
            var sh = ps.Shading;
            SetupFlips(sh);
            // The quad's corners sit at +-(right +- up) times the particle size (initial size times the size multiplier):
            // NiPSFacingQuadGeneratorKernel.cpp:127-131, NiPSAlignedQuadGeneratorKernelFF.cpp:145-169. So the quad is 2 x 2
            // and the per-particle basis carries the size (and for aligned quads the speed scale and pivot, AlignedQuad).
            ps.MM = Own(new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = 0, VisibleInstanceCount = 0,
                Mesh = Own(new QuadMesh { Size = new Vector2(2, 2), Material = mat }) });
            ps.Node = Own(new MultiMeshInstance3D { Multimesh = ps.MM, Name = NodeName(d.Name ?? "particles"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            if (d.Material.Mesh.Shimmer)
            {
                // a shimmer system (PartShader): drawn only by ShimmerPass, watched with the culling box (Step)
                ps.Node.Layers = Field.ShimmerLayer;
                ps.Watch = ShimmerPass.Watch(ps.Node, new Aabb(Vector3.Zero, Vector3.One));
                shimmerSystems = true;
            }
            ps.Refused = d.Aligned && !AlignedQuad.ScaleValid(d);     // the generator refuses it (AlignedQuad.ScaleValid)
            z.AddChild(ps.Node);
            systems.Add(ps);
        }
        Advance(0);
        if (leads) { MakeSharedDraws(); StepSharedDraws(); }
    }

    /// <summary>The effect could not be built: nobody gets it, so it goes here, and what it shares with other effects (the
    /// materials, the flipbook frames) is left as when it ends (<see cref="Released"/>).</summary>
    void Abandoned()
    {
        joining?.Leave();
        joining = null;
        foreach (var o in owned) if (o is Node n && n != z && IsInstanceValid(n) && n.GetParent() == null) n.Free();   // made, but not yet among its children; its own go with it
        Free();
    }

    /// <summary>The client removes an effect once the game time passes start + duration (CEffect::vfunc_9, OnTick), with no tail
    /// and no fade: a fade-out runs only when the effect is faded on request. A zero duration takes the longest controller end
    /// time of the loaded nif (CNifEffect::vfunc_3).</summary>
    void SetLife(float duration, bool partDuration0)
    {
        life = emitUntil = duration > 0 ? duration : (float)scene.Duration;
        lodRecheck = lodCulled != null && partDuration0 && scene.Duration <= 1e-6;
    }

    /// <summary>Called in place of QueueFree when the effect's time is over, for an owner that keeps finished effects to play
    /// them again (GroundEffects: a step effect per step). It takes the effect out of the tree; Restart starts it again.</summary>
    public Action<EffectInstance> Release;

    /// <summary>A finished effect, out of the tree, started again as the constructor leaves a new one, after <paramref name="delay"/>
    /// seconds: time 0, no particle and no emitter carry, the meshes placed again by the first step. The caller sets its
    /// Position, Rotation and FileSpace first, as for a new one; entering the tree checks the mirrored side again (_EnterTree).
    /// Its random stream goes on from the last run (a new one would allocate). The materials' parameters are set by the step
    /// at time 0, as their last values are kept beside them (MeshState.Last*), and the particle buffers keep their size. A
    /// mesh-particle system's clones stay in their slots for the next particles there and the first step hides the ones
    /// last shown, as after its reset controller (Advance, DrawClones).</summary>
    public void Restart(float delay)
    {
        if (lodCulled != null) { Array.Clear(lodCulled); lodLevel = 0; ApplyLod(); }   // a new CNifEffect: the walk runs afresh
        bool wasFading = fade.Active || externalAlpha != 1f;
        t = 0; Finished = false; Delay = delay; ParticlesEmitted = 0; haveZg = false; haveAxes = false;
        fade.Reset();
        externalAlpha = 1f;
        FadeCasters(false);
        bird?.Reset();
        worldX = new Vector3(1, 0, 0); worldZ = new Vector3(0, 0, 1);
        if (!shown) { z.Visible = true; shown = true; }
        foreach (var ms in meshes) ms.Placed = false;
        foreach (var ps in systems)
        {
            ps.Count = 0; Array.Clear(ps.Accum); ps.HasBox = false; ps.HaveSys = false; ps.LastScaled = double.NegativeInfinity; ps.HasKey = false; ps.HasCopyKey = false;
        }
        if (wasFading)
        {
            foreach (var ms in meshes) RestoreAlpha(ms);
            foreach (var ps in systems)
            {
                if (ps.Shading != null) RestoreAlpha(ps.Shading);
                if (ps.Clones != null)
                    foreach (var cl in ps.Clones)
                        if (cl != null) foreach (var ms in cl.Meshes) RestoreAlpha(ms);
            }
        }
        Advance(0);
    }

    /// <summary>A standard mesh's material alpha, on its glow twin and for its shadow too; nothing when it is the last one.</summary>
    static void SetAlpha(MeshState ms, float a)
    {
        if (a == ms.LastAlpha) return;
        ms.LastAlpha = a;
        ms.AlphaBehind = true;
        CastByAlpha(ms, a);
        Draw(ms);
        if (ms.AlphaBehind && !Idle(ms)) WriteAlpha(ms);
    }

    static void WriteAlpha(MeshState ms)
    {
        ms.AlphaBehind = false;
        Put(ms, FxParam.Alpha, ms.LastAlpha, true);
    }

    /// <summary>One of the values the controllers move, on the mesh's material, with <paramref name="twin"/> also on its glow
    /// twin's and with <paramref name="caster"/> on its shadow twin's; on the instances of a mesh that shares its material
    /// (<see cref="CloneShare"/>, <see cref="SameDraw"/>; a shadow twin has its own), and nowhere before it has one (<see cref="PutAll"/> writes them all then).</summary>
    static void Put(MeshState ms, StringName name, in Variant v, bool twin = false, bool caster = false)
    {
        if (ms.Each != null)
        {
            if (ms.Node == null) return;
            RenderingServer.InstanceGeometrySetShaderParameter(ms.At3D, name, v);
            if (twin && ms.Twin != null) RenderingServer.InstanceGeometrySetShaderParameter(ms.TwinAt3D, name, v);
            if (caster) ms.Caster?.SetShaderParameter(name, v);
            return;
        }
        ms.Mat.SetShaderParameter(name, v);
        if (twin) ms.Glow?.SetShaderParameter(name, v);
        if (caster) ms.Caster?.SetShaderParameter(name, v);
    }

    /// <summary>The values of a new mesh's instances (Put), as its state has them, where they are not the shader's defaults
    /// (an instance draws with those until the first set).</summary>
    static void PutAll(MeshState ms)
    {
        if (ms.Ho != null)
        {
            Put(ms, FxParam.HoEmi, ms.LastTint);
            if (ms.Ho.Glow) Put(ms, FxParam.HoSpec, ms.LastAmb);
        }
        else
        {
            if (ms.LastAlpha != 1f) Put(ms, FxParam.Alpha, ms.LastAlpha, true);
            if (ms.LastTint != Vector4.One) Put(ms, FxParam.Tint, ms.LastTint);
            if (ms.LastDif != Vector3.One) Put(ms, FxParam.MatDiffuse, ms.LastDif);
            if (ms.LastAmb != Vector3.Zero) Put(ms, FxParam.Ambient, ms.LastAmb);
        }
        for (int k = 0; k < 12; k++)
            if (ms.LastRows[k] != (k % 2 == 0 ? Vector3.Right : Vector3.Up)) Put(ms, RowParam(k), ms.LastRows[k], true);
    }

    /// <summary>The shader's name of row <paramref name="k"/> of <see cref="MeshState.LastRows"/>.</summary>
    static StringName RowParam(int k) => k switch
    {
        0 => FxParam.BaseR0, 1 => FxParam.BaseR1, 2 => FxParam.GlowR0, 3 => FxParam.GlowR1, 4 => FxParam.DetailR0, 5 => FxParam.DetailR1, 6 => FxParam.NormalR0, 7 => FxParam.NormalR1,
        8 => FxParam.DarkR0, 9 => FxParam.DarkR1, 10 => FxParam.DecalR0, 11 => FxParam.DecalR1, 12 => FxParam.GlossR0, _ => FxParam.GlossR1,
    };

    /// <summary>
    /// A standard mesh shows nothing while its material's alpha is 0: the opacity is a product with it, and the blend weights
    /// the colour by the opacity. Not one whose opacity is its vertex colours', one blended ONE / ONE (Unweighted: the colour
    /// as it is), one that writes depth (it hides what is behind it at any opacity), or a haze mesh.
    /// </summary>
    static bool ClearsAtZero(EffectMesh em) =>
        em.Ho == null && !em.VertexColors.Opacity && !em.Mesh.Shimmer && !em.Mesh.ZWrite && !Unweighted(em.Mesh.AlphaFlags);

    static void RestoreAlpha(MeshState ms)
    {
        if (ms.Ho != null) { HoShade(ms, 0, false, true, 1f); return; }
        float a = (float)ms.Def.Opacity(0, false);
        SetAlpha(ms, a);
    }

    /// <summary>Whether a mesh is drawn on a skeleton of its bones (FollowBones): a skin with a moving bone, or a bone posed away from
    /// the held place; a skin whose bones all keep the file's pose and give the held place stays a mesh there.</summary>
    static bool FollowsBones(EffectMesh em, Func<int, bool> dyn, out bool moving)
    {
        moving = false;
        if (em.SkinNodes == null) return false;
        moving = dyn(em.SkinRoot);
        foreach (int n in em.SkinNodes)
            if (moving |= dyn(n)) break;
        return moving || em.SkinPosed;
    }

    /// <summary>The mesh every effect of the scene draws <paramref name="em"/> with (<see cref="builtMeshes"/>, <see cref="builtSkinMeshes"/>).
    /// It has no material: each effect draws it with its own (MaterialOverride), and the character material a mesh gets by
    /// default took most of its build.</summary>
    static ArrayMesh SharedMesh(ModelBuilder mb, EffectMesh em, bool skin, MorphAnim morph) =>
        (skin ? builtSkinMeshes : builtMeshes).GetValue(em, e => mb.BuildMesh(e.Mesh, skin, uv2: true, vertexColor: e.Ho?.VertexColor ?? e.VertexColors.Any, effectMorph: morph, material: false));

    /// <summary>Builds the scene's next shared mesh (from <paramref name="next"/> on) that an effect of it would build, for the
    /// preload, which gives each a step of its own; false when none is left.</summary>
    internal static bool BuildNextMesh(EffectScene scene, ModelBuilder mb, ref int next)
    {
        bool Dyn(int i) { for (; i >= 0; i = scene.Nodes[i].Parent) if (scene.Nodes[i].Anim != null || scene.Nodes[i].Billboard) return true; return false; }
        while (next < scene.Meshes.Count)
        {
            var em = scene.Meshes[next++];
            if (em.Master) continue;
            bool skin = FollowsBones(em, Dyn, out _);
            if ((skin ? builtSkinMeshes : builtMeshes).TryGetValue(em, out _)) continue;
            SharedMesh(mb, em, skin, MorphTargetsOf(em) > 0 ? em.Morph.Anim : null);
            return true;
        }
        return false;
    }

    /// <summary>A mesh's drawn state: its material with the shader parameters at time 0 and its MeshInstance3D (not yet in the
    /// tree, visible): for a mesh in the effect's graph, and for each clone of a master mesh (DrawClones). With
    /// <paramref name="shared"/> the mesh draws through that material and sets nothing on it (a master mesh no controller
    /// animates, MeshAnimated).</summary>
    /// <param name="each">what the clones of an animated master mesh share (EachOwn): the first one built makes it</param>
    MeshState BuildMeshState(EffectMesh em, ShaderMaterial shared, bool skin = false, CloneShare each = null)
    {
        var ms = new MeshState { Def = em, Each = each };
        if (em.SkinFrame is { } sf) { ms.HasSkinFrame = true; ms.SkinFrame = ModelBuilder.ToGodot(sf); }
        var m = em.Mesh;
        bool add = Adds(m);
        if (shared != null)
        {
            // a clone of a master mesh nothing animates draws through the material its first clone made (SharedMat)
            ms.Mat = shared; ms.Add = add; ms.Ho = em.Ho;
            if (em.Ho == null) { ms.LastAlpha = (float)em.Opacity(0, false); ms.ClearAtZero = ClearsAtZero(em); }   // one that shows nothing is not drawn, as the first
            var mesh = SharedMesh(mb, em, false, null);   // before the node: nobody would own the node of a mesh that fails
            ms.Node = Own(new MeshInstance3D { Mesh = mesh, MaterialOverride = shared, Name = NodeName(m.Name ?? "mesh"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            if (m.Shimmer) WatchShimmer(ms.Node);
            return ms;
        }
        // a morph with more offset targets than custom arrays keeps the positions with its fixed weights baked
        if ((ms.MorphTargets = MorphTargetsOf(em)) > 0) ms.Morph = em.Morph;
        ms.Ho = em.Ho;
        if (leads) ms.Copy = CopyFormOf(scene, em);
        ms.Flip = ms.Copy == CopyForm.Still && each == null && FlipForm(em);
        var mat = Own(new ShaderMaterial { Shader = ms.Copy != CopyForm.Still ? CopyShader(m, ms.Copy == CopyForm.Skin) : ShaderOf(em, add, mirrored, ms.MorphTargets, each != null) });
        if (danger) mat.SetShaderParameter(FxParam.CbDanger, true);
        if (opacityGroup != EffectOpacityGroup.Full) mat.SetShaderParameter(FxParam.OpacityGroup, (int)opacityGroup);
        if (m.NoFog) mat.SetShaderParameter(FxParam.NoFog, true);
        // SORTING_OFF meshes are drawn unsorted after the opaque buckets and before the depth-sorted alpha list
        // (NoSortPriority): ahead of the field's other transparent objects, the fluid's depth and colour passes included.
        // STILL-OPEN: their order among themselves is the culling (scene) order in the client; Godot sorts them by depth
        // within the priority.
        if (m.NoSort) mat.RenderPriority = NoSortPriority;
        ms.BaseKey = BaseKeyOf(em);
        ms.Base = m.Textures.TryGetValue(ms.BaseKey, out var bn) ? mb.Texture(bn) : null;
        ms.BaseMap = m.Maps.GetValueOrDefault(ms.BaseKey);
        ms.Mat = mat; ms.Add = add;
        if (leads) SetupCopy(scene, ms);
        if (ms.Ho != null) HoSetup(ms, m);
        else
        {
            Start(mat, FxParam.HasTex, ms.Base != null, true);
            if (DestOne(m.AlphaFlags)) mat.SetShaderParameter(FxParam.HeightFog, false);
            if (ms.Base != null) SetTexture(mat, FxParam.Tex, ms.Base);
            if (MapTexture(em, "glow") is { } gt)
            {
                mat.SetShaderParameter(FxParam.HasGlow, true); SetTexture(mat, FxParam.GlowTex, gt);
                if (em.GlowScale != 1f) mat.SetShaderParameter(FxParam.GlowScale, em.GlowScale);
                ms.GlowMap = m.Maps.GetValueOrDefault("glow");
            }
            if (MapTexture(em, "detail") is { } dt)
            {
                mat.SetShaderParameter(FxParam.HasDetail, true); SetTexture(mat, FxParam.DetailTex, dt);
                if (em.DetailOpacity) mat.SetShaderParameter(FxParam.DetailOpacity, true);
                ms.DetailMap = m.Maps.GetValueOrDefault("detail");
            }
            // the dark and the first decal map (MeshCode's texture colour, in the client's order)
            // MS2ShimmerMaterial counts the dark map and leaves it out (HandlePreLightTextureApplication @0x142773d60)
            if (!m.Shimmer && MapTexture(em, "dark") is { } dkt)
            {
                mat.SetShaderParameter(FxParam.HasDark, true); SetTexture(mat, FxParam.DarkTex, dkt);
                ms.DarkMap = m.Maps.GetValueOrDefault("dark");
            }
            if (MapTexture(em, "decal0") is { } dct)
            {
                mat.SetShaderParameter(FxParam.HasDecal, true); SetTexture(mat, FxParam.DecalTex, dct);
                ms.DecalMap = m.Maps.GetValueOrDefault("decal0");
            }
            MapSetup(mat, ms.BaseMap, m, FxParam.BaseUv2, FxParam.BaseClamp, FxParam.BaseFilter);
            MapSetup(mat, ms.GlowMap, m, FxParam.GlowUv2, FxParam.GlowClamp, FxParam.GlowFilter);
            MapSetup(mat, ms.DetailMap, m, FxParam.DetailUv2, FxParam.DetailClamp, FxParam.DetailFilter);
            MapSetup(mat, ms.DarkMap, m, FxParam.DarkUv2, FxParam.DarkClamp, FxParam.DarkFilter);
            MapSetup(mat, ms.DecalMap, m, FxParam.DecalUv2, FxParam.DecalClamp, FxParam.DecalFilter);
            SetRows(ms, ms.BaseMap?.Transform, 0, WriteDefaults);
            SetRows(ms, ms.GlowMap?.Transform, 1, WriteDefaults);
            SetRows(ms, ms.DetailMap?.Transform, 2, WriteDefaults);
            SetRows(ms, ms.DarkMap?.Transform, 4, WriteDefaults);
            SetRows(ms, ms.DecalMap?.Transform, 5, WriteDefaults);
            var vcu = em.VertexColors;
            if (vcu.Emissive) mat.SetShaderParameter(FxParam.VcEmi, true);
            if (vcu.Diffuse) mat.SetShaderParameter(FxParam.VcDif, true);
            if (vcu.Ambient) mat.SetShaderParameter(FxParam.VcAmb, true);
            if (vcu.Opacity) mat.SetShaderParameter(FxParam.VcOpacity, true);
            if (em.AlphaBoost) mat.SetShaderParameter(FxParam.AlphaBoost, true);
            // the alpha test (MeshShader, WithAlphaTest), as HoSetup's
            if (AlphaTest(m.AlphaFlags) is var test and >= 0)
            {
                mat.SetShaderParameter(FxParam.AlphaTest, test); Start(mat, FxParam.AlphaRef, m.AlphaThreshold / 255f, 0f);
            }
            LightSetup(mat, em);
            if (em.Surface) SurfaceSetup(ms, em);
            if (cycleLit) mat.SetShaderParameter(FxParam.CycleLit, true);
            if (!m.HasNormals) mat.SetShaderParameter(FxParam.LitNormals, false);
            Shade(ms, 0, false, WriteDefaults);
            Start(mat, FxParam.Alpha, ms.LastAlpha = (float)em.Opacity(0, false), 1f);   // the static material alpha (portal meshes are 0.05-0.75)
            ms.ClearAtZero = ClearsAtZero(em);
        }
        SetupFlips(ms);
        if (each != null) { each.Start = ms.Another(); each.Frames[0] = (mat, null); }
        // No shadow of its own: a useShadow part's meshes get a shadow twin (CastShadows). Without useShadow the effect's
        // EffectNode (nifeffectparam.cpp:680; effectservice.cpp:916) joins every shadow generator's unaffected caster and
        // receiver lists (lightunaffectednode.cpp:43-49), and SetShadowCaster(root, useShadow) clears the caster flags (:804).
        // STILL-OPEN: a field entity's EffectMesh graph is flagged a caster like any entity graph (WorldService::
        // SetShadowEnabled, @0x141bd30f0), and the shadow pass draws a flagged mesh solid whatever its blend
        // (NiDirectionalShadowWriteMaterial.cpp:405-409); here the field's blended meshes cast none (FieldBuilder).
        if (ms.Morph != null) SetMorphWeights(ms, 0, WriteDefaults);
        var built = SharedMesh(mb, em, skin, ms.Morph?.Anim);
        ms.Node = Own(new MeshInstance3D { Mesh = built, MaterialOverride = mat, Name = NodeName(m.Name ?? "mesh"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // a shimmer mesh (MeshShader's shimmer form) draws only on the shimmer layer, which only ShimmerPass draws
        if (m.Shimmer) WatchShimmer(ms.Node);
        return ms;
    }

    /// <summary>A block's light form and, under a character material, its numbers (NiFloatExtraData FresnelBoost, FresnelExponent,
    /// ColorBoost with the client's defaults, as ModelBuilder's character material).</summary>
    void LightSetup(ShaderMaterial mat, EffectMesh em)
    {
        Start(mat, FxParam.LightForm, em.Unlit ? 0 : EffectMesh.PartLightForm(em.LightForm, useLighting), 1);
        // ColorBoost counts without the lights as well: a part with useLighting off, LIGHTING_E
        if (!em.CharacterMaterial) return;
        var x = em.Mesh.ExtraFloats;
        Start(mat, FxParam.FresnelBoost, x.GetValueOrDefault("FresnelBoost", 5f), 5f);
        Start(mat, FxParam.FresnelExponent, x.GetValueOrDefault("FresnelExponent", 4f), 4f);
        Start(mat, FxParam.ColorBoost, x.GetValueOrDefault("ColorBoost", 1f), 1f);
        if (ModelData.StandardMaterialType(em.ActiveMaterial) == 2) mat.SetShaderParameter(FxParam.SkinBand, true);
    }

    /// <summary>A lit surface's maps and numbers (the mesh shader's FX_SURFACE form, <see cref="EffectMesh.Surface"/>), read from the block as
    /// ModelBuilder's character material reads a model's.</summary>
    void SurfaceSetup(MeshState ms, EffectMesh em)
    {
        var mat = ms.Mat; var m = em.Mesh;
        Texture2D Map(string slot) => m.Textures.TryGetValue(slot, out var f) ? mb.Texture(f) : null;
        void Put(StringName has, StringName tex, Texture2D t) { mat.SetShaderParameter(has, true); SetTexture(mat, tex, t); }
        if (m.PixelLit && MapTexture(em, "normal") is { } nt)
        {
            Put(FxParam.HasNormal, FxParam.NormalTex, nt);
            ms.NormalMap = m.Maps.GetValueOrDefault("normal");
            if (ms.NormalMap != null) MapModes(mat, ms.NormalMap, FxParam.NormalClamp, FxParam.NormalFilter);
            SetRows(ms, ms.NormalMap?.Transform, 3, WriteDefaults);
        }
        if (em.SpecularLit)
        {
            mat.SetShaderParameter(FxParam.SpecularOn, true);
            Start(mat, FxParam.SpecPower, m.Glossiness > 0 ? m.Glossiness : 1f, 1f);
            ms.Spec = new double[3];
            Specular(ms, 0, false, WriteDefaults);
            if (em.HairMaterial && m.HasTangents && Map("shader1") is { } hair) Put(FxParam.HasHair, FxParam.HairTex, hair);
        }
        bool env = em.EnvLit && mb.Texture(m.EnvMap) is { } e && SetEnv(e);
        bool SetEnv(Texture2D t)
        {
            Put(FxParam.HasEnv, FxParam.EnvTex, t);
            Start(mat, FxParam.EnvU, new Vector3(m.EnvU[0], m.EnvU[1], m.EnvU[2]), Vector3.Right);
            Start(mat, FxParam.EnvV, new Vector3(m.EnvV[0], m.EnvV[1], m.EnvV[2]), Vector3.Up);
            return true;
        }
        if ((em.SpecularLit || env) && Map("gloss") is { } gl)
        {
            Put(FxParam.HasGloss, FxParam.GlossTex, gl);
            ms.GlossMap = m.Maps.GetValueOrDefault("gloss");
            if (ms.GlossMap != null) MapModes(mat, ms.GlossMap, FxParam.GlossClamp, FxParam.GlossFilter);
            SetRows(ms, ms.GlossMap?.Transform, 6, WriteDefaults);
        }
        if (em.CharacterMaterial)
        {
            string ctrl = "shader" + m.ExtraInts.GetValueOrDefault("ColorOverrideMapIndex");
            if (Map(ctrl) is { } ct)
            {
                Put(FxParam.HasCtrl, FxParam.CtrlTex, ct);
                for (int i = 0; i < 3; i++)
                    if (m.ExtraColors.TryGetValue("OverrideColor" + i, out var c)) Start(mat, FxParam.DyeColor[i], new Vector3(c[0], c[1], c[2]), new Vector3(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0));
            }
        }
        if (em.GlassMaterial) mat.SetShaderParameter(FxParam.Glass, true);
    }

    /// <summary>A lit surface's specular colour at effect time t (EffectMesh.SpecularAt), set only when it changed (always when force).</summary>
    static void Specular(MeshState ms, double t, bool started, bool force)
    {
        ms.Def.SpecularAt(t, started, ms.Spec);
        var s = new Vector3((float)ms.Spec[0], (float)ms.Spec[1], (float)ms.Spec[2]);
        if (force || s != ms.LastSpec) ms.Mat.SetShaderParameter(FxParam.MatSpecular, ms.LastSpec = s);
    }

    static void WatchShimmer(MeshInstance3D node)
    {
        node.Layers = Field.ShimmerLayer;
        ShimmerPass.Watch(node, node.GetAabb());
    }

    /// <summary>The mesh has a controller Animate runs (colour, alpha, uv, morph or flipbook).</summary>
    static bool MeshAnimated(EffectMesh d) => d.Colors.Count > 0 || d.Alpha != null || d.Uv.Count > 0 || d.Morph != null || d.Flips.Count > 0;

    /// <summary>The texture a standard block's map starts with: its static file, or when that file is not in the data and a
    /// flipbook runs on the map, the flipbook's first frame that loads. The map still draws then: the flip sets its frame on
    /// any map the property has (NiFlipController::UpdateValue, NiFlipController.cpp:181-204), whether or not the static
    /// texture loaded; null for a map the block lacks or none of whose textures load.</summary>
    Texture2D MapTexture(EffectMesh em, string slot)
    {
        var m = em.Mesh;
        if (m.Textures.TryGetValue(slot, out var file) && mb.Texture(file) is { } st) return st;
        if (!m.Maps.ContainsKey(slot)) return null;
        foreach (var f in em.Flips)
            if (f.Slot == slot)
                foreach (var src in f.Sources)
                    if (src != null && mb.Texture(src) is { } ft) return ft;
        return null;
    }

    /// <summary>The flipbooks of a built mesh state, each on the map its "Texture Slot" names (FlipAnim.Slot): the frame
    /// replaces that map's texture (NiFlipController::UpdateValue, NiFlipController.cpp:167-210), so it goes to that map's
    /// shader parameter (FlipParam). A flipbook on a map the shader does not draw is left out (EffectMesh.DrawsMap names the drawn maps).
    /// The frames are Variants made once: converting a Texture2D at each SetShaderParameter allocates (112 B); every
    /// effect with the flipbook shares them (FramesOf).</summary>
    void SetupFlips(MeshState ms)
    {
        var fs = ms.Def.Flips;
        if (fs.Count == 0) return;
        var arr = new FlipState[fs.Count];
        int n = 0;
        foreach (var f in fs)
        {
            var (param, twin) = FlipParam(ms, f.Slot);
            if (param == null) continue;
            var fl = FramesOf(f);
            if (ms.Flip && ArrayFlip(ms.Def, f) && fl.Book(mb, f) is { } book)
            {
                var (map, at) = FlipArrayParam(param);
                using var v = Variant.From(book.Array);
                ms.Mat.SetShaderParameter(map, v);
                arr[n++] = new FlipState { Def = f, Frames = fl, From = mb, Layers = book.Layer, AtParam = at, Param = param, Twin = twin };
                continue;
            }
            fl.Load(mb, f);
            if (fl.T.Length == 0) continue;
            arr[n++] = new FlipState { Def = f, T = fl.T, V = fl.V, Param = param, Twin = twin, Last = param == FxParam.Tex ? ms.Base : null };
        }
        if (n > 0 && n < arr.Length) Array.Resize(ref arr, n);
        ms.Flips = n > 0 ? arr : null;
    }

    /// <summary>The shader parameter of the drawn map a flipbook on map key slot replaces, and whether the glow-mask twin
    /// (MaskShader: tex, glow_tex, detail_tex) takes it too; null for a map this state does not draw: the base map with no
    /// texture, a map whose texture did not load, the dark and decal maps of an _HO technique (HoCode has none), its glow
    /// map without the glow form, a normal or gloss map no lit surface reads (SurfaceSetup), and the bump and parallax maps.</summary>
    static (StringName Param, bool Twin) FlipParam(MeshState ms, string slot)
    {
        if (slot == ms.BaseKey) return ms.Base != null ? (FxParam.Tex, true) : (null, false);
        return slot switch
        {
            "glow" when ms.GlowMap != null => (FxParam.GlowTex, true),
            "detail" when ms.DetailMap != null => (FxParam.DetailTex, true),
            "normal" when ms.NormalMap != null => (FxParam.NormalTex, false),
            "gloss" when ms.Ho is { Dissolve: true } && ms.Def.Mesh.Maps.ContainsKey("gloss") => (FxParam.GlossTex, false),
            "gloss" when ms.GlossMap != null => (FxParam.GlossTex, false),
            "dark" when ms.DarkMap != null => (FxParam.DarkTex, false),
            "decal0" when ms.DecalMap != null => (FxParam.DecalTex, false),
            _ => (null, false),
        };
    }

    /// <summary>The flipbooks' frames at effect time t (FlipAnim.Frame: the curve's value cut to a frame index, held at the
    /// first and last source; one that does not run, TimeCtl.Runs, sets none unless started); a frame is set only when it changed.</summary>
    static void StepFlips(MeshState ms, float t, bool started)
    {
        bool moved = false;
        foreach (var f in ms.Flips)
        {
            int idx = f.Def.Frame(t, started);
            if (idx < 0) continue;
            if (f.Layers != null) { SetLayer(ms, f, idx); continue; }
            var tex = f.T[idx];
            if (tex == null || tex == f.Last) continue;
            f.Last = tex;
            if (ms.Each != null) { f.At = Array.IndexOf(f.T, tex) + 1; moved = true; continue; }
            ms.Mat.SetShaderParameter(f.Param, f.V[idx]);
            if (f.Twin) ms.Glow?.SetShaderParameter(f.Param, f.V[idx]);
            if (f.Param == FxParam.Tex) ms.Caster?.SetShaderParameter(f.Param, f.V[idx]);
        }
        if (moved) UseFrame(ms);
    }

    /// <summary>The material (and glow twin's) of the flipbook frames a clone shows now (<see cref="CloneShare.Frames"/>), made
    /// from the first one's when no clone has shown them before.</summary>
    static void UseFrame(MeshState ms)
    {
        var e = ms.Each;
        int key = 0;
        foreach (var f in ms.Flips) key = key * (f.T.Length + 1) + f.At;
        if (!e.Frames.TryGetValue(key, out var fr))
        {
            var (mat, glow) = e.Frames[0];
            mat = e.Fx.Own(MaterialCopy.Of(mat));
            if (glow != null) glow = e.Fx.Own(MaterialCopy.Of(glow));
            foreach (var f in ms.Flips)
            {
                if (f.At == 0) continue;
                mat.SetShaderParameter(f.Param, f.V[f.At - 1]);
                if (f.Twin) glow?.SetShaderParameter(f.Param, f.V[f.At - 1]);
            }
            e.Frames[key] = fr = (mat, glow);
        }
        ms.Node.MaterialOverride = ms.Mat = fr.Mat;
        if (ms.Twin != null) ms.Twin.MaterialOverride = ms.Glow = fr.Glow;
    }

    /// <summary>For checks: each flipbook controller of the drawn meshes and particle systems by kind ("mesh", "ho mesh",
    /// "system", "ho system") and map key, and whether it is drawn (routed to its map's shader parameter); and the particle
    /// systems whose uv controllers run (a standard or _HO quad material with a uv controller on a drawn map).</summary>
    public (List<(string Kind, string Slot, bool Drawn)> Flips, int PartUv) DrawnControllers()
    {
        var res = new List<(string, string, bool)>();
        void Add(MeshState ms, string kind)
        {
            foreach (var f in ms.Def.Flips)
                res.Add(((ms.Ho != null ? "ho " : "") + kind, f.Slot, ms.Flips != null && Array.Exists(ms.Flips, x => x.Def == f)));
        }
        foreach (var ms in meshes) Add(ms, "mesh");
        int uv = 0;
        foreach (var ps in systems)
        {
            if (ps.Shading == null) continue;
            Add(ps.Shading, "system");
            if (ps.Shading.Def.Uv.Exists(op => UvDrawn(ps.Shading, op.Slot))) uv++;
        }
        return (res, uv);
    }

    /// <summary>For checks: the drawn flipbooks whose controller does not run (TimeCtl.Runs: they keep the static map, FlipAnim.Frame), and how
    /// many of those a step has set a frame on (none should have).</summary>
    public (int Inactive, int Moved) InactiveFlips()
    {
        int n = 0, moved = 0;
        void Count(MeshState ms)
        {
            if (ms.Flips == null) return;
            foreach (var f in ms.Flips)
            {
                if (f.Def.Ctl.Active) continue;
                n++;
                if (f.Last != (f.Param == FxParam.Tex ? ms.Base : null)) moved++;
            }
        }
        foreach (var ms in meshes) Count(ms);
        foreach (var ps in systems) if (ps.Shading != null) Count(ps.Shading);
        return (n, moved);
    }

    static bool UvDrawn(MeshState ms, string slot) => slot == ms.BaseKey ? ms.BaseMap != null : slot switch
    {
        "glow" => ms.GlowMap != null, "detail" => ms.DetailMap != null, "normal" => ms.NormalMap != null,
        "dark" => ms.DarkMap != null, "decal0" => ms.DecalMap != null, "gloss" => ms.GlossMap != null, _ => false,
    };

    /// <summary>A mesh's colour terms at effect time t (EffectMesh.Shade) as the tint (the emissive), mat_diffuse and
    /// mat_ambient parameters, each set only when it changed (always when force). The lights they take are the shader's
    /// (LightDecl, EffectMesh.LightForm).</summary>
    static void Shade(MeshState ms, double t, bool started, bool force)
    {
        ms.Def.Shade(t, started, MeshState.Lit, MeshState.Dif, MeshState.Amb);
        // a Vector4, not a Color: Godot converts a Color set on a vec4 uniform from sRGB to linear, which took 0.5 to 0.21;
        // the colour buffer holds gamma values (field_lit, ModelBuilder's Vector3 colours), so the coefficient goes in as it is
        var c = new Vector4((float)MeshState.Lit[0], (float)MeshState.Lit[1], (float)MeshState.Lit[2], 1f);
        var d = new Vector3((float)MeshState.Dif[0], (float)MeshState.Dif[1], (float)MeshState.Dif[2]);
        var a = new Vector3((float)MeshState.Amb[0], (float)MeshState.Amb[1], (float)MeshState.Amb[2]);
        if (force || c != ms.LastTint) Put(ms, FxParam.Tint, ms.LastTint = c);
        if (force || d != ms.LastDif) Put(ms, FxParam.MatDiffuse, ms.LastDif = d);
        if (force || a != ms.LastAmb) Put(ms, FxParam.Ambient, ms.LastAmb = a);
        if (!force && ms.Spec != null) Specular(ms, t, started, false);
    }

    /// <summary>An _HO block's maps and constants (HoCode): the base, detail and the technique's other maps with their
    /// transforms, the distortion (MATERIALPOWER: the glossiness, NiMaterialProperty's default 4 without one,
    /// NiMaterialProperty.cpp:31-39), the alpha test, and the colours at time 0 (HoShade).</summary>
    void HoSetup(MeshState ms, ModelMesh m)
    {
        var mat = ms.Mat; var h = ms.Ho;
        if (ms.Base != null) SetTexture(mat, FxParam.Tex, ms.Base);
        // a map the block lacks takes the texture the effect lends it (EffectMesh.Lent), under the identity transform
        Texture2D Map(string slot) => m.Textures.TryGetValue(slot, out var f) || ms.Def.Lent?.TryGetValue(slot, out f) == true ? mb.Texture(f) : null;
        if (Map("detail") is { } dt) { SetTexture(mat, FxParam.DetailTex, dt); ms.DetailMap = m.Maps.GetValueOrDefault("detail"); }
        if (h.Dissolve) { if (Map("gloss") is { } gl) SetTexture(mat, FxParam.GlossTex, gl); }
        else
        {
            if (Map("normal") is { } nt) { SetTexture(mat, FxParam.NormalTex, nt); ms.NormalMap = m.Maps.GetValueOrDefault("normal"); }
            Start(mat, FxParam.HoPower, m.Emissive != null ? m.Glossiness : 4f, 0f);
        }
        if (h.Glow && Map("glow") is { } gt) { SetTexture(mat, FxParam.GlowTex, gt); ms.GlowMap = m.Maps.GetValueOrDefault("glow"); }
        int test = AlphaTest(m.AlphaFlags);
        if (test >= 0) { mat.SetShaderParameter(FxParam.AlphaTest, test); Start(mat, FxParam.AlphaRef, m.AlphaThreshold / 255f, 0f); }
        SetRows(ms, ms.BaseMap?.Transform, 0, WriteDefaults);
        SetRows(ms, ms.GlowMap?.Transform, 1, WriteDefaults);
        SetRows(ms, ms.DetailMap?.Transform, 2, WriteDefaults);
        SetRows(ms, ms.NormalMap?.Transform, 3, WriteDefaults);
        ms.LastTint = new Vector4(0, 0, 0, 1);   // ho_emi's default
        HoShade(ms, 0, false, WriteDefaults);
    }

    /// <summary>An _HO block's c0 (the emissive with the opacity: ho_emi) and c1 (the specular: ho_spec, under a glow
    /// technique) at effect time t (EffectMesh.HoColors, Opacity), each set only when it changed (always when force).</summary>
    static void HoShade(MeshState ms, double t, bool started, bool force, float alphaScale = 1f)
    {
        ms.HoBehind = false;
        ms.Def.HoColors(t, started, MeshState.Lit, MeshState.Amb);
        var c = new Vector4((float)MeshState.Lit[0], (float)MeshState.Lit[1], (float)MeshState.Lit[2], (float)ms.Def.Opacity(t, started) * alphaScale);
        if (force || c != ms.LastTint) Put(ms, FxParam.HoEmi, ms.LastTint = c);
        CastByAlpha(ms, c.W);
        if (!ms.Ho.Glow) return;
        var s = new Vector3((float)MeshState.Amb[0], (float)MeshState.Amb[1], (float)MeshState.Amb[2]);
        if (force || s != ms.LastAmb) Put(ms, FxParam.HoSpec, ms.LastAmb = s);
    }

    // MS2_PERF_FX=1: every effect's _Process timed (wall time and managed bytes allocated); from 600 frames after the first
    // effect ticks, 1200 frames are summed and printed once: instances per frame, us per instance, us and bytes per frame.
    static readonly bool ProbeOn = TestHooks.Env(Hook.PERF_FX) == "1";
    static ulong probeStart = ulong.MaxValue, probeLast; static int probeFrames, probeInst; static long probeTicks, probeBytes, probeFrameTicks;
    static readonly List<double> probeFrameUs = new(1300);
    static void Probe(long ticks, long bytes)
    {
        ulong f = Engine.GetProcessFrames();
        if (probeStart == ulong.MaxValue) probeStart = f + 600;
        if (f < probeStart || probeFrames > 1200) return;
        if (f != probeLast)
        {
            if (probeLast >= probeStart) probeFrameUs.Add(probeFrameTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency);
            probeLast = f; probeFrameTicks = 0;
            if (++probeFrames > 1200)
            {
                probeFrameUs.Sort();
                double us = probeTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency;
                GD.Print($"fx probe: {probeFrameUs.Count} frames, {(double)probeInst / probeFrameUs.Count:0.0} effects per frame, {us / probeInst:0.0} us per effect, "
                    + $"{probeFrameUs[probeFrameUs.Count / 2]:0} us per frame (median; mean {us / probeFrameUs.Count:0}), {(double)probeBytes / probeFrameUs.Count:0} B allocated per frame; segments us per frame (whole run): camera {seg[0] * 1e6 / System.Diagnostics.Stopwatch.Frequency / probeLast:0.0}, meshes {seg[1] * 1e6 / System.Diagnostics.Stopwatch.Frequency / probeLast:0.0}, systems {seg[2] * 1e6 / System.Diagnostics.Stopwatch.Frequency / probeLast:0.0} (draw loop {seg[4] * 1e6 / System.Diagnostics.Stopwatch.Frequency / probeLast:0.0}, buffer set {seg[3] * 1e6 / System.Diagnostics.Stopwatch.Frequency / probeLast:0.0}, {(double)seg[5] / probeLast:0} particles)");
                return;
            }
        }
        probeInst++; probeTicks += ticks; probeBytes += bytes; probeFrameTicks += ticks;
    }

    /// <summary>The perf gate (HudScene MS2_PERF_GATE): while set, every effect's _Process adds its managed bytes, wall
    /// ticks and one instance to the totals below.</summary>
    public static bool Count;
    public static long CountBytes, CountTicks, CountInstances;

    public override void _Process(double delta)
    {
        if (!ProbeOn && !Count) { Tick(delta); return; }
        long b0 = GC.GetAllocatedBytesForCurrentThread(), s0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Tick(delta);
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - s0, bytes = GC.GetAllocatedBytesForCurrentThread() - b0;
        if (Count) { CountBytes += bytes; CountTicks += ticks; CountInstances++; }
        if (ProbeOn) Probe(ticks, bytes);
    }

    void Tick(double delta)
    {
        if (Finished) return;
        // CNifEffect::vfunc_9 (@0x14154a7e0, nifeffectparam.cpp:808-830): fade runs before CEffect::vfunc_9's start check
        if (fade.Active && fade.Step((float)delta))
        {
            Finished = true;
            if (Release != null) Release(this); else QueueFree();
            return;
        }
        if (Delay > 0)
        {
            // the bird takes its first target when the part is made, before its start delay (CNifEffect::vfunc_3 updates the
            // root once, nifeffectparam.cpp:746-750), so a delayed root flies from where it was made
            if (bird != null && inTree && !bird.Started) Follow(0);
            waitLeft -= (float)delta; if (shown) { z.Visible = false; shown = false; }
            return;
        }
        if (OffViewRadius > 0 && OutOfView())
        {
            t += (float)delta;
            if (!offView)
            {
                // going off view: nothing of it stays drawn (a particle past the view radius would hang frozen at the screen
                // edge), and it comes back from empty, its systems caught up by the time that ran on
                offView = true;
                if (shown) { z.Visible = false; shown = false; }
                foreach (var ps in systems)
                {
                    ps.Count = 0;
                    if (ps.MM != null && ps.Clones == null && ps.LastCount != 0) { ps.MM.VisibleInstanceCount = 0; ps.LastCount = 0; }
                }
            }
            if (t > life) { Finished = true; if (Release != null) Release(this); else QueueFree(); }
            else if (LoopPeriod > 0 && t >= LoopPeriod) t %= LoopPeriod;
            return;
        }
        offView = false;
        if (!shown) { z.Visible = true; shown = true; }
        if (onGround) SnapToGround();
        // the bird after the snap here; the client moves the root before its snap (effectservice.cpp:967-983), but no part
        // has both (every bird part in the effect xmls is off the ground)
        if (bird != null && inTree) Follow((float)delta);
        Advance((float)delta);
    }

    public override void _EnterTree()
    {
        inTree = true;
        groundHost = GetParent() as Node3D;
        if (glows) GlowPass.Stir();   // placed, or played again from the pool
        GlowEnter();   // a glowing effect's light under the path tracer (EffectInstance.Glow)
        // the mesh and particle shaders' culled side for the world the effect is placed in (RenderModes): checked on entering the tree,
        // as the placement is set after construction. Only here: every caller sets Transform and FileSpace before AddChild,
        // and the scene's own node keys scale by one float, so the sign cannot change later. A caller that turns a placed
        // effect into a mirrored basis would have to check again
        bool m = GlobalBasis.Determinant() < 0;
        if (m == mirrored) return;
        mirrored = m;
        foreach (var ms in meshes)
            if (ms.Def.Mesh.Cull != FaceCull.None)
            {
                if (ms.Same != null) Reshare(ms);
                else
                {
                    ms.Mat.Shader = ShaderOf(ms.Def, ms.Add, mirrored, ms.MorphTargets, ms.Each != null);
                    if (ms.Glow != null) ms.Glow.Shader = MaskShader(ms.Def.Mesh, mirrored, ms.MorphTargets, ms.Each != null, ms.Flip);
                }
                if (ms.Shadow != null) SetCaster(ms);
            }
        // and the clones made so far (a later one takes mirrored as it is made, BuildMeshState); a shared material is set
        // once per clone, to the same shader
        foreach (var ps in systems)
            if (ps.Clones != null)
                foreach (var cl in ps.Clones)
                    if (cl != null)
                        foreach (var ms in cl.Meshes)
                            if (ms.Def.Mesh.Cull != FaceCull.None && ms.Each == null)
                            {
                                ms.Mat.Shader = ShaderOf(ms.Def, ms.Add, mirrored, ms.MorphTargets);
                                if (ms.Glow != null) ms.Glow.Shader = MaskShader(ms.Def.Mesh, mirrored, ms.MorphTargets, false, ms.Flip);
                            }
        foreach (var ps in systems)
            if (ps.Each != null)
                foreach (var row in ps.Each)
                    foreach (var e in row)
                        if (e?.Start is { } st && st.Def.Mesh.Cull != FaceCull.None)
                            foreach (var (_, (em, eg)) in e.Frames)
                            {
                                em.Shader = ShaderOf(st.Def, st.Add, mirrored, st.MorphTargets, true);
                                if (eg != null) eg.Shader = MaskShader(st.Def.Mesh, mirrored, st.MorphTargets, true);
                            }
        // the quads of every other system (a mesh-particle system has no quad material: its clones above keep their mesh's cull)
        foreach (var ps in systems)
            if (!ps.Def.MeshParticles && ps.Def.Material.Mesh.Cull != FaceCull.None) ps.Mat.Shader = PartShader(ps.Def, mirrored);
    }
    bool mirrored;
    public override void _ExitTree() { inTree = false; groundHost = null; viewport = null; GlowLeave(); }

    // the view volume of one viewport's camera on one frame (OutOfView): the camera's inverse transform, the half extents of
    // the view per unit of depth (perspective) or in all (orthogonal), and the depth range
    static ulong viewFrame = ulong.MaxValue; static Viewport viewOf; static bool viewNone, viewOrtho;
    static Transform3D viewInv; static float viewTx, viewTy, viewRx, viewRy, viewNear, viewFar;

    /// <summary>Whether this effect is hidden, or the sphere of <see cref="OffViewRadius"/> around it is out of its viewport's
    /// camera view (no camera: in view). The view is fetched once per frame and viewport.</summary>
    bool OutOfView()
    {
        if (!inTree) return false;
        if (!IsVisibleInTree()) return true;
        viewport ??= GetViewport();
        ulong f = Engine.GetProcessFrames();
        if (f != viewFrame || viewOf != viewport)
        {
            viewFrame = f; viewOf = viewport;
            var cam = viewport?.GetCamera3D();
            viewNone = cam == null;
            if (viewNone) return false;
            viewInv = cam.GlobalTransform.AffineInverse();
            var size = viewport.GetVisibleRect().Size;
            float aspect = size.Y > 0 ? size.X / size.Y : 1f;
            viewOrtho = cam.Projection == Camera3D.ProjectionType.Orthogonal;
            float h = viewOrtho ? cam.Size * 0.5f : Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f);
            if (cam.KeepAspect == Camera3D.KeepAspectEnum.Height) { viewTy = h; viewTx = h * aspect; } else { viewTx = h; viewTy = h / aspect; }
            // a side plane's distance from the view axis grows with depth by its slope: the sphere is out past r times the
            // plane normal's length
            viewRx = viewOrtho ? 1f : Mathf.Sqrt(1f + viewTx * viewTx); viewRy = viewOrtho ? 1f : Mathf.Sqrt(1f + viewTy * viewTy);
            viewNear = cam.Near; viewFar = cam.Far;
        }
        if (viewNone) return false;
        var p = viewInv * GlobalPosition;
        float r = OffViewRadius, d = -p.Z;
        if (d < viewNear - r || d > viewFar + r) return true;
        float ex = viewOrtho ? viewTx : d * viewTx, ey = viewOrtho ? viewTy : d * viewTy;
        return Mathf.Abs(p.X) - ex > r * viewRx || Mathf.Abs(p.Y) - ey > r * viewRy;
    }

    /// <summary>The render priority of SORTING_OFF meshes and quad systems: the client draws its no-sort list before the whole
    /// depth-sorted alpha list (MS2RenderListProcessor: RenderNoSortList then RenderAlphaList, ms2renderlistprocessor.cpp:264-266,
    /// :368-370), the biased fluid composites included, so it sits below the fluid shell's depth pass (-2) and colour pass (-1)
    /// of ModelBuilder.MakeFluidShell: a SORTING_OFF splash under the water surface draws before the water's depth.</summary>
    internal const int NoSortPriority = -3;

    // ---- the client's alpha key for the effect's blended draws (KeyOf) ----
    /// <summary>Bounds given again so far because a step changed them (checks, the perf probe).</summary>
    public static long KeyWrites;

    /// <summary>
    /// The client's order for the effects' blended draws. The render list processor puts every alpha object in one list,
    /// effects, characters and the field alike (MS2RenderViewRenderListProcessor::PreRenderProcessList, @0x1414DDCE0,
    /// ms2renderlistprocessor.cpp:646-893), and sorts it on ComputeDepth = WorldBound.Center . dir - WorldBound.Radius, the
    /// larger first (CompareAlpha, @0x1414DEE00); SORTING_OFF objects go to the no-sort list drawn before it (a lower
    /// priority here), and a shimmer is drawn by its own pass. A mesh-particle system is left out, its clones are drawn as
    /// meshes (each keyed on its own bound). The renderer makes that key itself for each draw given its bound
    /// (<see cref="NativeSort"/>), wherever the draw goes: a mesh's model bound is given once when the mesh is built, a mesh
    /// on its bones (FollowBones) its bones' spheres once, and only what the step itself makes, a system's bound and that of
    /// a skin drawn whole (its bones moved, the mesh did not), is given again when it changed. A glow-mask twin (GlowTwin)
    /// is drawn into the mask, not the scene, and keeps Godot's order.
    /// </summary>
    static void GiveMesh(MeshState ms)
    {
        var b = ms.Def.Mesh.Bound;
        NativeSort.Sphere(ms.Node.GetInstance(), new Vector3(b[0], b[1], b[2]), b[3]);
    }

    static void GiveBones(MeshState ms, Skin skin)
    {
        var em = ms.Def;
        int n = em.BoundNodes.Length;
        var binds = new int[n];
        var at = new float[n * NativeSort.BindFloats];
        for (int k = 0; k < n; k++)
        {
            binds[k] = Array.IndexOf(em.SkinNodes, em.BoundNodes[k]);
            var sp = em.BoundSpheres.AsSpan(k * 4, 4);
            NativeSort.BindSphere(skin.GetBindPose(binds[k]), new Vector3(sp[0], sp[1], sp[2]), sp[3], at.AsSpan(k * NativeSort.BindFloats));
        }
        NativeSort.Bones(ms.Node.GetInstance(), binds, at, Transform3D.Identity);
    }

    /// <summary>The bound (<paramref name="c"/>, <paramref name="r"/>) of a system in this effect's space, where its node is.</summary>
    static void Give(PSys ps, Vector3 c, float r)
    {
        if (!NativeSort.On || (c == ps.GivenC && r == ps.GivenR)) return;
        ps.GivenC = c; ps.GivenR = r;
        NativeSort.Sphere(ps.Node.GetInstance(), c, r);
        KeyWrites++;
    }

#if MS2_TESTHOOKS
    /// <summary>Each keyed draw of this effect drawn now: its node, its bound in world space, its form and its model bound
    /// (checks: the bound the engine must have).</summary>
    internal void KeyedDraws(List<(GeometryInstance3D node, Vector3 c, float r, string kind, float[] bound)> into)
    {
        var zg = z.GlobalTransform;
        float zs = zg.Basis.Column0.Length();
        void Mesh(MeshState ms, string kind)
        {
            if (!ms.Keyed || !ms.Drawn) return;
            var (c, r) = ms.Bones ? SkinBound(ms.Def) : (new Vector3(ms.Def.Mesh.Bound[0], ms.Def.Mesh.Bound[1], ms.Def.Mesh.Bound[2]), ms.Def.Mesh.Bound[3]);
            into.Add((ms.Node, zg * (ms.BoundFrame * c), CharacterAlphaSort.ScaleX(ms.BoundFrame.Basis) * r * zs, kind, ms.Def.Mesh.Bound));
        }
        foreach (var ms in meshes) Mesh(ms, ms.Skel != null ? "mesh on bones" : ms.Bones ? "skin" : "mesh");
        foreach (var ps in systems)
        {
            if (ps.Clones != null)
            {
                for (int i = 0; i < ps.Count; i++)
                    if (ps.Clones[i] is { Shown: true } cl)
                        foreach (var ms in cl.Meshes)
                            Mesh(ms, "clone");
            }
            else if (ps.Keyed && ps.HasCopyBox && ps.HasCopyKey && ps.Shown && ps.Count > 0)
                into.Add((ps.Node, zg * ps.CopyKeyC, ps.CopyKeyR * zs, "copies", ps.Def.Bound));
            else if (copies == null && ps.Keyed && ps.HasKey && ps.Shown && ps.Count > 0 && ps.HasBox)
                into.Add((ps.Node, zg * ps.KeyC, ps.KeyR * zs,
                          (ps.Def.WorldSpace ? "world quads" : "local quads") + (ps.Def.HasBoundUpdater ? "" : " stored bound") + (ps.Def.Aligned ? " aligned" : ""),
                          ps.Def.Bound));
        }
    }

    /// <summary>Each keyed system drawn at copies now: its node, its bound (CopyKey) and its system's bound at each
    /// copy, all in world space (checks: the merged bound).</summary>
    internal void CopyKeyParts(List<(GeometryInstance3D node, Vector3 c, float r, List<(Vector3 c, float r)> copies)> into)
    {
        var zg = z.GlobalTransform;
        float zs = zg.Basis.Column0.Length();
        foreach (var ps in systems)
        {
            if (ps.Clones != null || !ps.Keyed || !ps.HasCopyKey || !ps.HasKey || copies == null || copyCount == 0) continue;
            var each = new List<(Vector3, float)>();
            for (int k = 0; k < copyCount; k++)
                each.Add((zg * (copies[k] * ps.KeyC), copies[k].Basis.Column0.Length() * ps.KeyR * zs));
            into.Add((ps.Node, zg * ps.CopyKeyC, ps.CopyKeyR * zs, each));
        }
    }

    /// <summary>What turns this effect's space to the axes a quad system's bound is made in (QuadBound; checks).</summary>
    internal Basis BoundAxes(GeometryInstance3D node)
    {
        foreach (var ps in systems) if (ps.Node == node) return ps.KeyAxes;
        return Basis.Identity;
    }

    /// <summary>Whether a quad system's quads take the client's key (PSys.Keyed), and its file name (checks).</summary>
    internal IEnumerable<(MultiMeshInstance3D node, bool keyed, bool noSort, int priority)> QuadSystems()
    {
        foreach (var ps in systems)
            if (ps.Node != null) yield return (ps.Node, ps.Keyed, ps.Def.Material.Mesh.NoSort, ps.Mat.RenderPriority);
    }
#endif

    // The Godot objects this effect made (its nodes, materials, quad meshes, multimeshes, skins), each left with a tracked C#
    // wrapper; a wrapper keeps its resource alive and stays in GodotSharp's DisposablesTracker until a GC finalizes it, so an
    // effect played per cast piled up objects and wrappers until a collection (a long GC frame). They are released when the
    // effect is freed (Released). Shared objects (the built meshes, shaders, textures) are not in it.
    readonly List<GodotObject> owned = new();
    T Own<T>(T o) where T : GodotObject { owned.Add(o); return o; }
#if MS2_TESTHOOKS
    /// <summary>For checks: the wrappers the effect owns, those its live clones own, the clones, and the clones replaced by one
    /// of another generation so far (StartClone).</summary>
    internal (int Effect, int Clones, int Live, int Replaced) OwnedCounts()
    {
        int held = 0, live = 0;
        foreach (var ps in systems)
            if (ps.Clones != null)
                foreach (var cl in ps.Clones) if (cl != null) { live++; held += cl.Owned?.Count ?? 0; }
        return (owned.Count, held, live, ClonesReplaced);
    }
    int ClonesReplaced;
#endif

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) Released();
    }

    /// <summary>Drops this effect's own wrappers as it is freed: a node's wrapper lets go of the node (the engine frees it
    /// with this effect, or already did for a clone it replaced), a resource's wrapper drops its reference (the node using it
    /// still holds it until it goes), and the flipbook frames no other effect draws with drop their textures.</summary>
    void Released()
    {
        foreach (var o in owned) o.Dispose();
        owned.Clear();
        foreach (var ms in meshes) { ms.Same?.Leave(); ms.Same = null; }
        foreach (var ps in systems)
            if (ps.Clones != null)
                foreach (var cl in ps.Clones) if (cl != null) FreeClone(cl);
        if (usedFlips != null) foreach (var (_, fl) in usedFlips) fl.Leave();
        usedFlips = null;
        z.Dispose();
    }

    // the frame's camera of one viewport: the field's effects share one fetch, and a window's model view, which draws its
    // effects with a camera of its own, takes another; its position is still read per effect, as the camera may move between
    // two effects' _Process
    static ulong camFrame = ulong.MaxValue; static Viewport camOf; static Camera3D camThisFrame;
    Camera3D FrameCamera() => inTree ? FrameCamera(viewport ??= GetViewport()) : null;

    /// <summary>The camera of <paramref name="of"/>, the viewport an effect node (these instances, beams, ribbons, lightning)
    /// is drawn in and keeps while it is in the tree: fetched once per frame for all of one viewport's that ask in a row.</summary>
    internal static Camera3D FrameCamera(Viewport of)
    {
        ulong f = Engine.GetProcessFrames();
        if (f != camFrame || camOf != of || camThisFrame == null || !IsInstanceValid(camThisFrame)) { camFrame = f; camOf = of; camThisFrame = of?.GetCamera3D(); }
        return camThisFrame;
    }

#if MS2_TESTHOOKS
    /// <summary>For checks: whether the effect reads a camera, and where the camera it last stepped with stands in the world.</summary>
    internal bool ReadsCamera => needCam;
    internal Vector3 CameraPlace => zWorld * camLocalFx;
#endif

    Transform3D Local(int i, float t)
    {
        var n = scene.Nodes[i];
        if (n.Anim == null) return rest[i];
        double lt = n.AnimCtl != null ? n.AnimCtl.Local(t) : t;
        var basis = restBasis[i]; var origin = rest[i].Origin;
        float scale = restScale[i];
        if (n.Anim.T != null) { var v = n.Anim.T(lt); origin = new Vector3((float)v.X, (float)v.Y, (float)v.Z); }
        if (n.Anim.S != null) scale = (float)n.Anim.S(lt);
        if (n.Anim.R != null) { var q = n.Anim.R(lt); basis = new Basis(new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W).Normalized()); }
        return new Transform3D(basis.Scaled(new Vector3(scale, scale, scale)), origin);
    }

    /// <summary>
    /// A mesh's world transform for this frame. The client's key interpolation (Gamebryo's, not in the decompiled source) passes
    /// a NaN key value on: the Wizard's Magic Claw cast effect (eff_wizard_magicclaw_cast_01_a.nif, KMS and GMS2 alike) has a
    /// NaN scale key at 0.7 s on its sphere, so from its first key (0.333 s) the node's and its children's world transforms are
    /// NaN there and their vertices draw nothing. Here such a mesh is hidden and keeps its last transform, as the renderer
    /// takes no non-finite transform; it shows again when the transform is finite and <paramref name="hide"/> is not set (a
    /// hidden mesh stays hidden: Hidden, CloneHidden). A skinned mesh is drawn at its <paramref name="node"/>'s world times
    /// its skin frame (EffectMesh.SkinFrame).
    /// </summary>
    void Place(MeshState ms, in Transform3D node, bool hide)
    {
        if (leads) { PlaceCopy(ms, node, hide); return; }
        if (ms.Skel != null) { PlaceBones(ms, node, hide); return; }
        var w = ms.HasSkinFrame ? node * ms.SkinFrame : node;
        bool finite = w.IsFinite();
        if (finite)
        {
            ms.Node.Transform = w;
#if MS2_TESTHOOKS
            ms.BoundFrame = node;
#endif
            // a skin root keyed to scale 0 has no usable inverse (Invert): its bound stays the last one
            if (ms.Bones && Invert(World(ms.Def.SkinRoot, t, camLocalFx)) is var ri && ri.IsFinite())
            {
#if MS2_TESTHOOKS
                ms.BoundFrame = w * ri;
#endif
                var (c, r) = SkinBound(ms.Def);
                c = ri * c; r *= CharacterAlphaSort.ScaleX(ri.Basis);
                if (NativeSort.On && (c != ms.GivenC || r != ms.GivenR))
                {
                    ms.GivenC = c; ms.GivenR = r;
                    NativeSort.Sphere(ms.Node.GetInstance(), c, r);
                    KeyWrites++;
                }
            }
        }
        ms.NotFinite = !finite;
        Show(ms, finite && !hide);
    }

    /// <summary>
    /// A skinned mesh with a moving bone (EffectMesh.SkinNodes; the air taxi's body, rotor and tail rotor are skinned to its
    /// three keyframed nodes) is drawn on a skeleton of its bones, as the client's bone matrices are its bones' world
    /// transforms at each update (EffectMesh.SkinNodes): the skeleton sits at the mesh's world times its skin frame times
    /// the skeleton root's world inverse, each of its bones at that bone's world in this effect, and the skin binds each
    /// bone through its bind (EffectMesh.SkinBinds), so the engine blends each vertex over its bones. The mesh sits on the
    /// skeleton at identity. Bone k is bind k (the mesh's joint indices count the skin's binds, ModelBuilder.BuildMesh).
    /// </summary>
    void FollowBones(MeshState ms)
    {
        var em = ms.Def;
        var skel = Own(new Skeleton3D { Name = NodeName(em.Mesh.Name ?? "mesh", "_bones") });
        var skin = Own(new Skin());
        for (int k = 0; k < em.SkinNodes.Length; k++)
        {
            skel.AddBone("b" + k);
            skin.AddBind(k, ModelBuilder.ToGodot(em.SkinBinds[k]));
        }
        skel.AddChild(ms.Node);
        ms.Node.Skin = skin;
        ms.Node.Skeleton = ParentBones;                  // the skeleton is the parent (a new MeshInstance3D's path is empty: no skinning)
        ms.Skel = skel;
        ms.BoneLast = new Transform3D[em.SkinNodes.Length];
        if (ms.Bones && NativeSort.On) GiveBones(ms, skin);
    }

    /// <summary>Place for a mesh drawn on its bones (FollowBones): the skeleton's frame and its bones' poses this frame.
    /// Every bone is posed at the first placement, after a hidden or non-finite one, and otherwise only the bones whose
    /// nodes move and whose world changed since it was last set; the frame is set only when it changed. A hidden mesh poses
    /// nothing (it is not drawn). A non-finite transform hides the mesh and keeps the last one, as Place does.</summary>
    void PlaceBones(MeshState ms, in Transform3D node, bool hide)
    {
        if (hide) { Show(ms, false); ms.Repose = true; return; }
        var em = ms.Def;
        var frame = node * ms.SkinFrame * Invert(World(em.SkinRoot, t, camLocalFx));
        bool finite = frame.IsFinite();
        for (int k = 0; k < em.SkinNodes.Length && finite; k++) finite = World(em.SkinNodes[k], t, camLocalFx).IsFinite();
        if (finite)
        {
            bool all = !ms.Placed || ms.Repose || ms.NotFinite;
            if (all || frame != ms.LastFrame) { ms.Skel.Transform = frame; ms.LastFrame = frame; }
#if MS2_TESTHOOKS
            ms.BoundFrame = frame;
#endif
            for (int k = 0; k < em.SkinNodes.Length; k++)
            {
                if (!all && !ms.SkinDyn[k]) continue;
                var w = World(em.SkinNodes[k], t, camLocalFx);
                if (!all && w == ms.BoneLast[k]) continue;
                ms.BoneLast[k] = w;
                BonePose(ms.Skel, k, w);
            }
            ms.Repose = false;
        }
        ms.NotFinite = !finite;
        Show(ms, finite);
    }

    /// <summary>
    /// Whether a mesh takes the client's alpha key (GiveMesh): a blended mesh (not Opaque) out of the
    /// no-sort list and drawn in the main pass (not a shimmer), with its model bound, or a skin's bone spheres
    /// (EffectMesh.BoundNodes; every keyed skin in both data sets has them, EffectAlphaSortCensusTests). A particle's clone
    /// (<paramref name="clone"/>) takes its model bound at its own place: its bones are the clone's nodes, not the scene's.
    /// </summary>
    static void KeyOf(MeshState ms, bool clone)
    {
        var em = ms.Def; var m = em.Mesh;
        if (m.NoSort || m.Shimmer || m.Blend == BlendForm.Opaque) return;
        ms.Bones = !clone && em.BoundNodes != null;
        ms.Keyed = ms.Bones || m.Bound != null;
        if (ms.Keyed && !ms.Bones && NativeSort.On) GiveMesh(ms);
    }

    /// <summary>
    /// A skin's bound now: the bones' spheres each at its bone's world, merged in skin bone order
    /// (NiSkinningMeshModifier::UpdateModelBounds, NiSkinningMeshModifier.cpp:1036-1056). It is still to be mapped by the skin
    /// frame times the skeleton root's world inverse (EffectMesh.BoundNodes); NiBound::Merge keeps its result under a rotation,
    /// a uniform scale and a move, so that and the effect's world transform may come after the merge.
    /// </summary>
    (Vector3 c, float r) SkinBound(EffectMesh em)
    {
        var nodes = em.BoundNodes; var sp = em.BoundSpheres;
        Vector3 c = default; float r = 0;
        for (int k = 0; k < nodes.Length; k++)
        {
            var bw = World(nodes[k], t, camLocalFx);
            var bc = bw * new Vector3(sp[k * 4], sp[k * 4 + 1], sp[k * 4 + 2]);
            float br = CharacterAlphaSort.ScaleX(bw.Basis) * sp[k * 4 + 3];   // below 0 where a key turns the scale over (NiBound::Update)
            if (k == 0) { c = bc; r = br; }
            else (c, r) = AlphaSort.Merge(c, r, bc, br);
        }
        return (c, r);
    }

    /// <summary>Bone k's pose; a bone keyed to scale 0 (no rotation to read back) takes its place and the zero scale only.</summary>
    static void BonePose(Skeleton3D skel, int k, in Transform3D w)
    {
        if (Mathf.Abs(w.Basis.Determinant()) > 1e-18f) { skel.SetBonePose(k, w); return; }
        skel.SetBonePosePosition(k, w.Origin);
        skel.SetBonePoseScale(k, Vector3.Zero);
    }

    static void Show(MeshState ms, bool on) { ms.Shown = on; Draw(ms); }

    /// <summary>
    /// Draws the mesh when it is shown and something of it can be seen: most meshes of a skill's effect wait at alpha 0 for
    /// their keys or have faded out, and each cost its draw and its whole area on the GPU. Called where
    /// <see cref="MeshState.Shown"/> and where the alpha is set, so a mesh is drawn in the frame its alpha leaves 0; placement,
    /// keys and uv go on while it is not. A mesh with a glow or a shadow twin (its children) stays: the twin of an unblended
    /// one draws at any alpha.
    /// </summary>
    static void Draw(MeshState ms)
    {
        bool on = ms.Shown && !(ms.LastAlpha <= 0f && ms.ClearAtZero && ms.Glow == null && ms.Shadow == null && !ClearDrawn);
        if (on == ms.Drawn) return;
        ms.Drawn = on;
        if (on) CatchUpValues(ms);
        ms.Node.Visible = on;
    }

    /// <summary>Its material's values are not seen, so none is written: a mesh that is not drawn (a particle system's material,
    /// which has no node here, goes with its particles; Advance). A shared one is written all the same: other clones draw with it.</summary>
    static bool Idle(MeshState ms) => ms.Node != null && !ms.Drawn && !ms.Shared && !WriteIdle;

    /// <summary>
    /// The values a mesh did not write while it was not drawn, before it is drawn again: each is what its controllers give at a
    /// time and nothing of the steps between, so those of its last step are all it needs. Steps that show it bring
    /// <see cref="MeshState.At"/> up first.
    /// </summary>
    static void CatchUpValues(MeshState ms)
    {
        if (ms.AlphaBehind) WriteAlpha(ms);
        if (ms.HoBehind) HoShade(ms, ms.At, ms.AtStarted, false, ms.HoScale);
        if (ms.Behind) WriteValues(ms);
    }
#if !MS2_TESTHOOKS
    const bool WriteIdle = false, WriteDefaults = false;
#endif

#if MS2_TESTHOOKS
    /// <summary>The checks: meshes at alpha 0 are drawn too, from their next <see cref="Draw"/> on (<see cref="RedrawClear"/>: at once).</summary>
    internal static bool ClearDrawn;
    /// <summary>The checks: a mesh or system that is not drawn writes its material's values too.</summary>
    internal static bool WriteIdle;
    /// <summary>The checks: a new material's values are all set, those at the shader's defaults too (<see cref="Start(ShaderMaterial, StringName, float, float)"/>).</summary>
    internal static bool WriteDefaults;
    internal void RedrawClear()
    {
        foreach (var ms in meshes) Draw(ms);
        foreach (var ps in systems)
            if (ps.Clones != null)
                foreach (var cl in ps.Clones)
                    if (cl != null) foreach (var ms in cl.Meshes) Draw(ms);
    }
#else
    const bool ClearDrawn = false;
#endif

    /// <summary>
    /// Whether node i is hidden on this frame: it or a node above it is culled. A node with an NiVisController takes the
    /// track's value at the controller's time in place of its file flag (SetAppCulled(!bValue), NiVisController::Update,
    /// NiVisController.cpp:42-61), else its APP_CULLED flag; a culled node hides its subtree from drawing. A hidden system
    /// still simulates: the client updates a culled object and only leaves it out of the draw.
    /// </summary>
    bool Hidden(int i)
    {
        if (i < 0) return false;
        if (hidDone[i]) return hidden[i];
        var n = scene.Nodes[i];
        bool h = (n.Vis != null ? !n.Vis.At(n.VisCtl.Local(t)) : n.Culled || (lodCulled != null && lodCulled[i])) || Hidden(n.Parent);
        hidden[i] = h; hidDone[i] = true;
        return h;
    }

    /// <summary>CNifEffect::FUN_14154cf20 (nifeffectparam.cpp:1231-1257): at a step other than the one it last ran at, every node
    /// tagged "Eff_LOD=n" with n above the step is culled. A culled node stays culled (nothing un-culls it: a step raised
    /// later does not bring a part back); a node with a vis track takes the track's value each frame instead (Hidden).
    /// Once when the effect is made, and again on a change of step for an effect of duration 0 (:856-859). No allocation.</summary>
    void ApplyLod()
    {
        int level = EffectLod.Step;
        if (level == lodLevel) return;
        lodLevel = level;
        var nodes = scene.Nodes;
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i].Lod > 0 && EffectLod.Culls(nodes[i].Lod, level)) lodCulled[i] = true;
        Array.Clear(hidDone);
    }

    /// <summary>Whether a clone's master node k (a slot in MasterNodes, with its parent slots par) is hidden at the particle's
    /// age: culled by its vis track or its flag, or under such a node up to the master root. The root's own flag is not read:
    /// the clone's root is unculled when its particle is added (NiPSMeshParticleSystem::ResolveAddedParticles,
    /// NiPSMeshParticleSystem.cpp:360-372).</summary>
    bool CloneHidden(int[] nodes, int[] par, int k, float age)
    {
        for (; k >= 0; k = par[k])
        {
            var n = scene.Nodes[nodes[k]];
            if (n.Vis != null ? !n.Vis.At(n.VisCtl.Local(age)) : par[k] >= 0 && (n.Culled || (lodCulled != null && lodCulled[nodes[k]]))) return true;
        }
        return false;
    }

    Transform3D World(int i, float t, Vector3 camLocal)
    {
        if (i < 0) return Transform3D.Identity;
        if (done[i]) return world[i];
        var n = scene.Nodes[i];
        if (actorSkel != null && nodeBone[i] >= 0)
        {
            var bw = actorRootLocal * actorSkel.GetBoneGlobalPose(nodeBone[i]);
            if (n.Billboard) bw = Face(i, bw, camLocal);
            done[i] = true; world[i] = bw;
            return bw;
        }
        var l = Local(i, t);
        var p = n.Parent >= 0 ? World(n.Parent, t, camLocal) : Transform3D.Identity;
        var w = p * l;
        if (n.Billboard) w = Face(i, w, camLocal);
        done[i] = true; world[i] = w;
        return w;
    }

    /// <summary>
    /// NiBillboardNode::RotateToCamera (BillboardFace; NiBillboardNode.cpp:66-205, run from OnVisible :212-216) on billboard node
    /// <paramref name="i"/>'s world transform: the node's world rotation times the face matrix, which is a rotation in the node's
    /// own frame (m_kWorld.m_Rotate * kFaceMat, :199). The camera's position, direction, up and right go into that frame without
    /// the node's scale.
    /// </summary>
    Transform3D Face(int i, in Transform3D w, Vector3 camLocal)
    {
        if (leads) return w;   // each place turns to the camera on its own (copy_face)
        float s = w.Basis.Column0.Length();
        if (!(s > 0)) return w;
        var inv = w.Basis.Orthonormalized().Transposed();
        var (c0, c1, c2) = BillboardFace.Face(scene.Nodes[i].BillboardMode, N(inv * (camLocal - w.Origin)), N(inv * camDirFx), N(inv * camUpFx),
                                              N(inv * camRightFx), s);
        return new Transform3D(w.Basis * new Basis(G(c0), G(c1), G(c2)), w.Origin);
    }

    /// <summary>The live particles of the mesh-particle systems, and how many of them have their clone (StartClone); read by
    /// the checks.</summary>
    public int MeshParticleCount(out int cloned)
    {
        int n = 0; cloned = 0;
        foreach (var ps in systems)
        {
            if (ps.Clones == null) continue;
            n += ps.Count;
            for (int i = 0; i < ps.Count; i++) if (ps.Clones[i] != null) cloned++;
        }
        return n;
    }

    /// <summary>The index of the scene's node named <paramref name="name"/> (NiAVObject::GetObjectByName: the exact name), -1
    /// when the effect has none.</summary>
    public int NodeNamed(string name)
    {
        for (int i = 0; i < scene.Nodes.Count; i++)
            if (string.Equals(scene.Nodes[i].Name, name, StringComparison.Ordinal)) return i;
        return -1;
    }

    /// <summary>Node <paramref name="i"/>'s world point this frame (a swoosh's trail node: CSwooshEffect::UpdateTrail reads its
    /// world translate), Godot space.</summary>
    public Vector3 NodePoint(int i) => z.GlobalTransform * World(i, t, camLocalFx).Origin;

    Vector3 camLocalFx = new(0, -1000, 300);
    bool shimmerSystems;                          // a particle system draws on the shimmer layer (its bound centre needs zWorld)
    Transform3D zWorld = Transform3D.Identity;   // z's world transform this frame (Advance), for a shimmer system's bound centre
    static readonly StringName ShimmerOutside = "shimmer_outside";
    // the camera's direction, up and right in this effect's space for the billboard nodes (set each Advance)
    Vector3 camDirFx = new(0, 1, 0), camUpFx = new(0, 0, 1), camRightFx = new(1, 0, 0);
    static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 G(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>The time of the step before this one. A bipedLoop part's wrap leaves it past the new time, as the client's
    /// emitter controller keeps its last scaled time over the new start (NiPSEmitParticlesCtlr.cpp:387-400): the births up to
    /// the last key and those from the first one on both come (EmitterDef.Births).</summary>
    float stepFrom;

    float R() => (float)rng.NextDouble();
    float Spread(float v) => v * (2 * R() - 1);

    void Advance(float dt)
    {
        stepFrom = t;
        t += dt;
        if (t > life) { Finished = true; if (Release != null) Release(this); else QueueFree(); return; }
        if (LoopPeriod > 0 && t >= LoopPeriod) t %= LoopPeriod;
        long q0 = ProbeOn ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var cam = needCam ? FrameCamera() : null;
        // the effect's world transform, fetched once for the camera and the aligned quads below
        bool zIn = (needAxes || anyWorld || shimmerSystems && ShimmerPass.NearTest) && inTree;
        var zg = cam != null || zIn ? z.GlobalTransform : Transform3D.Identity;
        if (anyWorld && zIn) KeepWorld(zg);
        // A collapsed world transform (the effect or a node above it at scale 0) has no inverse: the client's NiTransform::Invert
        // (NiTransform.cpp:40-45) takes 1/scale there and gets an infinite one, so nothing under z draws; Godot's inverse
        // throws instead and the whole step was lost. Such a frame keeps the camera's place and axes in this effect's space
        // from the last usable one (all of z draws at scale 0 through it) and runs the rest of the step: time, keys, particles.
        bool collapsed = (cam != null || needAxes && zIn) && !Usable(zg);
        if (cam != null && !collapsed)
        {
            // the camera's place, right and up in this effect's space (file space), for the facing particle quads
            var inv = zg.AffineInverse();
            camLocalFx = inv * cam.GlobalPosition;
            camRightFx = (inv.Basis * cam.GlobalBasis.X).Normalized(); camUpFx = (inv.Basis * cam.GlobalBasis.Y).Normalized();
            camDirFx = (inv.Basis * -cam.GlobalBasis.Z).Normalized();   // Godot's camera looks along -Z
        }
        else if (cam == null) { camLocalFx = new Vector3(0, -1000, 300); camRightFx = new(1, 0, 0); camUpFx = new(0, 0, 1); camDirFx = new(0, 1, 0); }
        zWorld = zg;
        Vector3 camLocal = camLocalFx, camRight = camRightFx, camUp = camUpFx;
        // the file's world X and Z axes (Z goes to Godot's up) in this effect's space, for the aligned quads of world-space
        // systems (AlignedQuad: the kernels' UNIT_X / UNIT_Z defaults) and the world frame of a world-space mesh-particle
        // system (DrawClones)
        if (needAxes)
        {
            // (the first step runs in the constructor, before the effect is in the tree: its own transform until then)
            var zb = zIn ? zg.Basis : Transform.Basis * z.Transform.Basis;
            if ((!haveAxes || zb != lastAxesBasis) && !collapsed && Mathf.Abs(zb.Determinant()) > 1e-12f)
            {
                lastAxesBasis = zb; haveAxes = true;
                var zi = zb.Inverse();
                worldX = (zi * Vector3.Right).Normalized(); worldZ = (zi * Vector3.Up).Normalized();
            }
        }
        // a static node's world transform depends on neither the time nor the camera: it is kept from the first frame
        foreach (int i in dynNodes) done[i] = false;
        skinStamp++;
        if (lodRecheck && lodLevel != EffectLod.Step) ApplyLod();
        if (visDyn) Array.Clear(hidDone);
        long q1 = ProbeOn ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;

        foreach (var ms in meshes)
        {
            ms.At = t;
            bool hide = Hidden(ms.Def.Node);
            // a mesh on still bones hidden at its first placement posed nothing (PlaceBones: Repose) and is placed again
            if (!ms.Static || !ms.Placed || ms.Repose) { Place(ms, World(ms.Def.Node, t, camLocal), hide); ms.Placed = true; }
            else Show(ms, !ms.NotFinite && !hide);
            Animate(ms, t, false, externalAlpha);
        }

        long q2 = ProbeOn ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        foreach (var ps in systems)
        {
            // NiPSResetOnLoopCtlr::Update (NiPSResetOnLoopCtlr.cpp:29-50): when its scaled time goes back (the loop wrapped)
            // the system is reset before it updates: no particle is left (ResetParticleSystem, NiPSParticleSystem.cpp:
            // 217-234) and a mesh system's clones go back to the pool (NiPSMeshParticleSystem.cpp:174-201; here they stay in
            // their slots and DrawClones hides them); its first update only takes the time. STILL-OPEN: the emitters'
            // ResetTransformation has nothing to reset here, as the emitters keep no last transform.
            if (ps.Def.ResetCtl is { } rc)
            {
                double s = rc.Local(t);
                if (ps.LastScaled > s) ps.Count = 0;
                ps.LastScaled = s;
            }
            bool hide = Hidden(ps.Def.Node);
            if (ps.Node != null) { bool on = !hide && !ps.Refused; if (on != ps.Shown) { ps.Shown = on; ps.Node.Visible = on; } }
            Step(ps, dt, hide, camLocal, camRight, camUp);
            // the material's values once it is known whether anything is drawn with them; they go by the time alone, so a
            // system that has particles again takes those of this step. A mesh-particle system's clones have their own (DrawClones)
            if (ps.Shading != null && (ps.Count > 0 && ps.Shown || WriteIdle)) ShadeSystem(ps);
        }
        if (sharedDraws != null) StepSharedDraws();
        if (ProbeOn) { long q3 = System.Diagnostics.Stopwatch.GetTimestamp(); seg[0] += q1 - q0; seg[1] += q2 - q1; seg[2] += q3 - q2; }
    }

    /// <summary>A quad system's material at this step: colours, alpha, uv transforms and flipbook frame.</summary>
    void ShadeSystem(PSys ps)
    {
        var sm = ps.Shading;
        // a particle system takes no node factor (ExternalAlpha): SetNodeAlpha skips it (0x400)
        if (sm.Ho != null) { if (sm.Def.Colors.Count > 0 || sm.Def.Alpha != null || fade.Active) HoShade(sm, t, false, false, fade.Scale); }
        else
        {
            if (sm.Def.Colors.Count > 0) Shade(sm, t, false, false);
            if (sm.Def.Alpha != null || fade.Active) { float a = (float)sm.Def.Opacity(t, false) * fade.Scale; if (a != sm.LastAlpha) sm.Mat.SetShaderParameter(FxParam.Alpha, sm.LastAlpha = a); }
        }
        if (sm.Def.Uv.Count > 0) AnimateUv(sm, t, false);
        if (ps.SeqSystemUv is { Count: > 0 }) AnimateSeqSystemUv(ps);
        if (sm.Flips != null) StepFlips(sm, t, false);
    }

    /// <summary>
    /// A world-space system's particles stay where they are in the world when the effect moves (an attach type 1 part on a
    /// moving actor): NiPSParticleSystem with "World Space" on (nif.xml NiPSParticleSystem, default true) keeps its particles
    /// in world coordinates and is drawn with the identity rotation and translate (NiPSParticleSystem::UpdateWorldData,
    /// NiPSParticleSystem.cpp:509-520); its emitters emit at the emitter object's world place (NiPSBoxEmitter.cpp:100-103), so
    /// only new particles start from the moved emitter. The particles are kept in this effect's space here, so when z's world
    /// transform changes the live ones are brought back by the change (old world to new local), their velocities turned with
    /// it. A local-space system's particles move with the effect, as they live in its space.
    /// </summary>
    void KeepWorld(in Transform3D zg)
    {
        // a collapsed or non-finite transform is skipped and not kept as the last one: the particles stay in this effect's
        // space through it (drawn at scale 0) and the next usable transform carries them from the last usable one
        if (!Usable(zg)) return;
        if (haveZg && zg != lastZg)
        {
            var delta = zg.AffineInverse() * lastZg;
            foreach (var ps in systems) if (ps.Def.WorldSpace && ps.Count > 0) Carry(ps, delta);
        }
        lastZg = zg; haveZg = true;
    }

    /// <summary>
    /// <paramref name="m"/>'s inverse as the client's NiTransform::Invert (NiTransform.cpp:40-45) gives it: a transform
    /// collapsed to scale 0 (or not finite) gets 1/0 there, a non-finite inverse, where Godot's AffineInverse throws. The
    /// callers treat a non-finite result as the client's draw does: the mesh is hidden and keeps its last transform.
    /// </summary>
    static Transform3D Invert(in Transform3D m) => Usable(m) ? m.AffineInverse() : NotFinite;
    static readonly Transform3D NotFinite = new(new Basis(new Vector3(float.NaN, float.NaN, float.NaN), new Vector3(float.NaN, float.NaN, float.NaN), new Vector3(float.NaN, float.NaN, float.NaN)), new Vector3(float.NaN, float.NaN, float.NaN));

    /// <summary>Finite and not a collapsed basis (a node keyed to scale 0, or a NaN key as Magic Claw's): its inverse is
    /// finite, so the particles carried by it keep their places.</summary>
    static bool Usable(in Transform3D m) => m.IsFinite() && Mathf.Abs(m.Basis.Determinant()) > 1e-12f;

    /// <summary>The live particles moved by <paramref name="m"/>: positions by the whole transform, velocities by its basis.</summary>
    static void Carry(PSys ps, in Transform3D m)
    {
        Vector3[] pos = ps.Pos, vel = ps.Vel;
        var b = m.Basis; var o = m.Origin;
        float xx = b.X.X, xy = b.X.Y, xz = b.X.Z, yx = b.Y.X, yy = b.Y.Y, yz = b.Y.Z, zx = b.Z.X, zy = b.Z.Y, zz = b.Z.Z;
        for (int i = 0, n = ps.Count; i < n; i++)
        {
            var p = pos[i]; var v = vel[i];
            pos[i] = new Vector3(xx * p.X + yx * p.Y + zx * p.Z + o.X, xy * p.X + yy * p.Y + zy * p.Z + o.Y, xz * p.X + yz * p.Y + zz * p.Z + o.Z);
            vel[i] = new Vector3(xx * v.X + yx * v.Y + zx * v.Z, xy * v.X + yy * v.Y + zy * v.Z, xz * v.X + yz * v.Y + zz * v.Z);
        }
    }

    /// <summary>A mesh's controllers at time t: the colours and alpha (or an _HO block's), the uv transforms, the morph weights
    /// and the flipbook frame. started: every uv controller runs (a clone's, AnimateUv). <paramref name="part"/>: the node
    /// factor (<see cref="ExternalAlpha"/>) of a graph mesh, which a material with an alpha controller does not take.</summary>
    void Animate(MeshState ms, float t, bool started, float part = 1f)
    {
        var d = ms.Def;
        ms.At = t; ms.AtStarted = started;
        bool alphaScaled = fade.Active || part != 1f;
        float alphaScale = d.Alpha == null ? fade.Scale * part : fade.Scale;
        if (ms.Ho != null)
        {
            if (d.Colors.Count > 0 || d.Alpha != null || alphaScaled)
            {
                if (Idle(ms)) { ms.HoScale = alphaScale; ms.HoBehind = true; }
                else HoShade(ms, t, started, false, alphaScale);
            }
        }
        else if (d.Alpha != null || alphaScaled) SetAlpha(ms, (float)d.Opacity(t, started) * alphaScale);
        if (Idle(ms)) { ms.Behind = true; return; }
        WriteValues(ms);
    }

    /// <summary>What the controllers of a drawn mesh give at its time (MeshState.At): the colours, the uv transforms, the morph
    /// weights and the flipbook frame, each set only when it changed.</summary>
    static void WriteValues(MeshState ms)
    {
        ms.Behind = false;
        var d = ms.Def;
        if (ms.Ho == null && d.Colors.Count > 0) Shade(ms, ms.At, ms.AtStarted, false);
        if (d.Uv.Count > 0) AnimateUv(ms, ms.At, ms.AtStarted);
        if (ms.Morph != null) SetMorphWeights(ms, ms.At, false);
        if (ms.Flips != null) StepFlips(ms, ms.At, ms.AtStarted);
    }

    // the MS2_PERF_FX probe's segment counters (a measuring tool, printed by Probe; untouched when the probe is off):
    // ticks in camera, meshes, systems, buffer set, draw loop, and the particle count
    static readonly long[] seg = new long[6];

    // The uv controllers of one mesh at effect time t: each active controller replaces one component of its map's transform
    // (UvOp); a map without a static transform gets the controller's default one (TexTransform.ControllerDefault). The
    // base, glow, detail, dark and decal maps are drawn here, the normal map of an _HO technique, and a lit surface's normal
    // and gloss maps (SurfaceSetup).
    // The working transform is rebuilt from the static one each frame and the running controllers replayed over it. The
    // client instead keeps whatever UpdateValue last wrote into the map's transform, so the two differ only when one of two
    // controllers on a map stops (its range is over, or it does not run) while the other runs: here the stopped component
    // snaps back to the static value, in the client it keeps its last value (not surveyed; expected rare).
    // Which controllers run is read at load (TimeCtl.Runs): all but the manager-controlled ones of an effect, the active
    // ones of a nif attached as it is. The alpha, colour and flipbook controllers go by it too (EffectMesh.Opacity, Shade,
    // HoColors; FlipAnim.Frame).
    // A clone of a master particle runs them all: InitializeParticle starts the clone's controllers
    // (NiTimeController::StartAnimations(clone, 0), NiPSMeshParticleSystem.cpp:268), and starting one sets it active.
    static readonly TexTransform NoTransform = TexTransform.ControllerDefault();
    static void AnimateUv(MeshState ms, float t, bool started)
    {
        bool baseOn = false, glowOn = false, detailOn = false, normalOn = false, darkOn = false, decalOn = false, glossOn = false;
        foreach (var op in ms.Def.Uv)
        {
            if (!op.Ctl.Active && !started) continue;
            TexTransform w;
            if (op.Slot == ms.BaseKey && ms.BaseMap != null) { if (!baseOn) { MeshState.BaseT.CopyFrom(ms.BaseMap.Transform ?? NoTransform); baseOn = true; } w = MeshState.BaseT; }
            else if (op.Slot == "glow" && ms.GlowMap != null) { if (!glowOn) { MeshState.GlowT.CopyFrom(ms.GlowMap.Transform ?? NoTransform); glowOn = true; } w = MeshState.GlowT; }
            else if (op.Slot == "detail" && ms.DetailMap != null) { if (!detailOn) { MeshState.DetailT.CopyFrom(ms.DetailMap.Transform ?? NoTransform); detailOn = true; } w = MeshState.DetailT; }
            else if (op.Slot == "normal" && ms.NormalMap != null) { if (!normalOn) { MeshState.NormalT.CopyFrom(ms.NormalMap.Transform ?? NoTransform); normalOn = true; } w = MeshState.NormalT; }
            else if (op.Slot == "dark" && ms.DarkMap != null) { if (!darkOn) { MeshState.DarkT.CopyFrom(ms.DarkMap.Transform ?? NoTransform); darkOn = true; } w = MeshState.DarkT; }
            else if (op.Slot == "decal0" && ms.DecalMap != null) { if (!decalOn) { MeshState.DecalT.CopyFrom(ms.DecalMap.Transform ?? NoTransform); decalOn = true; } w = MeshState.DecalT; }
            else if (op.Slot == "gloss" && ms.GlossMap != null) { if (!glossOn) { MeshState.GlossT.CopyFrom(ms.GlossMap.Transform ?? NoTransform); glossOn = true; } w = MeshState.GlossT; }
            else continue;
            w.Set(op.Operation, (float)op.Curve(op.Ctl.Local(t)));
        }
        if (baseOn) SetRows(ms, MeshState.BaseT, 0, false);
        if (glowOn) SetRows(ms, MeshState.GlowT, 1, false);
        if (detailOn) SetRows(ms, MeshState.DetailT, 2, false);
        if (normalOn) SetRows(ms, MeshState.NormalT, 3, false);
        if (darkOn) SetRows(ms, MeshState.DarkT, 4, false);
        if (decalOn) SetRows(ms, MeshState.DecalT, 5, false);
        if (glossOn) SetRows(ms, MeshState.GlossT, 6, false);
    }

    // the morph's weights at effect time t as morph_w, set only when they differ from the last ones set (always when force)
    static void SetMorphWeights(MeshState ms, float t, bool force)
    {
        Span<float> w = stackalloc float[ModelBuilder.EffectMorphTargets];
        w.Clear();
        ms.Morph.WeightsAt(t, w[..ms.MorphTargets]);
        var v = new Vector4(w[0], w[1], w[2], w[3]);
        if (force || v != ms.LastW) { ms.Mat.SetShaderParameter(FxParam.MorphW, ms.LastW = v); ms.Glow?.SetShaderParameter(FxParam.MorphW, v); ms.Caster?.SetShaderParameter(FxParam.MorphW, v); }
    }

    // a map's texture transform as the shader's two rows (identity without one), map 0 base, 1 glow, 2 detail, 3 normal, 4 dark or 5 decal; a row is set only
    // when it differs from the last one set (always when force)
    static void SetRows(MeshState ms, TexTransform tt, int map, bool force)
    {
        Vector3 a = new(1, 0, 0), b = new(0, 1, 0);
        if (tt != null) { var r = MeshState.Rows; tt.Rows(r); a = new(r[0], r[1], r[2]); b = new(r[3], r[4], r[5]); }
        int k = map * 2;
        if (force || a != ms.LastRows[k]) Put(ms, RowParam(k), ms.SetRow(k, a), true, map == 0);
        if (force || b != ms.LastRows[k + 1]) Put(ms, RowParam(k + 1), ms.SetRow(k + 1, b), true, map == 0);
    }

    // a map's uv set and clamp mode. The map reads its own uv set (TEXCOORD_MASK; NiStandardMaterialDescriptor.cpp:1006,
    // the glow map's index from FindUVSetIndexForTextureEnum, ms2standardmaterial.cpp:1544): set 1 is the mesh's
    // TEXCOORD1 as UV2; a mesh without one reads set 0. STILL-OPEN: what D3D reads for a set the mesh does not have.
    static void MapSetup(ShaderMaterial mat, TexMap map, ModelMesh m, StringName uv2, StringName clamp, StringName filter)
    {
        if (map == null) return;
        Start(mat, uv2, map.UvSet == 1 && m.HasUvs1, false);
        MapModes(mat, map, clamp, filter);
    }

    /// <summary>
    /// Replaces the base map texture of the first mesh named <paramref name="meshName"/> whose NiTexturingProperty carries a
    /// base map (CPortal::ApplyMinimapTexture @0x14169ba90, portal.cpp:210-231: GetObjectByName, exact NiMesh, GetBaseMap,
    /// SetTexture). Returns true when the mesh was found and updated.
    /// </summary>
    public bool SetMeshBaseTexture(string meshName, Texture2D texture)
    {
        if (string.IsNullOrEmpty(meshName) || texture == null) return false;
        for (int i = 0; i < meshes.Count; i++)
        {
            var ms = meshes[i];
            if (!string.Equals(ms.Def.Mesh.Name, meshName, StringComparison.Ordinal)) continue;
            if (ms.BaseMap == null || ms.BaseKey != "base" || ms.Mat == null) return false;
            LeaveSame(ms);   // this one's picture is its own
            ms.Base = texture;
            if (ms.Ho == null) ms.Mat.SetShaderParameter(FxParam.HasTex, true);
            SetTexture(ms.Mat, FxParam.Tex, texture);
            ClearBaseLayer(ms);
            if (ms.Caster != null) SetTexture(ms.Caster, FxParam.Tex, texture);
            if (ms.Glow != null)
            {
                if (ms.Ho == null) ms.Glow.SetShaderParameter(FxParam.HasTex, true);
                SetTexture(ms.Glow, FxParam.Tex, texture);
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// A value a new material starts with: set only when it is not <paramref name="unset"/>, the default the shader declares
    /// for it, which the material draws with until the first set. The first set of a parameter on a material is the dear one
    /// (the engine puts its property name together and files it), and most of a mesh's forty are at their defaults.
    /// </summary>
    static void Start(ShaderMaterial mat, StringName name, float v, float unset) { if (v != unset || WriteDefaults) mat.SetShaderParameter(name, v); }
    static void Start(ShaderMaterial mat, StringName name, int v, int unset) { if (v != unset || WriteDefaults) mat.SetShaderParameter(name, v); }
    static void Start(ShaderMaterial mat, StringName name, Vector2 v, Vector2 unset) { if (v != unset || WriteDefaults) mat.SetShaderParameter(name, v); }
    static void Start(ShaderMaterial mat, StringName name, Vector3 v, Vector3 unset) { if (v != unset || WriteDefaults) mat.SetShaderParameter(name, v); }
    static void Start(ShaderMaterial mat, StringName name, bool v, bool unset) { if (v != unset || WriteDefaults) mat.SetShaderParameter(name, v); }

    /// <summary>Sets a texture parameter through a Variant disposed at once: the implicit conversion's Variant registers a
    /// disposer with GodotSharp's tracker that stays until a GC, several per effect built (the material keeps its own reference).</summary>
    static void SetTexture(ShaderMaterial mat, StringName param, Texture2D tex)
    {
        using var v = Variant.From(tex);
        mat.SetShaderParameter(param, v);
    }

    // node names, one StringName per name: a string assigned to Node.Name converts to a new tracked StringName per node built
    static readonly StringName ZName = "Z";
    static readonly NodePath ParentBones = "..", TwinBones = "../..";
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), StringName> nodeNames = new();
    static StringName NodeName(string name, string suffix = null) => nodeNames.GetOrAdd((name, suffix), k => k.Item1 + k.Item2);

    static void MapModes(ShaderMaterial mat, TexMap map, StringName clamp, StringName filter)
    {
        Start(mat, clamp, (map.ClampS ? 1 : 0) | (map.ClampT ? 2 : 0), 0);
        Start(mat, filter, map.Filter, 1);
    }

    /// <summary>The gravity, bomb and drag forces on this step, in the effect's space (see Step).</summary>
    readonly List<ParticleForces.Step> forcesNow = new();
    uint turbulence;   // the random state of the gravity turbulence (ParticleForces.RandomState)

    void Step(PSys ps, float dt, bool hide, Vector3 camLocal, Vector3 camRight, Vector3 camUp)
    {
        var d = ps.Def;
        Transform3D sysWorld = default;
        float psScale = 1f;
        // Fast path when no particles are alive before emission: skip World(d.Node), forces, colliders, and simulation
        // loop; run emitters first and only fetch sysWorld if particles are actually born (or if previous frame's
        // clones/quads still need hiding).
        if (ps.Count == 0)
        {
            bool haveSys = false;
            if (t <= emitUntil)
                for (int ei = 0; ei < d.Emitters.Count; ei++)
                {
                    var e = d.Emitters[ei];
                    if (!StepEmitter(ps, ei, e, dt)) continue;
                    if (ps.Accum[ei] >= 1 && ps.Count < ps.Pos.Length)
                    {
                        if (!haveSys)
                        {
                            sysWorld = World(d.Node, t, camLocal);
                            psScale = sysWorld.Basis.Scale.X;
                            if (ps.FollowNode && Usable(sysWorld)) { ps.LastSys = sysWorld; ps.HaveSys = true; }
                            haveSys = true;
                        }
                        var ev = EmitterValuesAt(ps, ei, e);
                        while (ps.Accum[ei] >= 1 && ps.Count < ps.Pos.Length) { ps.Accum[ei] -= 1; Emit(ps, e, in ev, camLocal, psScale); }
                    }
                    if (ps.Count >= ps.Pos.Length) ps.Accum[ei] = 0;
                }
            if (ps.Count == 0 && ps.LastCount == 0 && copies == null)
            {
                ps.HaveSys = false;
                return;
            }
            if (ps.Clones != null) { DrawClones(ps, sysWorld, psScale, hide, camLocal); return; }
            if (ps.Count == 0 && copies == null)
            {
                ps.MM.VisibleInstanceCount = 0;
                ps.LastCount = 0;
                ps.HaveSys = false;
                return;
            }
            if (!haveSys) { sysWorld = World(d.Node, t, camLocal); psScale = sysWorld.Basis.Scale.X; }
            goto drawQuads;
        }
        // The particles live in the system's model space and the system's world transform, its scale too, is applied when
        // they are drawn (NiPSParticleSystem::UpdateWorldData keeps the scale of a world-space system, NiPSParticleSystem.cpp:
        // 510-520); an emitter only rotates the velocity into that space (NiPSBoxEmitter.cpp:100-103). Here the particles
        // are kept in the effect's space, so the system node's scale multiplies their size, emitted speed and the forces.
        sysWorld = World(d.Node, t, camLocal);
        psScale = sysWorld.Basis.Scale.X;
        // A local-space system's particles live in the system node's space (NiPSParticleSystem with "World Space" off is drawn
        // with its world transform, UpdateWorldData NiPSParticleSystem.cpp:509-520), so a node keyframed in the file carries
        // the live particles with it; kept in this effect's space here, they are moved by the node's change since the last step.
        // A node keyed to scale 0 (or to a NaN) is skipped and not kept as the last place: the particles' node-space
        // places survive it, as the client keeps them in the node's space and only draws them collapsed.
        if (ps.FollowNode && Usable(sysWorld))
        {
            if (ps.HaveSys && ps.Count > 0 && sysWorld != ps.LastSys) Carry(ps, sysWorld * ps.LastSys.AffineInverse());
            ps.LastSys = sysWorld; ps.HaveSys = true;
        }
        // Forces on at this time. A bomb or drag takes its object's position and its object's rotation times its axis
        // (NiPSBombForce::Update, NiPSBombForce.cpp:59-80; NiPSDragForce::Update, NiPSDragForce.cpp:57-78); without an
        // object, or a drag with Percentage <= 0, it is left out (NiPSSimulatorForcesStep.cpp:186-226). The system's
        // space differs from the effect's by the system's transform, so distances there are the effect's over psScale:
        // the bomb's DeltaV and the drag and decay distances are scaled by psScale here.
        // Gravity's position and axis are taken the same way, and gravity without an object is left out
        // (NiPSGravityForce::Update, NiPSGravityForce.cpp:65-79); its Strength is an acceleration (scaled by psScale) and
        // its Decay is per system-space distance (divided by psScale); an NiPSGravityStrengthCtlr sets the strength
        // (ForceDef.StrengthAt). All three run in the list's order.
        // Gravity's turbulence is an acceleration too (ParticleForces.Gravity), drawn along this effect's axes.
        forcesNow.Clear();
        for (int fi = 0; fi < d.Forces.Count; fi++)
        {
            var f = d.Forces[fi];
            if (!ForceActive(ps, fi, f)) continue;
            if (f.Kind == ForceKind.Drag || f.Kind == ForceKind.Bomb || f.Kind == ForceKind.Gravity)
            {
                if (f.Node < 0 || (f.Kind == ForceKind.Drag && f.Percentage <= 0)) continue;
                var w = World(f.Node, t, camLocal);
                var dir = (w.Basis.Orthonormalized() * new Vector3((float)f.Axis.X, (float)f.Axis.Y, (float)f.Axis.Z)).Normalized();
                forcesNow.Add(new ParticleForces.Step
                {
                    Kind = f.Kind, Pos = new(w.Origin.X, w.Origin.Y, w.Origin.Z), Dir = new(dir.X, dir.Y, dir.Z),
                    DecayType = f.DecayType, SymmType = f.SymmType, ForceType = f.ForceType, Percentage = (float)f.Percentage,
                    DeltaV = (float)f.DeltaV * psScale, Strength = (float)f.StrengthAt(t) * psScale,
                    Turbulence = ParticleForces.TurbulenceAmount(f.Turbulence, f.TurbulenceScale) * psScale,
                    Decay = f.Kind == ForceKind.Gravity ? (psScale != 0 ? (float)f.Decay / psScale : 0) : (float)f.Decay * psScale,
                    Range = f.Range >= float.MaxValue ? float.MaxValue : (float)f.Range * psScale,
                    Falloff = f.RangeFalloff >= float.MaxValue ? float.MaxValue : (float)f.RangeFalloff * psScale,
                });
            }
        }
        // Colliders: the step hands the kernel the active ones (NiPSSimulatorCollidersStep.cpp:231-262), each in the
        // system's space from its object's transform (ColliderDef). Here that space is the effect's, so a collider takes
        // its object's world position, rotation and scale; one without an object stays at the system's origin, turned and
        // scaled by the system's transform.
        int nColl = 0;
        if (ps.Colliders != null)
            foreach (var c in d.ColliderList)
            {
                if (!c.Active) continue;
                var w = c.Node >= 0 ? World(c.Node, t, camLocal) : sysWorld;
                var rb = w.Basis.Orthonormalized();
                float sc = w.Basis.Scale.X;
                var o = new System.Numerics.Vector3(w.Origin.X, w.Origin.Y, w.Origin.Z);
                if (c.Sphere) ps.Colliders[nColl++] = ParticleColliders.Collider.Ball(o, sc, (float)c.Radius, (float)c.Bounce, c.DieOnCollide);
                else
                {
                    var axX = rb * new Vector3((float)c.XAxis.X, (float)c.XAxis.Y, (float)c.XAxis.Z);
                    var axY = rb * new Vector3((float)c.YAxis.X, (float)c.YAxis.Y, (float)c.YAxis.Z);
                    ps.Colliders[nColl++] = ParticleColliders.Collider.Plane(o, new(axX.X, axX.Y, axX.Z), new(axY.X, axY.Y, axY.Z), sc,
                        (float)c.Width, (float)c.Height, (float)c.Bounce, c.DieOnCollide);
                }
            }
        // simulate: the forces in their order, each on the velocity the one before left, against the step's start
        // position (ParticleForces), then the move. The forces take the step's dt, where the kernel takes each particle's
        // time since its last update (NiPSSimulatorForcesKernel.cpp:33, NiPSForceHelpers.inl). Every live particle is
        // updated every step here and a new one starts at the step's time, so the two are the same.
        int nForces = forcesNow.Count;
        for (int i = ps.Count - 1; i >= 0; i--)
        {
            var v = ps.Vel[i];
            if (nForces > 0)
            {
                var p0 = ps.Pos[i];
                var pn = new System.Numerics.Vector3(p0.X, p0.Y, p0.Z);
                var vn = new System.Numerics.Vector3(v.X, v.Y, v.Z);
                vn = ParticleForces.Apply(vn, pn, forcesNow, dt, ref turbulence);
                v = new Vector3(vn.X, vn.Y, vn.Z);
            }
            // then the colliders (ParticleColliders.Step): a particle that hits one moves to the hit and bounces, and the
            // final step moves it and ages it by the time left after the hit, then kills it past its life
            // (NiPSSimulatorKernelHelpers.inl:19-27, :242-264); one that hits a collider that kills on contact is removed.
            // The angle follows the age: the general kernel draws it as the initial angle plus the speed times the age
            // (UpdateParticleRotation, NiPSSimulatorKernelHelpers.inl:238), so it turns by the same time the age takes.
            float tLast = 0f;
            if (nColl > 0)
            {
                var p0 = ps.Pos[i];
                var pn = new System.Numerics.Vector3(p0.X, p0.Y, p0.Z);
                var vn = new System.Numerics.Vector3(v.X, v.Y, v.Z);
                if (ParticleColliders.Step(new ReadOnlySpan<ParticleColliders.Collider>(ps.Colliders, 0, nColl), ps.Tried, ref pn, ref vn, ref tLast, dt))
                { Swap(ps, i, ps.Count - 1); ps.Count--; continue; }
                ps.Pos[i] = new Vector3(pn.X, pn.Y, pn.Z); v = new Vector3(vn.X, vn.Y, vn.Z);
            }
            ps.Age[i] += dt - tLast;
            if (ps.Age[i] >= ps.Life[i]) { Swap(ps, i, ps.Count - 1); ps.Count--; continue; }
            ps.Vel[i] = v;
            ps.Pos[i] += v * (dt - tLast);
            ps.Rot[i] += ps.RotSpeed[i] * (dt - tLast);
        }
        // emit
        if (t <= emitUntil)
            for (int ei = 0; ei < d.Emitters.Count; ei++)
            {
                var e = d.Emitters[ei];
                if (!StepEmitter(ps, ei, e, dt)) continue;
                if (ps.Accum[ei] >= 1 && ps.Count < ps.Pos.Length)
                {
                    // the emitter's values at this time, its float controllers' values in place of the stored ones (EmitterDef.At)
                    var ev = EmitterValuesAt(ps, ei, e);
                    while (ps.Accum[ei] >= 1 && ps.Count < ps.Pos.Length) { ps.Accum[ei] -= 1; Emit(ps, e, in ev, camLocal, psScale); }
                }
                if (ps.Count >= ps.Pos.Length) ps.Accum[ei] = 0;
            }
        if (ps.Clones != null) { DrawClones(ps, sysWorld, psScale, hide, camLocal); return; }
        drawQuads:
        long qd = ProbeOn ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        // draw
        // The MultiMesh holds Cap instances, not the system's full capacity: multimesh_set_buffer takes exactly Cap * 20 floats
        // and copies them all (twice: the managed array to a packed array, then into the storage) and uploads them, so a
        // sparse system would copy its whole capacity every frame. Cap grows by doubling when the live count passes it and
        // shrinks when the count falls under a quarter, so the buffer is reallocated rarely, never per frame.
        int cap = ps.Cap;
        if (ps.Count > cap) cap = Math.Min(ps.Pos.Length, Math.Max(16, Math.Max(ps.Count, cap * 2)));
        else if (cap > 16 && ps.Count * 4 < cap) cap = Math.Max(16, cap / 2);
        bool resized = cap != ps.Cap;
        if (resized) { ps.Cap = cap; if (copies == null) ps.MM.InstanceCount = cap; }
        var buf = QuadBuffer(cap);
        // The system's constants are read once and the per-particle math is written out in floats: the game assembly is built
        // without the optimizer, so each Vector3/Basis operator would be a call. The operations and their order are Godot's
        // (Cross, Normalized, Length, vector * scalar), so the buffer holds the same floats as with the Godot types.
        bool sizeKeys = d.SizeKeys.Length > 0, colorKeys = d.ColorKeys.Length > 0, aligned = d.Aligned;
        // the grow and shrink ramps take the smaller of the two (ParticleSize.GrowShrink); quad particles are all of
        // generation 0, as spawners are not simulated
        bool growShrink = d.GrowTime > 0 || d.ShrinkTime > 0;
        float growTime = (float)d.GrowTime, shrinkTime = (float)d.ShrinkTime;
        int growGen = d.GrowGeneration, shrinkGen = d.ShrinkGeneration;
        // Aligned quads (AlignedQuad): the system's fixed normal and up and the kernels' defaults, in this effect's space. The
        // particles are kept here for a world-space system too, so its original world rotation is the system node's rotation
        // here and the world axes are the file's world axes brought here; a local-space system's are its own axes. The
        // client keeps the world scale out of a world-space system's data (NiPSParticleSystem::UpdateWorldData,
        // NiPSParticleSystem.cpp:509-520) and its emitters only rotate the velocity (NiPSBoxEmitter.cpp:100-103), so in both
        // spaces the client's speed is the spawned velocity here over the system's scale (AlignedQuad.ClientSpeed).
        var aN = System.Numerics.Vector3.Zero; var aU = aN; var aX = aN; var aZ = aN; var aO = aN;
        float amtU = 0f, amtV = 0f, limU = 1f, limV = 1f, restU = 1f, restV = 1f, cenU = 0f, cenV = 0f, speedScale = 1f;
        bool scaleSpeed = false, rotations = d.HasRotations, anyPer = false;
        int nMethod = d.NormalMethod, uMethod = d.UpMethod;
        if (aligned)
        {
            var r = sysWorld.Basis.Orthonormalized();
            Vector3 defX = d.WorldSpace ? worldX : r * Vector3.Right, defZ = d.WorldSpace ? worldZ : r * Vector3.Back;
            aX = new(defX.X, defX.Y, defX.Z); aZ = new(defZ.X, defZ.Y, defZ.Z); aO = new(sysWorld.Origin.X, sysWorld.Origin.Y, sysWorld.Origin.Z);
            var camN = camRight.Cross(camUp);
            if (nMethod == AlignedQuad.LocalFixed)
            {
                var v = r * new Vector3((float)d.NormalDirection.X, (float)d.NormalDirection.Y, (float)d.NormalDirection.Z);
                aN = AlignedQuad.Unitize(new(v.X, v.Y, v.Z), aX);
            }
            else if (nMethod == AlignedQuad.Camera) aN = new(camN.X, camN.Y, camN.Z);
            else { var v = r * Vector3.Back; aN = new(v.X, v.Y, v.Z); }          // the constructor's (0,0,1) (NiPSAlignedQuadGenerator.cpp:41-42)
            if (uMethod == AlignedQuad.LocalFixed)
            {
                var v = r * new Vector3((float)d.UpDirection.X, (float)d.UpDirection.Y, (float)d.UpDirection.Z);
                aU = AlignedQuad.Unitize(new(v.X, v.Y, v.Z), aZ);
            }
            else if (uMethod == AlignedQuad.Camera) aU = new(camUp.X, camUp.Y, camUp.Z);
            else { var v = r * Vector3.Up; aU = new(v.X, v.Y, v.Z); }            // the constructor's (0,1,0)
            anyPer = ((nMethod | uMethod) & AlignedQuad.PerParticle) != 0;
            amtU = AlignedQuad.NormalizedAmount(d.ScaleAmountU, d.ScaleLimitU, d.ScaleRestU);
            amtV = AlignedQuad.NormalizedAmount(d.ScaleAmountV, d.ScaleLimitV, d.ScaleRestV);
            limU = (float)d.ScaleLimitU; limV = (float)d.ScaleLimitV; restU = (float)d.ScaleRestU; restV = (float)d.ScaleRestV;
            cenU = (float)d.CenterU; cenV = (float)d.CenterV;
            scaleSpeed = amtU != 0f || amtV != 0f;
            speedScale = psScale;
        }
        var tex = ps.Tex;
        float cx = camLocal.X, cy = camLocal.Y, cz = camLocal.Z;
        float rx = camRight.X, ry = camRight.Y, rz = camRight.Z, ux = camUp.X, uy = camUp.Y, uz = camUp.Z;
        float[] age = ps.Age, life = ps.Life, psize = ps.Size, rot = ps.Rot, variance = ps.Variance;
        Vector3[] ppos = ps.Pos, pvel = ps.Vel;
        // the bounds of this frame's quads (a quad reaches |x axis| + |y axis| from its centre), for the culling box below
        float bx0 = float.MaxValue, by0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, by1 = float.MinValue, bz1 = float.MinValue;
        // the client's world bound of the quads (QuadBound): the particles' box in the bound's axes, kf from this effect's
        // space to them
        bool key = ps.Keyed && d.HasBoundUpdater && ps.Count > 0;
        var kf = key ? (d.WorldSpace ? zWorld.Basis : sysWorld.Basis.Transposed()).Orthonormalized() : Basis.Identity;
        bool kRot = kf != Basis.Identity;
        var k0 = key ? (kRot ? kf * ppos[0] : ppos[0]) : default; var k1 = k0;
        for (int i = 0; i < ps.Count; i++)
        {
            float n = life[i] > 0 ? age[i] / life[i] : 1f;     // a zero lifespan is drawn once at its end
            float size = psize[i] * psScale;
            if (sizeKeys) size *= (float)Lerp(d.SizeKeys, n);
            if (growShrink) size *= ParticleSize.GrowShrink(0, age[i], life[i], growTime, shrinkTime, growGen, shrinkGen);
            float cr = 1f, cg = 1f, cb = 1f, ca = 1f;
            if (colorKeys) ColorAt(d.ColorKeys, n, out cr, out cg, out cb, out ca);
            var pos = ppos[i];
            if (key)
            {
                var q = kRot ? kf * pos : pos;
                k0 = new Vector3(MathF.Min(k0.X, q.X - size), MathF.Min(k0.Y, q.Y - size), MathF.Min(k0.Z, q.Z - size));
                k1 = new Vector3(MathF.Max(k1.X, q.X + size), MathF.Max(k1.Y, q.Y + size), MathF.Max(k1.Z, q.Z + size));
            }
            // toCam: camera direction from the particle (Vector3.Back when on it)
            float tx = cx - pos.X, ty = cy - pos.Y, tz = cz - pos.Z, l2 = tx * tx + ty * ty + tz * tz;
            if (l2 > 1e-6f) { float l = MathF.Sqrt(l2); tx /= l; ty /= l; tz /= l; } else { tx = 0f; ty = 0f; tz = 1f; }
            float xx, xy, xz, yx, yy, yz, reach;                  // the basis X and Y columns (Z is toCam); the quad's reach
            float ox = 0f, oy = 0f, oz = 0f;                      // the aligned quad's pivot offset
            if (aligned)
            {
                var vel = pvel[i];
                var vn = new System.Numerics.Vector3(vel.X, vel.Y, vel.Z);
                float sU = 1f, sV = 1f;
                if (scaleSpeed)
                {
                    float sp = AlignedQuad.ClientSpeed(vn, speedScale);
                    sU = AlignedQuad.SpeedScale(amtU, limU, restU, sp); sV = AlignedQuad.SpeedScale(amtV, limV, restV, sp);
                }
                var qn = aN; var qu = aU;
                if (anyPer)
                    AlignedQuad.Inputs(nMethod, uMethod, rotations, aN, aU, new System.Numerics.Vector3(pos.X, pos.Y, pos.Z) - aO, vn,
                                       aX, aZ, out qn, out qu);
                AlignedQuad.Quad(qn, qu, size, sU, sV, cenU, cenV, rotations ? rot[i] : 0f, out var qx, out var qy, out var qo);
                xx = qx.X; xy = qx.Y; xz = qx.Z; yx = qy.X; yy = qy.Y; yz = qy.Z; ox = qo.X; oy = qo.Y; oz = qo.Z;
                reach = MathF.Abs(size) * (MathF.Abs(sU) + MathF.Abs(sV) + MathF.Abs(sU * cenU) + MathF.Abs(sV * cenV));
            }
            else
            {
                // Screen-aligned: every quad spans the camera's right and up (NiPSFacingQuadGenerator.cpp:337-345), its corners
                // at +-(right +- up) turned by the particle's rotation (NiPSFacingQuadGeneratorKernel.cpp:87-99): top right
                // (c + s) right + (c - s) up, so the quad's x axis is c right - s up and its y axis c up + s right.
                float c = MathF.Cos(rot[i]), s = MathF.Sin(rot[i]);
                xx = (rx * c - ux * s) * size; xy = (ry * c - uy * s) * size; xz = (rz * c - uz * s) * size;
                yx = (ux * c + rx * s) * size; yy = (uy * c + ry * s) * size; yz = (uz * c + rz * s) * size;
                reach = MathF.Abs(size) * 2f;
            }
            if (pos.X - reach < bx0) bx0 = pos.X - reach; if (pos.X + reach > bx1) bx1 = pos.X + reach;
            if (pos.Y - reach < by0) by0 = pos.Y - reach; if (pos.Y + reach > by1) by1 = pos.Y + reach;
            if (pos.Z - reach < bz0) bz0 = pos.Z - reach; if (pos.Z + reach > bz1) bz1 = pos.Z + reach;
            // one buffer write per system instead of three engine calls per particle: 12 transform floats (rows), colour, custom data
            int o = i * 20;
            buf[o] = xx; buf[o + 1] = yx; buf[o + 2] = tx; buf[o + 3] = pos.X - ox;
            buf[o + 4] = xy; buf[o + 5] = yy; buf[o + 6] = ty; buf[o + 7] = pos.Y - oy;
            buf[o + 8] = xz; buf[o + 9] = yz; buf[o + 10] = tz; buf[o + 11] = pos.Z - oz;
            buf[o + 12] = cr; buf[o + 13] = cg; buf[o + 14] = cb; buf[o + 15] = ca;
            // the texture cell's top left (AlignedQuad.TexAnim; the whole texture without texture animation)
            float cellU = 0f, cellV = 0f;
            if (tex.On) tex.Cell(age[i], life[i], variance[i], out cellU, out cellV);
            buf[o + 16] = cellU; buf[o + 17] = cellV; buf[o + 18] = 0; buf[o + 19] = 0;
        }
        if (ProbeOn) seg[4] += System.Diagnostics.Stopwatch.GetTimestamp() - qd;
        long qb = ProbeOn ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        if (ps.Count > 0 && copies == null) ps.MM.Buffer = buf;
#if MS2_TESTHOOKS
        ps.KeyAxes = kRot ? kf : Basis.Identity;
#endif
        if (key) QuadBound(ps, kf, kRot, k0, k1);
        else if (ps.Keyed && !d.HasBoundUpdater && Usable(sysWorld))
        {
            // no bound updater (20 KMS systems): the file's bound at the system's world (NiPSParticleSystem::UpdateWorldBound)
            var b = d.Bound;
            ps.KeyC = sysWorld * new Vector3(b[0], b[1], b[2]); ps.KeyR = psScale * b[3]; ps.HasKey = true;
        }
        if (ps.Keyed && ps.HasKey && copies == null) Give(ps, ps.KeyC, ps.KeyR);
        // The culling box: the quads drawn so far, grown only, by a quarter of its size past the new quads when they leave it,
        // so it is set a few times per system and not per frame. A fixed 10 km box kept every system of a field drawn
        // wherever the camera was (165 field-model systems on 02020120). Without it Godot would recompute the box from the
        // buffer on every set. The particles are drawn in this node's space, so the box is in it too.
        // a shimmer system's world bound centre, which fastshimmer mode 1 tests (WithShimmer): this frame's box of the quads
        // (before the culling box below merges it; the system's node sits at z's origin), kept on its notifier for
        // ShimmerPass.Near; the shader gets only the verdict, set when it changes (a moving system's centre moves each frame)
        if (ps.Watch != null && ps.Count > 0 && ShimmerPass.NearTest)
        {
            ps.Watch.Centre = zWorld * (new Vector3((bx0 + bx1) * 0.5f, (by0 + by1) * 0.5f, (bz0 + bz1) * 0.5f));
            ps.Watch.HasCentre = true;
            float outside = ShimmerPass.InNearBox(ps.Watch.Centre) ? 0f : 1f;
            if (outside != ps.OutsideShown) ps.Node.SetInstanceShaderParameter(ShimmerOutside, ps.OutsideShown = outside);
        }
        if (ps.Count > 0 && (!ps.HasBox || bx0 < ps.Box.Position.X || by0 < ps.Box.Position.Y || bz0 < ps.Box.Position.Z
            || bx1 > ps.Box.End.X || by1 > ps.Box.End.Y || bz1 > ps.Box.End.Z))
        {
            if (ps.HasBox)
            {
                bx0 = Math.Min(bx0, ps.Box.Position.X); by0 = Math.Min(by0, ps.Box.Position.Y); bz0 = Math.Min(bz0, ps.Box.Position.Z);
                bx1 = Math.Max(bx1, ps.Box.End.X); by1 = Math.Max(by1, ps.Box.End.Y); bz1 = Math.Max(bz1, ps.Box.End.Z);
            }
            float mx = (bx1 - bx0) * 0.25f, my = (by1 - by0) * 0.25f, mz = (bz1 - bz0) * 0.25f;
            ps.Box = new Aabb(new Vector3(bx0 - mx, by0 - my, bz0 - mz), new Vector3(bx1 - bx0 + 2 * mx, by1 - by0 + 2 * my, bz1 - bz0 + 2 * mz));
            ps.HasBox = true;
            if (copies == null) ps.MM.CustomAabb = ps.Box;
            if (ps.Watch != null) ps.Watch.Aabb = ps.Box;
        }
        if (ProbeOn) { seg[3] += System.Diagnostics.Stopwatch.GetTimestamp() - qb; seg[5] += ps.Count; }
        if (copies != null) DrawCopies(ps, buf);
        else if (ps.Count != ps.LastCount || resized) { ps.MM.VisibleInstanceCount = ps.Count; ps.LastCount = ps.Count; }
    }

    /// <summary>The buffer a system of <paramref name="cap"/> instances writes its quads to; the engine copies it at once, so one
    /// per size and thread serves every system. A buffer per system was made anew each time a burst's count grew and fell.</summary>
    static float[] QuadBuffer(int cap)
    {
        var all = quadBuffers ??= new Dictionary<int, float[]>();
        if (!all.TryGetValue(cap, out var buf)) all[cap] = buf = new float[cap * 20];
        return buf;
    }
    [ThreadStatic] static Dictionary<int, float[]> quadBuffers;

    // the copies this effect is drawn at (SetCopies), each in z's space; null when it draws once, at its own place
    Transform3D[] copies; int copyCount;
    // the drawn copies' origins' box and their largest basis scale, for DrawCopies' culling box
    Aabb copyOrigins; float copyScale;

    /// <summary>
    /// The effect draws as an instancing's shared particle systems (world/FieldInstancedParticles): each system's particles,
    /// as this effect simulates them at its own place, are drawn once at each of <paramref name="count"/> places, given in
    /// z's space (<see cref="CopyDelta"/>), and never at its own place unless one of them is the identity. The client's
    /// instanced copies hold no particle system of their own: each copy's systems are swapped for an NiMeshHWInstance of
    /// the instancing source's (EntityInstancing::FUN_1411c58d0, entityinstancing.cpp:226-262; MeshInstancing::Init collects
    /// every NiMesh of the source, the particle systems with them, meshinstancing.cpp:80-87), so every copy draws the
    /// source's particles at its own transform. Quad systems only: STILL-OPEN, a mesh-particle system (ps.Clones) still draws
    /// at the effect's own place (none in an instancing that a trigger switches, in either data set). The copies are drawn
    /// at the next step: the client's instancing updates its instances when it updates its source (UpdateNodes), and the
    /// owner steps on the frame the copies change while in view, so a copy is drawn or dropped by the next frame.
    /// </summary>
    public void SetCopies(Transform3D[] places, int count)
    {
        copies = places; copyCount = count;
        copyScale = 0;
        for (int c = 0; c < count; c++)
        {
            var b = places[c].Basis;
            copyScale = Math.Max(copyScale, Math.Max(b.X.Length(), Math.Max(b.Y.Length(), b.Z.Length())));
            var o = new Aabb(places[c].Origin, Vector3.Zero);
            copyOrigins = c == 0 ? o : copyOrigins.Merge(o);
        }
    }

    /// <summary>The transform in z's space that draws what this effect has at its own place at another placement: both as
    /// <see cref="Placed"/> gives them, under the same parent.</summary>
    public static Transform3D CopyDelta(Transform3D own, Transform3D other) => own.AffineInverse() * other;

    /// <summary>
    /// How far the particle systems reach from z's origin, in z's units: per system the farthest of its world bound (the key
    /// bound of the last step; before one, the file's bound at the system node's rest place) and its quads' culling box.
    /// For an owner that culls the systems drawn at copies on the copies' bound (FieldInstancedParticles): the client's
    /// instancing root bound merges each copy's world bound, its particle systems' with it (NiMeshHWInstance::UpdateWorldBound,
    /// NiMeshHWInstance.cpp:70-74). A bound updater system's bound before its first step (no particles yet) is taken as none.
    /// No engine call.
    /// </summary>
    public float SystemsReach()
    {
        float reach = 0;
        foreach (var ps in systems)
        {
            if (ps.HasKey) reach = MathF.Max(reach, ps.KeyC.Length() + ps.KeyR);
            else if (ps.Def.Bound is { Length: >= 4 } b)
            {
                var w = Transform3D.Identity;
                for (int i = ps.Def.Node; i >= 0; i = scene.Nodes[i].Parent) w = rest[i] * w;
                if (w.IsFinite()) reach = MathF.Max(reach, (w * new Vector3(b[0], b[1], b[2])).Length() + w.Basis.Column0.Length() * b[3]);   // a NaN node draws nothing, adds no reach
            }
            if (ps.HasBox)
            {
                Vector3 lo = ps.Box.Position.Abs(), hi = ps.Box.End.Abs();
                reach = MathF.Max(reach, new Vector3(MathF.Max(lo.X, hi.X), MathF.Max(lo.Y, hi.Y), MathF.Max(lo.Z, hi.Z)).Length());
            }
        }
        return reach;
    }

    /// <summary>z's transform under the effect's parent for an effect at <paramref name="position"/> with
    /// <paramref name="fileSpace"/> (the effect node takes only the position, z the file-space placement).</summary>
    public static Transform3D Placed(Vector3 position, Transform3D fileSpace) => new Transform3D(Basis.Identity, position) * (ZUpT * fileSpace);

    /// <summary>Steps the effect by <paramref name="dt"/> seconds now, for one whose owner runs it (process disabled).</summary>
    public void StepBy(float dt) => Tick(dt);

    /// <summary>Culling boxes written by <see cref="DrawCopies"/> so far (checks).</summary>
    public static long CopyBoxWrites;

    /// <summary>
    /// The quads of the last step (<paramref name="src"/>, ps.Count) written once per copy, each composed with the copy's transform, with a
    /// culling box over every copy's: the copies' origins grown by the system's box reach, scaled by the largest copy
    /// scale (a bound for any rotation, without a box per copy). Runs on a step, never per frame by itself.
    /// </summary>
    void DrawCopies(PSys ps, float[] src)
    {
        if (ps.MM == null) return;
        int n = ps.Count, total = n * copyCount;
        if (total == 0)
        {
            // nothing drawn, so no key: a hidden or empty instancing is not put in the alpha sort list
            // (NiInstancingUtilities::ComputeWorldBound, NiInstancingUtilities.cpp:1128-1129)
            ps.HasCopyKey = false;
            if (ps.LastCount != 0) { ps.MM.VisibleInstanceCount = 0; ps.LastCount = 0; }
            return;
        }
        // sized by the quads drawn, grown by doubling and shrunk under a quarter as the system's own buffer (ps.Cap):
        // multimesh_set_buffer copies and uploads the whole buffer, so one sized by the capacity once per member of the
        // instancing (16 quads x 159 footprints a system) cost 0.56 ms a step for about 160 quads a system
        int cap = ps.CopyBuf == null ? 0 : ps.CopyBuf.Length / 20;
        if (total > cap) cap = Math.Max(16, Math.Max(total, cap * 2));
        else if (cap > 16 && total * 4 < cap) cap = Math.Max(16, cap / 2);
        bool resized = ps.CopyBuf == null || cap * 20 != ps.CopyBuf.Length;
        if (resized)
        {
            ps.CopyBuf = new float[cap * 20];
            ps.MM.InstanceCount = cap;
        }
        float[] dst = ps.CopyBuf;
        for (int c = 0; c < copyCount; c++)
        {
            var dx = copies[c];
            var b = dx.Basis; var o = dx.Origin;
            // the 3x4 rows of the copy transform; a buffer row r is (basis row r, origin r)
            float a00 = b.X.X, a01 = b.Y.X, a02 = b.Z.X, a03 = o.X;
            float a10 = b.X.Y, a11 = b.Y.Y, a12 = b.Z.Y, a13 = o.Y;
            float a20 = b.X.Z, a21 = b.Y.Z, a22 = b.Z.Z, a23 = o.Z;
            for (int i = 0; i < n; i++)
            {
                int si = i * 20, di = (c * n + i) * 20;
                for (int col = 0; col < 4; col++)
                {
                    float m0 = src[si + col], m1 = src[si + 4 + col], m2 = src[si + 8 + col];
                    float t0 = a00 * m0 + a01 * m1 + a02 * m2, t1 = a10 * m0 + a11 * m1 + a12 * m2, t2 = a20 * m0 + a21 * m1 + a22 * m2;
                    if (col == 3) { t0 += a03; t1 += a13; t2 += a23; }
                    dst[di + col] = t0; dst[di + 4 + col] = t1; dst[di + 8 + col] = t2;
                }
                for (int k = 12; k < 20; k++) dst[di + k] = src[si + k];
            }
        }
        ps.MM.Buffer = dst;
        if (ps.HasBox)
        {
            // the farthest corner of the source's quads from its origin, at the largest copy scale
            Vector3 lo = ps.Box.Position.Abs(), hi = ps.Box.End.Abs();
            var reach = new Vector3(MathF.Max(lo.X, hi.X), MathF.Max(lo.Y, hi.Y), MathF.Max(lo.Z, hi.Z)).Length() * copyScale;
            var box = new Aabb(copyOrigins.Position - new Vector3(reach, reach, reach), copyOrigins.Size + new Vector3(2 * reach, 2 * reach, 2 * reach));
            // set only when it changes (the box grows only and the copies change on a switch), as Step sets ps.Box
            if (!ps.HasCopyBox || box != ps.CopyBox) { ps.MM.CustomAabb = ps.CopyBox = box; ps.HasCopyBox = true; CopyBoxWrites++; }
        }
        if (ps.Keyed && ps.HasKey)
        {
            CopyKey(ps);
            if (ps.HasCopyKey) Give(ps, ps.CopyKeyC, ps.CopyKeyR);
        }
        if (total != ps.LastCount || resized) { ps.MM.VisibleInstanceCount = total; ps.LastCount = total; }
    }

    /// <summary>
    /// The alpha key's bound of a system drawn at copies. The client draws each copy's systems as draws of their own, each
    /// alpha-sorted on its own world bound (the client's frame of 02000331's footprints: one draw per copy and system,
    /// interleaved per copy with that copy's dot and glow planes; each copy's mesh an NiMeshHWInstance of the source's,
    /// entityinstancing.cpp:226-262). Here one draw holds every copy, so it takes one key: the system's bound at each copy
    /// merged as NiBound::Merge merges (NiBound_Win32.cpp:26-67), the first copy's first. It gives the client's order
    /// against the copies' planes where it was measured (02000331 and 02020130, three cameras: every system on the same
    /// side of each copy's planes by the copies' own keys as by the shared keys). Between copies it is not the client's
    /// order: on 02000331 6900-9900 copy pairs per system key the other way, and at the client's camera drawing each copy's
    /// systems on their own keys moves 0.3% of the pixels by at most 33 of 255, all at the beams' feet (one draw per copy
    /// costs 8-12 times the draw calls, +0.5-1.8 ms render CPU a frame). STILL-OPEN: the systems' order between copies. The
    /// system's world bound at its own place (ps.KeyC, ps.KeyR) is its model bound at the source's transform, so each
    /// copy's is it at the copy's transform in this effect's space. Runs on a step, with the copies' quads (DrawCopies).
    /// </summary>
    void CopyKey(PSys ps)
    {
        Vector3 c = default; float r = 0;
        for (int k = 0; k < copyCount; k++)
        {
            var dx = copies[k];
            Vector3 kc = dx * ps.KeyC; float kr = dx.Basis.Column0.Length() * ps.KeyR;
            if (k == 0) { c = kc; r = kr; }
            else if (kr != 0) MergeBound(ref c, ref r, kc, kr);
        }
        ps.CopyKeyC = c; ps.CopyKeyR = r; ps.HasCopyKey = copyCount > 0;
    }

    /// <summary>NiBound::Merge (NiBound_Win32.cpp:26-67): the sphere (<paramref name="c"/>, <paramref name="r"/>) grown to hold
    /// the sphere (<paramref name="bc"/>, <paramref name="br"/>).</summary>
    internal static void MergeBound(ref Vector3 c, ref float r, Vector3 bc, float br)
    {
        var diff = c - bc;
        float lengthSqr = diff.Dot(diff), deltaRad = br - r, deltaRadSqr = deltaRad * deltaRad;
        if (deltaRad >= 0 && deltaRadSqr >= lengthSqr) { c = bc; r = br; return; }   // the other sphere holds this one
        if (deltaRad < 0 && deltaRadSqr >= lengthSqr) return;                       // this sphere holds the other
        float length = MathF.Sqrt(lengthSqr);
        if (length > 1e-6f) c = bc + (length - deltaRad) / (2f * length) * diff;   // NiBound::ms_fTolerance
        r = 0.5f * (br + length + r);
    }

    /// <summary>
    /// NiPSBoundUpdater::UpdateBound (NiPSBoundUpdater.cpp:39-165) and NiPSParticleSystem::UpdateWorldBound for a keyed quad
    /// system: the box of the live particles, each reaching its radius times its size from its position (the size the quad
    /// is drawn at), in the particles' space; the sphere around that box (its centre, half its diagonal) is the system's
    /// model bound, set only when its radius is not 0, and the world bound is it at the system's world transform. A
    /// world-space system's particles live in world axes, a local-space one's in its node's; here they are kept in this
    /// effect's space, so the box is taken in those axes (<paramref name="kf"/> turns this effect's space to them) and its
    /// centre turned back. The client bounds every particle when its update skip is 1 (the skip it computes from 0,
    /// max(1, min(skip, count / 50 + 1))); every system of both data sets has skip 0 (EffectAlphaSortCensusTests), so the
    /// staggered form is not ported. With no live particle the bound stays (the updater returns early; nothing is drawn).
    /// </summary>
    static void QuadBound(PSys ps, in Basis kf, bool kRot, Vector3 k0, Vector3 k1)
    {
        float r = (k1 - k0).Length() * 0.5f;
        if (r == 0 || !float.IsFinite(r)) return;
        var c = (k0 + k1) * 0.5f;
        ps.KeyC = kRot ? kf.Transposed() * c : c; ps.KeyR = r; ps.HasKey = true;
    }

    /// <summary>A mesh-particle system's clone tables (PSys.Clones): per generation each master node's parent slot and each
    /// master mesh's node slot in ParticleSystemDef.MasterNodes. Only the fixed-method kernel is ported (MeshAlign), with
    /// rotation axes when the system has rotations (NiPSSimulatorMeshAlignKernelFF asserts them); a system needing another
    /// draws nothing. STILL-OPEN: the other mesh-align kernels (none in either data set).</summary>
    void SetupClones(PSys ps)
    {
        var d = ps.Def;
        int n = ps.Pos.Length, gens = d.MasterNodes.Length;
        ps.Clones = new Clone[n];
        if (d.HasRotationAxes) ps.RotAxis = new System.Numerics.Vector3[n];
        ps.ParentSlot = new int[gens][]; ps.MeshSlot = new int[gens][]; ps.SharedMat = new ShaderMaterial[gens][]; ps.SharedGlow = new ShaderMaterial[gens][]; ps.Each = new CloneShare[gens][];
        for (int g = 0; g < gens; g++)
        {
            var nodes = d.MasterNodes[g]; var mi = d.MasterMeshes[g];
            var par = ps.ParentSlot[g] = new int[nodes.Length];
            for (int k = 0; k < nodes.Length; k++) par[k] = Array.IndexOf(nodes, scene.Nodes[nodes[k]].Parent);
            var slot = ps.MeshSlot[g] = new int[mi.Length];
            for (int j = 0; j < mi.Length; j++) slot[j] = Array.IndexOf(nodes, scene.Meshes[mi[j]].Node);
            ps.SharedMat[g] = new ShaderMaterial[mi.Length]; ps.SharedGlow[g] = new ShaderMaterial[mi.Length];
            var each = ps.Each[g] = new CloneShare[mi.Length];
            for (int j = 0; j < mi.Length; j++) if (EachOwn(scene.Meshes[mi[j]])) each[j] = new CloneShare { Fx = this };
        }
        ps.ClonesOk = gens > 0 && d.NormalMethod == AlignedQuad.LocalFixed && d.UpMethod == AlignedQuad.LocalFixed
                      && (!d.HasRotations || d.HasRotationAxes);
    }

    /// <summary>NiPSMeshParticleSystem::InitializeParticle (NiPSMeshParticleSystem.cpp:229-300) for the new particle i: its
    /// generation (NiRand() % generations, :240-247; STILL-OPEN: the client's NiRand sequence, every system in both data sets
    /// has one generation, MeshParticleDataTests), then the clone: the slot's own when it is of that generation (the pool's,
    /// :249-262), else a new clone of the master (:263-266), the old clone's nodes and wrappers freed with it. Its controllers start at 0 (:268, AnimateUv), it takes the system's fog-off property
    /// (UpdatePropertiesDownward, :275; EffectScene.ReadMasters sets NoFog), and its current rotation is the identity (:288).
    /// STILL-OPEN: the system's other inherited properties.</summary>
    void StartClone(PSys ps, int i)
    {
        int gens = ps.Def.MasterNodes.Length;
        if (gens == 0) return;
        int g = gens > 1 ? rng.Next(gens) : 0;
        var cl = ps.Clones[i];
        if (cl == null || cl.Gen != g)
        {
            if (cl != null)
            {
                foreach (var ms in cl.Meshes) ms.Node.QueueFree();
                FreeClone(cl);
#if MS2_TESTHOOKS
                ClonesReplaced++;
#endif
            }
            cl = ps.Clones[i] = BuildClone(ps, g);
        }
        cl.Prev0 = System.Numerics.Vector3.UnitX; cl.Prev2 = System.Numerics.Vector3.UnitZ;
        cl.Shown = false;
    }

    /// <summary>A new clone of generation g's master: its meshes, hidden until DrawClones places them. A master mesh no
    /// controller animates draws through one material for every clone (SharedMat, made with the first), and so does its glow
    /// twin (GlowTwin, SharedGlow).</summary>
    Clone BuildClone(PSys ps, int g)
    {
        var mi = ps.Def.MasterMeshes[g];
        var cl = new Clone { Gen = g, Meshes = new MeshState[mi.Length], World = new Transform3D[ps.Def.MasterNodes[g].Length] };
        var shared = ps.SharedMat[g]; var sharedGlow = ps.SharedGlow[g];
        int from = owned.Count;
        for (int j = 0; j < mi.Length; j++)
        {
            var em = scene.Meshes[mi[j]];
            if (ps.Each[g][j] is { } each) { cl.Meshes[j] = BuildEach(em, each); continue; }
            bool anim = MeshAnimated(em);
            var ms = BuildMeshState(em, anim ? null : shared[j]);
            ms.Shared = !anim;
            KeyOf(ms, true);
            if (!anim && shared[j] == null) shared[j] = ms.Mat;
            var gm = GlowTwin(ms, anim ? null : sharedGlow[j]);
            if (!anim && sharedGlow[j] == null) sharedGlow[j] = gm;
            ms.Node.Visible = false;
            z.AddChild(ms.Node);
            cl.Meshes[j] = ms;
        }
        // the wrappers made here are the clone's (released with it), but for a material it made that other clones share
        // (SharedMat, SharedGlow), which stays the effect's
        int keep = from;
        for (int k = from; k < owned.Count; k++)
        {
            var o = owned[k];
            if (o is ShaderMaterial sm && (Shares(shared, sm) || Shares(sharedGlow, sm) || Shares(ps.Each[g], sm))) owned[keep++] = o;
            else (cl.Owned ??= new List<GodotObject>()).Add(o);
        }
        owned.RemoveRange(keep, owned.Count - keep);
        return cl;
    }

    /// <summary>A clone's mesh of an animated master that shares its materials (<see cref="CloneShare"/>): the first is built
    /// whole and leaves the others its state at time 0, which they start from with a node of their own.</summary>
    MeshState BuildEach(EffectMesh em, CloneShare each)
    {
        MeshState ms;
        if (each.Start == null) ms = BuildMeshState(em, null, false, each);
        else
        {
            ms = each.Start.Another();
            var mesh = SharedMesh(mb, em, false, null);   // before the node: nobody would own the node of a mesh that fails
            ms.Node = Own(new MeshInstance3D { Mesh = mesh, MaterialOverride = ms.Mat, Name = NodeName(em.Mesh.Name ?? "mesh"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            if (em.Mesh.Shimmer) WatchShimmer(ms.Node);
        }
        ms.At3D = ms.Node.GetInstance();
        KeyOf(ms, true);
        var (mat, glow) = each.Frames[0];
        if (GlowTwin(ms, glow) is { } gm && glow == null) each.Frames[0] = (mat, gm);
        PutAll(ms);
        ms.Node.Visible = false;
        z.AddChild(ms.Node);
        return ms;
    }

    static bool Shares(CloneShare[] each, ShaderMaterial m)
    {
        foreach (var e in each)
            if (e != null) foreach (var (_, f) in e.Frames) if (ReferenceEquals(f.Mat, m) || ReferenceEquals(f.Glow, m)) return true;
        return false;
    }

    static bool Shares(ShaderMaterial[] mats, ShaderMaterial m)
    {
        foreach (var x in mats) if (ReferenceEquals(x, m)) return true;
        return false;
    }

    /// <summary>Drops a clone's own wrappers (<see cref="Clone.Owned"/>): its nodes' (freed with it) and its materials' (the
    /// nodes using them hold them until they go), as <see cref="Released"/> does for the effect's.</summary>
    static void FreeClone(Clone cl)
    {
        if (cl.Owned == null) return;
        foreach (var o in cl.Owned) o.Dispose();
        cl.Owned = null;
    }

    /// <summary>
    /// The live particles' clones this frame: NiPSMeshParticleSystem::PostUpdate (NiPSMeshParticleSystem.cpp:376-436) sets
    /// each clone's translate to the particle's position, its scale to the step's (MeshAlign.Scale over the particle's radius
    /// and size, the size from the general step's keys, grow and shrink as for the quads) and its rotation to the step's
    /// (MeshAlign.Rotation, repaired by MeshAlign.Repair), then updates it at the particle's age (UpdateDownwardPass(age),
    /// :430). The clones are children of the particle container, which takes the system's world transform
    /// (UpdateWorldData, :502-509): for a world-space system that is only its scale, the rotation and translate being cleared
    /// (NiPSParticleSystem::UpdateWorldData), so the frame there is the world's axes. The step's fixed normal and up are the
    /// system's directions, in world space turned by the system's original world rotation (NiPSSimulatorMeshAlignStep.cpp:
    /// 337-346, :388; in local space as they are, :427-458), and unitized with UNIT_X and UNIT_Z. Positions here are in the
    /// effect's space, the client's times the system's scale, so the scale is multiplied by it. A clone whose particle died is
    /// hidden (the client detaches it, RemoveParticle :326-340, and keeps it pooled).
    /// Each clone's mesh is a node of its own, as the client's is an object of its own in the sorted list (GiveMesh). STILL-OPEN: two paths that occur in neither data set (0 cases in
    /// MeshParticleDataTests' files): a transform controller on a master root would
    /// override the particle transform in the client's UpdateDownwardPass(age), where the particle transform always wins
    /// here; and with an unported kernel (!ClonesOk) StartClone still builds the clones that are never placed.
    /// </summary>
    void DrawClones(PSys ps, in Transform3D sysWorld, float psScale, bool hide, Vector3 camLocal)
    {
        var d = ps.Def;
        if (ps.ClonesOk && ps.Count > 0)
        {
            var r = sysWorld.Basis.Orthonormalized();
            var frame = d.WorldSpace ? new Basis(worldX, worldZ.Cross(worldX), worldZ) : r;
            var nd = new Vector3((float)d.NormalDirection.X, (float)d.NormalDirection.Y, (float)d.NormalDirection.Z);
            var ud = new Vector3((float)d.UpDirection.X, (float)d.UpDirection.Y, (float)d.UpDirection.Z);
            if (d.WorldSpace) { var fi = frame.Inverse(); nd = fi * (r * nd); ud = fi * (r * ud); }
            var nrm = AlignedQuad.Unitize(N(nd), System.Numerics.Vector3.UnitX);
            var up = AlignedQuad.Unitize(N(ud), System.Numerics.Vector3.UnitZ);
            bool sizeKeys = d.SizeKeys.Length > 0, growShrink = d.GrowTime > 0 || d.ShrinkTime > 0, rotations = d.HasRotations;
            float growTime = (float)d.GrowTime, shrinkTime = (float)d.ShrinkTime;
            for (int i = 0; i < ps.Count; i++)
            {
                var cl = ps.Clones[i];
                if (cl == null) continue;
                float age = ps.Age[i], lf = ps.Life[i];
                float n = lf > 0 ? age / lf : 1f;
                float mul = 1f;
                if (sizeKeys) mul *= (float)Lerp(d.SizeKeys, n);
                // a mesh particle's generation is its master's (NiPSMeshParticleSystem.cpp:236-240)
                if (growShrink) mul *= ParticleSize.GrowShrink(cl.Gen, age, lf, growTime, shrinkTime, d.GrowGeneration, d.ShrinkGeneration);
                float scale = MeshAlign.Scale(ps.Size[i], mul) * psScale;
                MeshAlign.Rotation(nrm, up, rotations, ps.Rot[i], ps.RotAxis != null ? ps.RotAxis[i] : default, out var c0, out var c1, out var c2);
                MeshAlign.Repair(ref c0, ref c1, ref c2, cl.Prev0, cl.Prev2);
                cl.Prev0 = c0; cl.Prev2 = c2;
                var nodes = d.MasterNodes[cl.Gen]; var par = ps.ParentSlot[cl.Gen]; var slot = ps.MeshSlot[cl.Gen];
                var wd = cl.World;
                for (int k = 0; k < nodes.Length; k++)
                {
                    Transform3D w;
                    if (par[k] < 0) w = new Transform3D(frame * new Basis(G(c0) * scale, G(c1) * scale, G(c2) * scale), ps.Pos[i]);
                    else w = wd[par[k]] * Local(nodes[k], age);
                    if (scene.Nodes[nodes[k]].Billboard) w = Face(nodes[k], w, camLocal);
                    wd[k] = w;
                }
                for (int j = 0; j < cl.Meshes.Length; j++)
                {
                    var ms = cl.Meshes[j];
                    int at = slot[j] >= 0 ? slot[j] : 0;
                    ms.At = age; ms.AtStarted = true;
                    Place(ms, wd[at], hide || CloneHidden(nodes, par, at, age));
                    Animate(ms, age, true);
                }
                cl.Shown = true;
            }
        }
        // the clones of the particles that died since the last frame (their slots are past the live count)
        for (int i = ps.Count; i < ps.LastCount; i++)
        {
            var cl = ps.Clones[i];
            if (cl == null || !cl.Shown) continue;
            foreach (var ms in cl.Meshes) Show(ms, false);
            cl.Shown = false;
        }
        ps.LastCount = ps.Count;
    }

    static void Swap(PSys p, int a, int b)
    {
        if (a == b) return;
        (p.Pos[a], p.Pos[b]) = (p.Pos[b], p.Pos[a]); (p.Vel[a], p.Vel[b]) = (p.Vel[b], p.Vel[a]); (p.Age[a], p.Age[b]) = (p.Age[b], p.Age[a]);
        (p.Life[a], p.Life[b]) = (p.Life[b], p.Life[a]); (p.Size[a], p.Size[b]) = (p.Size[b], p.Size[a]); (p.Rot[a], p.Rot[b]) = (p.Rot[b], p.Rot[a]);
        (p.RotSpeed[a], p.RotSpeed[b]) = (p.RotSpeed[b], p.RotSpeed[a]); (p.Variance[a], p.Variance[b]) = (p.Variance[b], p.Variance[a]);
        // a mesh particle's clone moves with it (the client moves the last particle's clone into the removed one's slot,
        // NiPSMeshParticleSystem::RemoveParticle, NiPSMeshParticleSystem.cpp:326-340)
        if (p.Clones != null) (p.Clones[a], p.Clones[b]) = (p.Clones[b], p.Clones[a]);
        if (p.RotAxis != null) (p.RotAxis[a], p.RotAxis[b]) = (p.RotAxis[b], p.RotAxis[a]);
    }

    static double Lerp((double t, double v)[] k, float n)
    {
        if (n <= k[0].t) return k[0].v;
        if (n >= k[^1].t) return k[^1].v;
        for (int i = 0; i + 1 < k.Length; i++)
            if (n >= k[i].t && n <= k[i + 1].t) { double u = (n - k[i].t) / Math.Max(k[i + 1].t - k[i].t, 1e-9); return k[i].v * (1 - u) + k[i + 1].v * u; }
        return k[^1].v;
    }

    static void ColorAt((double t, byte r, byte g, byte b, byte a)[] k, float n, out float cr, out float cg, out float cb, out float ca)
    {
        int i0 = k.Length - 1, i1 = i0; float u = 0;                // the keys around n and the weight (one key at the ends)
        if (n <= k[0].t) i0 = i1 = 0;
        else if (n < k[^1].t)
            for (int i = 0; i + 1 < k.Length; i++)
                if (n >= k[i].t && n <= k[i + 1].t) { i0 = i; i1 = i + 1; u = (float)((n - k[i].t) / Math.Max(k[i + 1].t - k[i].t, 1e-9)); break; }
        cr = k[i0].r / 255f; cg = k[i0].g / 255f; cb = k[i0].b / 255f; ca = k[i0].a / 255f;
        if (i0 == i1) return;
        // Color.Lerp: from + (to - from) * weight per channel
        cr += (k[i1].r / 255f - cr) * u; cg += (k[i1].g / 255f - cg) * u; cb += (k[i1].b / 255f - cb) * u; ca += (k[i1].a / 255f - ca) * u;
    }

    /// <summary>
    /// A point on a skinned emitter source and its direction, the client's skinned path
    /// (EmitFromSkinnedVertex / Face / Edge, NiPSMeshEmitter.cpp:446-704): the vertices <see cref="MeshSource.Pick"/> takes,
    /// each deformed by its bones this frame (<see cref="MeshSource.Deform"/> with <see cref="SkinBone"/>'s matrices), then
    /// mixed by the pick's weights; the direction is the deformed vertex normal, or the unit mean of the triangle's or edge's
    /// deformed normals, through <see cref="MeshSource.NormalDirection"/>. False when the velocity type is not normals or the
    /// part has no normals (the client then uses the emitter direction). Allocates nothing: each source's cache is made
    /// with the instance.
    /// </summary>
    bool SkinnedMeshPoint(MeshSource src, EmitterDef e, in EmitterValues v, Vector3 camLocal, out Vector3 pos, out Vector3 dir)
    {
        var part = src.Pick(e.MeshEmission, rng, out int a, out int b, out int c, out double la, out double lb, out double lc);
        var cache = skinCaches[src];   // made with the instance (the constructor)
        if (cache.Stamp != skinStamp)
        {
            // world to skin: the skin's Skeleton Transform times the inverse of its skeleton root's world, once a frame
            cache.ToSkin = src.WorldToSkin(Row(World(src.SkinRoot, t, camLocal)));
            cache.Stamp = skinStamp;
        }
        var bones = new SkinBones { Fx = this, Src = src, C = cache, Cam = camLocal };
        MeshSource.Deform(part, a, ref bones, out var p0, out var n0);
        pos = G(p0) * (float)la;
        var n = G(n0);
        if (b >= 0) { MeshSource.Deform(part, b, ref bones, out var p1, out var n1); pos += G(p1) * (float)lb; n += G(n1); }
        if (c >= 0) { MeshSource.Deform(part, c, ref bones, out var p2, out var n2); pos += G(p2) * (float)lc; n += G(n2); }
        dir = default;
        if (e.MeshVelocityType != MeshVelocity.Normals || part.Normals == null || part.Normals.Length != part.Positions.Length) return false;
        if (b >= 0 && n.LengthSquared() > 0) n = n.Normalized();
        var d = MeshSource.NormalDirection(new Vec3(n.X, n.Y, n.Z), v.DeclinationVar, v.PlanarAngleVar, rng);
        dir = new Vector3((float)d.X, (float)d.Y, (float)d.Z);
        return true;
    }

    /// <summary>A skinned emitter source's matrices this frame: its WorldToSkin, and each bone's
    /// <see cref="MeshSource.BoneMatrix"/> made on its first use in the frame (a stamp behind <see cref="skinStamp"/>,
    /// which moves on every Advance, is stale).</summary>
    sealed class SkinCache
    {
        public NMatrix ToSkin;
        public int Stamp = -1;
        public NMatrix[] Bones;
        public int[] BoneStamp;
    }

    Dictionary<MeshSource, SkinCache> skinCaches;
    int skinStamp;

    /// <summary>The bone matrices <see cref="MeshSource.Deform"/> reads for one source this frame.</summary>
    struct SkinBones : MeshSource.IBoneMatrices
    {
        public EffectInstance Fx; public MeshSource Src; public SkinCache C; public Vector3 Cam;
        public readonly NMatrix Bone(int b) => Fx.SkinBone(Src, C, b, Cam);
    }

    /// <summary>A Godot transform as a System.Numerics row-vector matrix: <c>Vector3.Transform(p, Row(x))</c> is <c>x * p</c>.</summary>
    static NMatrix Row(in Transform3D x)
    {
        var bs = x.Basis; var o = x.Origin;
        return new NMatrix(bs.Column0.X, bs.Column0.Y, bs.Column0.Z, 0, bs.Column1.X, bs.Column1.Y, bs.Column1.Z, 0,
                           bs.Column2.X, bs.Column2.Y, bs.Column2.Z, 0, o.X, o.Y, o.Z, 1);
    }

    /// <summary>Bone <paramref name="b"/>'s matrix this frame (WorldToSkin * BoneWorld * SkinToBone), from the bone node's
    /// world (World caches it), made once a frame.</summary>
    NMatrix SkinBone(MeshSource src, SkinCache c, int b, Vector3 camLocal)
    {
        if (c.BoneStamp[b] != skinStamp)
        {
            c.Bones[b] = src.BoneMatrix(b, Row(World(src.BoneNodes[b], t, camLocal)), c.ToSkin);
            c.BoneStamp[b] = skinStamp;
        }
        return c.Bones[b];
    }

    void Emit(PSys ps, EmitterDef e, in EmitterValues v, Vector3 camLocal, float psScale)
    {
        // the lifespan is drawn first; a particle already past it is not created (NiPSEmitter.cpp:139-144, its age at
        // emission is 0 here)
        float lifespan = (float)v.Lifespan + Spread((float)v.LifespanVar / 2);
        if (lifespan < 0) return;
        // a mesh emitter's pick of a null mesh ref creates no particle (NiPSMeshEmitter.cpp:103-125)
        if (e.MeshNullShare > 0 && (e.MeshNullShare >= 1 || R() < e.MeshNullShare)) return;
        int i = ps.Count++;
        ParticlesEmitted++;
        var ew = World(e.Node >= 0 ? e.Node : ps.Def.Node, t, camLocal);
        Vector3 local, normalDir = default;
        bool meshNormal = false;
        switch (e.Kind)
        {
            case EmitterKind.Box: local = new Vector3(Spread((float)e.Width / 2), Spread((float)e.Height / 2), Spread((float)e.Depth / 2)); break;
            case EmitterKind.Sphere: { Vector3 q; do q = new Vector3(Spread(1), Spread(1), Spread(1)); while (q.LengthSquared() > 1); local = q * (float)e.Radius; break; }
            case EmitterKind.Cylinder: { float a = R() * Mathf.Tau, r = Mathf.Sqrt(R()) * (float)e.Radius; local = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, Spread((float)e.Height / 2)); break; }
            case EmitterKind.Mesh when e.MeshSources != null:
            {
                // NiPSMeshEmitter: one of the mesh refs at random (NiPSMeshEmitter.cpp:108-118), a point on it by its emission
                // type, moved into place by the mesh's world transform (TransformIntoCoordinateSpace, NiPSMeshEmitter.cpp:769-823)
                var srcs = e.MeshSources;
                var src = srcs.Length == 1 ? srcs[0] : srcs[Math.Min((int)(rng.NextDouble() * srcs.Length), srcs.Length - 1)];
                var mw = World(src.Node, t, camLocal);
                Vector3 mp, mn = default;
                if (src.Skinned) meshNormal = SkinnedMeshPoint(src, e, v, camLocal, out mp, out mn);
                else
                {
                    meshNormal = src.Sample(e.MeshEmission, e.MeshVelocityType, rng, v.DeclinationVar, v.PlanarAngleVar, out var p, out var d);
                    mp = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
                    if (meshNormal) mn = new Vector3((float)d.X, (float)d.Y, (float)d.Z);
                }
                ps.Pos[i] = mw * mp;
                if (meshNormal) normalDir = (mw.Basis.Orthonormalized() * mn).Normalized();
                local = Vector3.Zero;
                goto haveMeshPos;
            }
            default: local = Vector3.Zero; break;
        }
        ps.Pos[i] = ew * local;
        haveMeshPos:
        // NiPSEmitter::ComputeDirection; speed and life spread over +-var/2 (ComputeSpeed, NiPSEmitter.cpp:139), the other
        // variances over +-var; then the speed flip (NiPSEmitter.cpp:186-193). A mesh emitter with VELOCITY_USE_NORMALS
        // takes the mesh normal (MeshSource.Sample, SkinnedMeshPoint) and VELOCITY_USE_RANDOM a random unit vector (NiPSMeshEmitter.cpp:796-806).
        Vector3 dir;
        if (meshNormal) dir = normalDir;
        else if (e.Kind == EmitterKind.Mesh && e.MeshVelocityType == MeshVelocity.Random)
        {
            dir = new Vector3(Spread(1), Spread(1), Spread(1));
            dir = dir.LengthSquared() > 0 ? dir.Normalized() : Vector3.Up;
        }
        else
        {
            double dec = v.Declination + Spread((float)v.DeclinationVar), pl = v.PlanarAngle + Spread((float)v.PlanarAngleVar);
            var dl = EmitterDef.Direction(dec, pl, ps.Def.PreRpi);
            dir = (ew.Basis.Orthonormalized() * new Vector3((float)dl.X, (float)dl.Y, (float)dl.Z)).Normalized();
        }
        float speed = (float)v.Speed + Spread((float)v.SpeedVar / 2);
        if (v.SpeedFlipRatio > 0 && R() < v.SpeedFlipRatio) speed = -speed;
        ps.Vel[i] = dir * AlignedQuad.SpawnSpeed(speed, psScale);
        ps.Life[i] = lifespan;
        ps.Size[i] = Mathf.Max(0f, (float)v.Size + Spread((float)v.SizeVar));
        ps.Age[i] = 0;
        ps.Rot[i] = (float)v.RotAngle + Spread((float)v.RotAngleVar);
        float rs = (float)v.RotSpeed + Spread((float)v.RotSpeedVar);
        if (e.RandomRotSpeedSign && R() < 0.5f) rs = -rs;
        ps.RotSpeed[i] = rs;
        if (ps.RotAxis != null)
        {
            // the emitter's axis, or a random unit one (NiPSEmitter.cpp:248-260)
            var ax = new System.Numerics.Vector3((float)e.RotAxis.X, (float)e.RotAxis.Y, (float)e.RotAxis.Z);
            if (e.RandomRotAxis)
            {
                float phi = R() * MathF.PI, zc = MathF.Cos(phi), h = MathF.Sqrt(1f - zc * zc), th = R() * 2f * MathF.PI;
                ax = new System.Numerics.Vector3(h * MathF.Cos(th), h * MathF.Sin(th), zc);
            }
            ps.RotAxis[i] = ax;
        }
        ps.Variance[i] = Spread(1f);        // NiSymmetricRandom (NiPSParticleSystem.cpp:262-265)
        if (ps.Clones != null) StartClone(ps, i);
    }
}
