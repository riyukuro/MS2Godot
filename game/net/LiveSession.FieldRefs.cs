using Godot;
using Ms2Godot.World;

namespace Ms2Godot.Net;

public partial class LiveSession
{
    /// <summary>The own skill book's skills listed for the field's effect preload, and their effects' sounds, the attack
    /// voice and the hit sounds of their attacks decoded ahead (FieldAudio.PredecodeOwnSounds, PredecodeHitSounds).</summary>
    void ListOwnBook()
    {
        var field = triggerFieldOf(this);
        field?.EffectPreloader?.AddBook(SkillBook);
        if (field == null || FieldAudio.Instance is not { } audio) return;
        audio.PredecodeHitSounds(field.EffectPreloader);
        if (Me.User is { } me) audio.PredecodeOwnSounds(field.EffectPreloader, me.JobCode, me.Gender);
    }

    static Field triggerFieldOf(LiveSession live) => live.triggerField != null && GodotObject.IsInstanceValid(live.triggerField) ? live.triggerField : null;
}
