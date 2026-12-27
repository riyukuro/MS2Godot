using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot.Ui;

/// <summary>
/// Plays a <see cref="SelectPose"/> on a preview character, as the client's idle state does it:
/// <list type="bullet">
/// <item>when the preview has loaded, sub state 0xe plays action 0x49 (UISceneLobbySelect::vfunc_12 ->
/// UICharacterListDialog::FUN_1418f1f10 -> PCBase::FUN_14166cc40(0xe); StateIdle::vfunc_9 -> FUN_1417ce9b0);</item>
/// <item>its end moves to sub state 0x15 and plays action 0x4a (StateIdle::EndOfSequence), which has no end branch:
/// FUN_1417cee90 plays it again whenever it is not playing, so it loops for good (a looping kf by its own cycle);</item>
/// <item>every pass of a sequence throws its keys (PCBase::TextKeyEvent @0x14166bf40, pcbase.cpp:997-1042): an "effect_" key
/// plays its effect on the character, the nif parts under its scene root ("Scene Root" parent node) after their startDelay
/// and for their duration, the soundEvent parts as the voice of its job and gender; an "emo_" key changes the face.</item>
/// <item>another character picked loads the select map again (<see cref="CharacterListScene"/>), which ends every effect
/// (CEffectService::vfunc_3 @0x1411a8210, effectservice.cpp:1990-2027), so the voice stops, also one still waiting for its
/// start delay: here when the node leaves the tree.</item>
/// </list>
/// The poses' effects hold only nif and soundEvent parts in both data sets (RcG20SelectPoseTests); another kind would not play.
/// </summary>
public sealed partial class SelectPosePlayer : Node
{
    public const string Bore = "bore", BoreIdle = "bore_idle";

    readonly SelectPose pose;
    readonly AnimationPlayer anim;
    readonly Node3D sceneRoot;
    readonly ModelBuilder builder;
    readonly PackSet packs;
    readonly EffectTable effects;
    readonly EffectOwner owner;
    readonly FaceEmotion face;
    readonly List<EffectPart> parts = new();
    readonly List<int> voices = new();     // the voices of the keys' sounds, stopped with the preview

    /// <param name="gender">The character's gender and <paramref name="jobCode"/> its job, for its voice.</param>
    /// <param name="face">The preview's face, null with no face part.</param>
    public SelectPosePlayer(SelectPose pose, AnimationPlayer anim, Node3D sceneRoot, ModelBuilder builder, PackSet packs,
        int gender, int jobCode, FaceEmotion face)
    {
        Name = "SelectPose";
        this.pose = pose; this.anim = anim; this.sceneRoot = sceneRoot; this.builder = builder; this.packs = packs; this.face = face;
        owner = SelectPose.Owner(gender, jobCode);
        effects = EffectTable.For(packs);
    }

    /// <summary>Adds the two sequences to the player's library; false when a kf is missing (the caller keeps its idle).</summary>
    public static bool AddSequences(SelectPose pose, AnimationPlayer anim, ModelBuilder builder, ModelData md, string dir)
    {
        try
        {
            var lib = anim.GetAnimationLibrary("");
            foreach (var (key, seq) in new[] { (Bore, pose.Bore), (BoreIdle, pose.BoreIdle) })
            {
                var kf = builder.LoadKf($"{dir}/{seq.Name.ToLowerInvariant()}.kf", seq.Name);
                seq.Join(kf.TextKeys);
                lib.AddAnimation(key, ClipCache.Tell(ClipCache.Build(kf, md), kf, seq.Keys));
            }
            return true;
        }
        catch (Exception ex) { GD.PushWarning("select pose: " + ex.Message); return false; }
    }

    public override void _Ready()
    {
        anim.Play(Bore);
        anim.Seek(0, true);   // evaluate the select pose immediately so frame 1 never renders in bind/A-pose (LobbyFieldScene.cs:88)
        keys.Begun(anim, Bore);
    }

    /// <summary>The preview goes (another character picked, or the scene left): its voices stop at once.</summary>
    public override void _ExitTree()
    {
        keys.Dispose();
        if (FieldAudio.Instance is { } audio && IsInstanceValid(audio))
            foreach (int voice in voices) audio.StopEffectSound(voice, false);
        voices.Clear();
    }

    /// <summary>The playing sequence's keys and its end, each pass anew (NiControllerSequence.cpp:542-589).</summary>
    readonly SequenceKeys keys = new();
    bool idles;       // action 0x4a plays, no more 0x49

    // the keys are taken here, not at the start itself: the field's sound starts after the preview is made (Field.cs, OnFieldBuilt)
    public override void _Process(double delta)
    {
        keys.NewStep();
        if (!keys.Any) return;
        var told = keys.Take();
        for (int i = 0; i < told.Length; i++)
        {
            Key(told[i].Text);
            keys.Told(i, told[i]);
        }
        keys.Taken();
        if (!keys.EndedNow || idles && anim.GetAnimation(BoreIdle).LoopMode == Animation.LoopModeEnum.Linear) return;   // 0x4a loops on by itself
        idles = true;
        anim.Play(BoreIdle);      // 0x49's end, or 0x4a played again (FUN_1417cee90)
        keys.Begun(anim, BoreIdle);
    }

    /// <summary>PCBase::TextKeyEvent for one key of the pose (the class doc).</summary>
    void Key(string key)
    {
        if (SelectPose.EffectOf(key) is not { } xml) { face?.TextKey(key, (long)Time.GetTicksMsec()); return; }
        foreach (var part in SelectPose.Parts(effects.Get(xml), owner, parts))
        {
            if (part.Type == "nif" && !string.IsNullOrEmpty(part.FilePath)) Spawn(part, part.StartDelay);
            else if (part.Type == "soundEvent" && part.SoundEvent != null && sceneRoot.GetParentOrNull<Node3D>() is { } body)
            {
                int voice = FieldAudio.Instance?.PlayEffectSound(part, owner, body.GlobalPosition, body) ?? 0;
                if (voice != 0) voices.Add(voice);
            }
        }
    }

    async void Spawn(EffectPart part, float delay)
    {
        if (delay > 0) await ToSignal(GetTree().CreateTimer(delay), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(this) || !IsInsideTree() || !IsInstanceValid(sceneRoot)) return;   // another character picked while it waited
        Node3D fx;
        try { fx = BuildEffect(part); }
        catch (Exception ex) { GD.PushWarning($"select pose effect {part.FilePath}: {ex.Message}"); return; }
        sceneRoot.AddChild(fx);
        if (part.Duration > 0)
        {
            await ToSignal(GetTree().CreateTimer(part.Duration), SceneTreeTimer.SignalName.Timeout);
            if (IsInstanceValid(fx)) fx.QueueFree();
        }
    }

    /// <summary>The effect nif under the character's scene root (EffectNif.Build).</summary>
    Node3D BuildEffect(EffectPart part) => PoseEffect(builder, packs, part);

    /// <summary>A pose part's effect nif, built once its start delay has passed (<see cref="Spawn"/> waits it), so its particle
    /// systems start at once and do not wait the delay a second time.</summary>
    internal static Node3D PoseEffect(ModelBuilder builder, PackSet packs, EffectPart part) => EffectNif.Build(builder, packs, part, 0f);
}
