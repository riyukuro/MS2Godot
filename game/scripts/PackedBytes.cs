using System;
using System.Runtime.InteropServices;
using Godot;
using Godot.NativeInterop;

namespace Ms2Godot;

/// <summary>
/// Bytes handed to the engine from a span: a Variant holding the engine's own PackedByteArray of them, for a property or
/// method that takes a byte[] (AudioStreamWav.Data, Image.SetData), whose binding wants a managed array of exactly the
/// data's length (a new large-object array per call for a music segment or a pose texture). The span can be a view of a
/// reused buffer or of another element type's array. Dispose the Variant after the call.
/// </summary>
public static class PackedBytes
{
    public static Variant Of(ReadOnlySpan<byte> bytes)
    {
        // the engine only reads the bytes (a mem-copy into its new array); the writable view is the binding's parameter type
        var view = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(bytes), bytes.Length);
        using var native = Marshaling.ConvertSystemArrayToNativePackedByteArray(view);
        return Variant.CreateTakingOwnershipOfDisposableValue(VariantUtils.CreateFromPackedByteArray(native));
    }

    /// <summary>An image of <paramref name="bytes"/> (<see cref="Image.CreateFromData"/> without its byte[]).</summary>
    public static Image NewImage(int width, int height, Image.Format format, ReadOnlySpan<byte> bytes)
    {
        var image = new Image();
        using var v = Of(bytes);
        image.Call(Image.MethodName.SetData, width, height, false, (int)format, v);
        return image;
    }
}
