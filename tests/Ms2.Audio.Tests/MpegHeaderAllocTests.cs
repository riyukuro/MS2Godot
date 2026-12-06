using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// MpegDecoder reads a frame header with no allocation: the sample rate comes from a static table, where each header made
/// a new three-entry array (every frame of every decode, the frame scan and the stream reads).
/// </summary>
public class MpegHeaderAllocTests
{
    [Test]
    public void AFrameHeaderReadAllocatesNothing()
    {
        // MPEG-1 layer III, 128 kbps, 44100 Hz, no padding: 144 * 128000 / 44100 = 417 bytes, 1152 samples
        var b = new byte[420];
        b[0] = 0xff; b[1] = 0xfb; b[2] = 0x90; b[3] = 0x00;
        Assert.That(MpegDecoder.Frame(b, 0), Is.EqualTo((417, 1152)));
        long bytes = AllocatedBytes.LeastOf(5, () => { for (int i = 0; i < 1000; i++) MpegDecoder.Frame(b, 0); });
        Assert.That(bytes, Is.Zero, "a header read allocates");
    }
}
