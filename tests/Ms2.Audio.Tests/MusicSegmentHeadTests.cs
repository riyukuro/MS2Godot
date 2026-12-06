using Ms2.Audio;
using NUnit.Framework;
using static Ms2.Audio.MusicSegmentHead;

namespace Ms2.Audio.Tests;

/// <summary>
/// The field music's rule for a voice's player finishing (FieldAudio.OnSlotFinished): a segment plays whole, so the end is
/// the segment's, and the current cue's voice advances the cue while an outgoing voice chains.
/// </summary>
public class MusicSegmentHeadTests
{
    [TestCase(true, SlotEnd.AdvanceCue, TestName = "the cue's voice at the segment's end advances the cue")]
    [TestCase(false, SlotEnd.ChainOutgoing, TestName = "an outgoing voice at the segment's end chains")]
    public void SlotFinished(bool currentCue, SlotEnd expected) =>
        Assert.That(OnSlotFinished(currentCue), Is.EqualTo(expected));
}
