using System.Buffers;

namespace Ms2.Formats.Model;

/// <summary>One array of a mesh for the time of a read: what the mesh keeps itself, or a copy out of its
/// <see cref="ModelMesh.Geometry"/> in a borrowed buffer, given back on Dispose. The properties of <see cref="ModelMesh"/> copy an
/// array out for good; who reads it once asks here.</summary>
public ref struct ArrayRead<T> where T : unmanaged
{
    T[] rented;

    /// <summary>The values, empty when the mesh has none. The buffer is another's after Dispose.</summary>
    public ReadOnlySpan<T> Values { get; private set; }

    internal ArrayRead(T[] own) => Values = own;

    internal ArrayRead(int count, out Span<T> to)
    {
        if (count == 0) { to = default; return; }
        rented = ArrayPool<T>.Shared.Rent(count);
        to = rented.AsSpan(0, count);
        Values = to;
    }

    public void Dispose()
    {
        Values = default;
        if (rented == null) return;
        ArrayPool<T>.Shared.Return(rented);
        rented = null;
    }
}

/// <summary>A morph's targets for the time of a read (<see cref="MorphAnim.Read"/>), as <see cref="ArrayRead{T}"/>.</summary>
public ref struct MorphRead
{
    readonly float[][] own;
    readonly int count;
    ArrayRead<float> all;

    /// <summary>Target 0 where the mesh's positions are not it (<see cref="MorphAnim.Base"/>), else empty.</summary>
    public ReadOnlySpan<float> Base { get; private set; }
    /// <summary>The offsets of target <paramref name="t"/> + 1 (<see cref="MorphAnim.Deltas"/>).</summary>
    public readonly ReadOnlySpan<float> this[int t] => own != null ? own[t] : all.Values.Slice((t + 1) * count, count);

    internal MorphRead(float[][] own, float[] first) { this.own = own; Base = first; }

    internal MorphRead(MeshGeometry held, int targets, bool firstIsMesh)
    {
        all = new ArrayRead<float>(held.Count(MeshArray.Targets), out var to);
        held.Copy(MeshArray.Targets, to);
        count = to.Length / targets;
        if (!firstIsMesh) Base = to[..count];
    }

    public void Dispose() { Base = default; all.Dispose(); }
}
