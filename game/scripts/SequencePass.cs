using Godot;

namespace Ms2Godot;

/// <summary>
/// The EndOfSequence of a body's sequence as a state that moves on at it reads it, whatever the sequence's cycle: the "end"
/// text key NiActorManager turns into the callback is thrown once per pass of a LOOP kf and once for a CLAMP one
/// (NiControllerSequence::ThrowAllTextKeys, NiControllerSequence.cpp:542-589), and the client never stops a looping sequence
/// for it (CAnimationManager::PlayAnimation leaves the cycle as the kf has it, animationmanager.cpp:238-290). So "played
/// once" is not a loop mode on the shared clip (<see cref="ClipCache"/>) but this: a clamped clip that stopped, or a looping
/// one whose position went back past its start into the next pass. Ended stays true once seen until the next
/// <see cref="Start"/>; the state that asked plays its next sequence there.
/// </summary>
public struct SequencePass
{
    double prev;
    bool done;

    /// <summary>The sequence (re)started from its first frame, or was moved by a seek.</summary>
    public void Start() { prev = -1; done = false; }

    /// <summary>Whether the sequence <paramref name="player"/> plays reached its end since <see cref="Start"/>: it stopped
    /// (a clamp), or its position wrapped (a loop's next pass). Read once a frame or more; it costs no allocation.</summary>
    public bool Ended(AnimationPlayer player)
    {
        if (done) return true;
        if (player == null || !player.IsPlaying()) return done = true;
        double pos = player.CurrentAnimationPosition;
        if (pos < prev) return done = true;
        prev = pos;
        return false;
    }
}
