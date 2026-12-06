using Godot;

namespace Ms2Godot;

/// <summary>
/// PCM into an <see cref="AudioStreamWav"/> from a span (<see cref="PackedBytes"/>): the bytes go straight into the
/// engine's own array, where the Data property takes a managed array of exactly the data's length (a music segment's
/// 10-30 MB, a new large-object array per decode). The span can be a view of a reused buffer
/// (<see cref="Ms2.Audio.EventLoopPcm"/>'s kept buffers).
/// </summary>
public static class WavData
{
    public static void Set(AudioStreamWav wav, System.ReadOnlySpan<byte> pcm)
    {
        using var v = PackedBytes.Of(pcm);
        wav.Set(AudioStreamWav.PropertyName.Data, v);
    }
}
