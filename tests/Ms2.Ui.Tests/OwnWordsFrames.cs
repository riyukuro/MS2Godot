using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Counts what a window that nobody touches asks of our own texts.</summary>
static class OwnWordsFrames
{
    /// <summary>Sixty frames look no text up and allocate nothing, after the first ones. Sets the language: the caller clears it.</summary>
    public static void Idle(string what, Action frame)
    {
        int asked = 0;
        OwnWords.Tables = key => { asked++; return OwnPhoneText.Languages["de"].GetValueOrDefault(key); };
        for (int i = 0; i < 60; i++) frame();
        asked = 0;
        long least = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) frame();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(asked, Is.Zero, what + ": looked up");
        Assert.That(least, Is.Zero, what + ": bytes in 60 frames");
    }
}
