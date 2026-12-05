using Godot;
using Godot.NativeInterop;

namespace Ms2Godot;

/// <summary>
/// PCM into an <see cref="AudioStreamWav"/> from a span: the bytes go straight into the engine's own array, where the
/// Data property takes a managed array of exactly the data's length (a music segment's 10-30 MB, a new large-object
/// array per decode). The span can be a view of a reused buffer (<see cref="Ms2.Audio.PcmScratch"/>).
/// </summary>
public static class WavData
{
    public static void Set(AudioStreamWav wav, System.ReadOnlySpan<byte> pcm)
    {
        // the engine only reads the bytes (a mem-copy into its new array); the writable view is the binding's parameter type
        var bytes = System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref System.Runtime.InteropServices.MemoryMarshal.GetReference(pcm), pcm.Length);
        using var native = Marshaling.ConvertSystemArrayToNativePackedByteArray(bytes);
        using var v = Variant.CreateTakingOwnershipOfDisposableValue(VariantUtils.CreateFromPackedByteArray(native));
        wav.Set(AudioStreamWav.PropertyName.Data, v);
    }
}
