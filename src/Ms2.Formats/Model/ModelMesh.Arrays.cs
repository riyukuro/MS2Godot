namespace Ms2.Formats.Model;

public sealed partial class ModelMesh
{
    /// <summary>The arrays as an outside reader holds them (<see cref="ModelData.MeshReader"/>), while none was given another
    /// value; null for a mesh read here. The array properties below copy out of it what is asked for, once.</summary>
    public MeshGeometry Geometry { get; internal set; }

    float[] positions, normals, tangents, binormals, uvs, uvs1, uvs2, uvs3, colors, weights;
    int[] joints, indices;

    /// <summary>xyz per vertex, skin space (scene root) for skinned meshes.</summary>
    public float[] Positions { get => positions ?? Out(ref positions, MeshArray.Position); set { Own(); positions = value; } }
    /// <summary>xyz per vertex, or null.</summary>
    public float[] Normals { get => normals ?? Out(ref normals, MeshArray.Normal); set { Own(); normals = value; } }
    /// <summary>xyz per vertex (normal-map tangent frame), or null.</summary>
    public float[] Tangents { get => tangents ?? Out(ref tangents, MeshArray.Tangent); set { Own(); tangents = value; } }
    /// <summary>As <see cref="Tangents"/>.</summary>
    public float[] Binormals { get => binormals ?? Out(ref binormals, MeshArray.Binormal); set { Own(); binormals = value; } }
    /// <summary>uv per vertex, or null.</summary>
    public float[] Uvs { get => uvs ?? Out(ref uvs, MeshArray.Uv0); set { Own(); uvs = value; } }
    /// <summary>The second uv set (TEXCOORD1), or null.</summary>
    public float[] Uvs1 { get => uvs1 ?? Out(ref uvs1, MeshArray.Uv1); set { Own(); uvs1 = value; } }
    /// <summary>The third uv set (TEXCOORD2), or null.</summary>
    public float[] Uvs2 { get => uvs2 ?? Out(ref uvs2, MeshArray.Uv2); set { Own(); uvs2 = value; } }
    /// <summary>The fourth uv set (TEXCOORD3), or null.</summary>
    public float[] Uvs3 { get => uvs3 ?? Out(ref uvs3, MeshArray.Uv3); set { Own(); uvs3 = value; } }
    /// <summary>rgba 0..1 per vertex, or null.</summary>
    public float[] Colors { get => colors ?? Out(ref colors, MeshArray.Color); set { Own(); colors = value; } }
    /// <summary>4 bone indices per vertex (into ModelData.Bones), skinned only.</summary>
    public int[] Joints { get => joints ?? Out(ref joints, MeshArray.Joints); set { Own(); joints = value; } }
    /// <summary>4 weights per vertex, sum 1, skinned only.</summary>
    public float[] Weights { get => weights ?? Out(ref weights, MeshArray.Weights); set { Own(); weights = value; } }
    /// <summary>Triangle list, file winding; a line mesh (<see cref="Lines"/>): one pair per line.</summary>
    public int[] Indices { get => indices ?? Out(ref indices, MeshArray.Index); set { Own(); indices = value; } }

    // what a question alone needs, with no array copied
    public bool HasTangents => Geometry?.Has(MeshArray.Tangent) ?? tangents != null;
    public bool HasNormals => Geometry?.Has(MeshArray.Normal) ?? normals != null;
    public bool HasUvs => Geometry?.Has(MeshArray.Uv0) ?? uvs != null;
    public bool HasUvs1 => Geometry?.Has(MeshArray.Uv1) ?? uvs1 != null;
    public bool HasColors => Geometry?.Has(MeshArray.Color) ?? colors != null;
    /// <summary>What the game measured as the furthest point of the mesh from its origin; NaN until then, and again once an array is set.</summary>
    public double Extent = double.NaN;

    /// <summary>The entries of <see cref="Indices"/>.</summary>
    public int IndexCount => Geometry?.Count(MeshArray.Index) ?? indices?.Length ?? 0;
    public int VertexCount => Geometry?.Vertices ?? (positions?.Length ?? 0) / 3;

    // two threads may ask at once: both copies are equal, the first one stays
    float[] Out(ref float[] field, MeshArray part)
    {
        if (Geometry is not { } g || g.Count(part) is not (> 0 and var n)) return field;
        var a = new float[n];
        g.Copy(part, a);
        return Interlocked.CompareExchange(ref field, a, null) ?? a;
    }

    int[] Out(ref int[] field, MeshArray part)
    {
        if (Geometry is not { } g || g.Count(part) is not (> 0 and var n)) return field;
        var a = new int[n];
        g.Copy(part, a);
        return Interlocked.CompareExchange(ref field, a, null) ?? a;
    }

    /// <summary>The values of an array for one read, with no copy kept; empty when the mesh has none.</summary>
    public ArrayRead<float> ReadFloats(MeshArray part)
    {
        if (Geometry is { } g)
        {
            var r = new ArrayRead<float>(g.Count(part), out var to);
            if (to.Length > 0) g.Copy(part, to);
            return r;
        }
        return new(part switch
        {
            MeshArray.Position => positions, MeshArray.Normal => normals, MeshArray.Tangent => tangents, MeshArray.Binormal => binormals,
            MeshArray.Uv0 => uvs, MeshArray.Uv1 => uvs1, MeshArray.Uv2 => uvs2, MeshArray.Uv3 => uvs3, MeshArray.Color => colors,
            MeshArray.Weights => weights, _ => throw new ArgumentOutOfRangeException(nameof(part)),
        });
    }

    /// <summary>As <see cref="ReadFloats"/>, for <see cref="Joints"/> and <see cref="Indices"/>.</summary>
    public ArrayRead<int> ReadInts(MeshArray part)
    {
        if (Geometry is { } g)
        {
            var r = new ArrayRead<int>(g.Count(part), out var to);
            if (to.Length > 0) g.Copy(part, to);
            return r;
        }
        return new(part switch { MeshArray.Joints => joints, MeshArray.Index => indices, _ => throw new ArgumentOutOfRangeException(nameof(part)) });
    }

    /// <summary>Lets go of the arrays copied out of <see cref="Geometry"/>, once a reader is done with them: the next one copies its own.
    /// A mesh without it keeps its arrays.</summary>
    public void DropCopies()
    {
        if (Geometry == null) return;
        positions = normals = tangents = binormals = uvs = uvs1 = uvs2 = uvs3 = colors = weights = null;
        joints = indices = null;
    }

    /// <summary>This mesh with other vertices: the four arrays are kept (null: none), the rest is read out of this one's
    /// <see cref="Geometry"/> when asked for.</summary>
    internal ModelMesh WithVertices(float[] at, float[] normal, float[] tangent, float[] binormal)
    {
        var o = Clone();
        if (Geometry is { } g)
        {
            o.DropCopies();
            o.Geometry = new Moved(g, at, normal, tangent, binormal);
            return o;
        }
        (o.positions, o.normals, o.tangents, o.binormals) = (at, normal, tangent, binormal);
        return o;
    }

    /// <summary>A geometry with its vertices moved (<see cref="ModelData.Posed"/>).</summary>
    sealed class Moved : MeshGeometry
    {
        readonly MeshGeometry of;
        readonly float[][] own;   // position, normal, tangent, binormal: the first four parts
        public Moved(MeshGeometry of, params float[][] own) { this.of = of; this.own = own; Vertices = of.Vertices; }
        public override int Count(MeshArray part) => (int)part < own.Length ? own[(int)part]?.Length ?? 0 : of.Count(part);
        public override void Copy(MeshArray part, Span<float> to)
        {
            if ((int)part < own.Length) own[(int)part].CopyTo(to);
            else of.Copy(part, to);
        }
        public override void Copy(MeshArray part, Span<int> to) => of.Copy(part, to);
        public override void Joints(Span<byte> used) => of.Joints(used);
    }

    /// <summary>Takes every array out of <see cref="Geometry"/> and lets go of it: the mesh is about to differ from it.</summary>
    public void Own()
    {
        Extent = double.NaN;
        if (Geometry == null) return;
        _ = (Positions, Normals, Tangents, Binormals, Uvs, Uvs1, Uvs2);
        _ = (Uvs3, Colors, Joints, Weights, Indices);
        Geometry = null;
    }
}
