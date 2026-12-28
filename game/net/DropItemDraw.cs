using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// Draws the dropped items whose model is a glass box with an icon in it (the grade models, <see cref="Shape"/>) as one mesh
/// with one material (shaders/drop_item.gdshader), where the model's own meshes are eleven draws an item. The items of a
/// field share the material and, as the grades' boxes have the same triangles, the mesh; what differs (the grade's colours, the
/// icon, the alpha of a removal) is a value of the instance. An item is three instances: the box's panels behind the icon, the
/// icon and the panels before it, each sorted by itself with the client's key of its meshes, so a pile looks as it does with a draw a mesh. The
/// engine draws the instances that follow each other in one call: no item joins or leaves a group.
/// An item that lies on the ground bobs and turns in the shader (<see cref="Item.Lie"/>), and costs the main thread nothing.
/// </summary>
sealed class DropItemDraw
{
    /// <summary>The rows of the shader's box_ arrays (MODELS).</summary>
    internal const int MaxModels = 8;

    static readonly StringName DropLook = "drop_look", BoxAmbient = "box_ambient", BoxDiffuse = "box_diffuse", BoxEmissive = "box_emissive",
        IconAmbient = "icon_ambient", IconDiffuse = "icon_diffuse", IconEmissive = "icon_emissive", IconTex = "icon_tex",
        DropTime = "drop_time", BoxTest = "box_test", IconTest = "icon_test", RestBob = "rest_bob", RestTurn = "rest_turn";

    static Shader shader, caster;
    /// <summary>The shader; the first ask loads its file (main thread).</summary>
    internal static Shader Shader => shader ??= GD.Load<Shader>("res://shaders/drop_item.gdshader");
    /// <summary>Its form for the sun's shadow.</summary>
    internal static Shader Caster => caster ??= new Shader { Code = Shader.Code.Insert(Shader.Code.IndexOf('\n', Shader.Code.IndexOf("shader_type", StringComparison.Ordinal)) + 1, "#define CASTER\n") };
    /// <summary>The vertex format of the mesh (the engine packs tangents beside normals).</summary>
    internal const ulong Format = (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion | (ulong)(Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatNormal | Mesh.ArrayFormat.FormatTangent
        | Mesh.ArrayFormat.FormatTexUV | Mesh.ArrayFormat.FormatTexUV2 | Mesh.ArrayFormat.FormatCustom0) | CustomFormat;
    const ulong CustomFormat = (ulong)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift;

    /// <summary>What the draws of one model share.</summary>
    internal sealed class Shape
    {
        public ArrayMesh Mesh;
        public int Row;
        public bool Casts;
        public Vector3 SortCenter;
        public float FarRadius, IconRadius, NearRadius;
        internal Maps Maps;
    }

    // the maps and values a material has besides the models' rows; one of each in the data
    internal sealed record Maps(Texture2D Base, Texture2D Gloss, Texture2D Env, Vector3 EnvU, Vector3 EnvV, int BbMode, Transform3D BbX);

    readonly Dictionary<ModelData, Shape> shapes = new();   // null for a model drawn with its own meshes
    readonly List<(float[] Vertices, ArrayMesh Mesh)> meshes = new();
    readonly Vector4[] ambient = new Vector4[MaxModels], iconAmbient = new Vector4[MaxModels], boxTest = new Vector4[MaxModels], iconTest = new Vector4[MaxModels];
    readonly Vector3[] diffuse = new Vector3[MaxModels], emissive = new Vector3[MaxModels],
        iconDiffuse = new Vector3[MaxModels], iconEmissive = new Vector3[MaxModels];
    readonly List<(Maps Maps, IconLayers Icons, ShaderMaterial Draw, ShaderMaterial Shadow)> materials = new();
    int rows;

    /// <summary>The materials made, for the checks.</summary>
    internal int MaterialCount => materials.Count * 2;
    /// <summary>The meshes made, for the checks.</summary>
    internal int MeshCount => meshes.Count;

    /// <summary>The shape of <paramref name="md"/>, made at the first ask from <paramref name="built"/>, the model as
    /// <see cref="ModelBuilder.Build(ModelData, string)"/> gives it; null when the model is not a glass box with an icon, which then keeps its own meshes.</summary>
    internal Shape Of(ModelData md, Node3D built = null)
    {
        if (shapes.TryGetValue(md, out var kept) || built == null) return kept;
        return shapes[md] = PathTracer.EngineOn ? null : Make(md, built);   // the traced forms bind no array textures
    }

    static bool Plain(ModelMesh m) => m.Blend == BlendForm.Mix && m.ZTest && !m.ZWrite && m.Cull == FaceCull.None && !m.Skinned && !m.Shimmer && !m.SpecularOn
        && m.HasNormals && m.HasUvs && m.Morph == null && m.AlphaAnim == null && !m.HasAlphaController && !m.VertexColors.Any && !m.LightingE && !m.AlphaBoost && !m.NoFog
        && !m.Textures.ContainsKey("normal") && !m.Textures.ContainsKey("glow") && ModelBuilder.LightForm(m) == 1 && !ModelBuilder.MapUv(m) && m.Bound != null;

    Shape Make(ModelData md, Node3D built)
    {
        if (rows == MaxModels || md.Meshes.Count < 2) return null;
        ModelMesh icon = null, box = null;
        foreach (var m in md.Meshes)
        {
            if (!Plain(m) || m.NoShadow != md.Meshes[0].NoShadow) return null;
            if (m.Name.StartsWith("Item_Icon", StringComparison.OrdinalIgnoreCase)) { if (icon != null) return null; icon = m; }
            else if (m.ActiveMaterial != "MS2GlassMaterial" || m.Billboard >= 0 || m.EnvMap == null) return null;
            else box ??= m;
        }
        if (icon is not { Billboard: >= 0, EnvMap: null } || icon.ActiveMaterial == "MS2GlassMaterial" || box == null) return null;

        var skeleton = Under<Skeleton3D>(built).First();
        var toVisual = ((Node3D)skeleton.GetParent()).Transform * skeleton.Transform;
        Transform3D At(ModelMesh m) => toVisual * (m.ParentBone >= 0 ? skeleton.GetBoneGlobalRest(skeleton.FindBone(md.Bones[m.ParentBone].SkeletonName)) : Transform3D.Identity) * ModelBuilder.ToGodot(m.Local);
        var nodes = Under<MeshInstance3D>(built).Where(static n => n.HasMeta(ModelBuilder.MeshIndexMeta)).ToDictionary(static n => n.GetMeta(ModelBuilder.MeshIndexMeta).AsInt32());
        ShaderMaterial Own(ModelMesh m) => (ShaderMaterial)nodes[md.Meshes.IndexOf(m)].Mesh.SurfaceGetMaterial(0);

        // every panel has the one material, and reflects along the same axes
        var env = At(box).Basis;
        Vector3 envU = env * V3(box.EnvU), envV = env * V3(box.EnvV);
        var own = Own(box);
        foreach (var m in md.Meshes)
        {
            if (m == icon) continue;
            var o = Own(m);
            foreach (var p in new[] { ShaderParam.BaseTex, ShaderParam.GlossTex, ShaderParam.EnvTex, ShaderParam.MatAmbient, ShaderParam.MatDiffuse, ShaderParam.Emissive, ShaderParam.MatAlpha,
                ShaderParam.AlphaTest, ShaderParam.AlphaRef, ShaderParam.AlphaClip })
                if (!Equals(o.GetShaderParameter(p).Obj, own.GetShaderParameter(p).Obj)) return null;
            var basis = At(m).Basis;
            if (!(basis * V3(m.EnvU)).IsEqualApprox(envU) || !(basis * V3(m.EnvV)).IsEqualApprox(envV)) return null;
        }
        if (own.GetShaderParameter(ShaderParam.GlossTex).Obj is not Texture2D gloss || own.GetShaderParameter(ShaderParam.BaseTex).Obj is not Texture2D baseMap
            || own.GetShaderParameter(ShaderParam.EnvTex).Obj is not Texture2D envMap) return null;

        var iconAt = At(icon);
        var drawn = Own(icon);
        var maps = new Maps(baseMap, gloss, envMap, envU, envV, icon.BillboardMode, ModelBuilder.ToGodot(icon.InBillboard) * iconAt.AffineInverse());

        static Vector3 Colour(ShaderMaterial s, StringName p) => s.GetShaderParameter(p).AsVector3();
        (ambient[rows], iconAmbient[rows]) = (V4(Colour(own, ShaderParam.MatAmbient), box.MaterialAlpha), V4(Colour(drawn, ShaderParam.MatAmbient), icon.MaterialAlpha));
        (diffuse[rows], iconDiffuse[rows]) = (Colour(own, ShaderParam.MatDiffuse), Colour(drawn, ShaderParam.MatDiffuse));
        (emissive[rows], iconEmissive[rows]) = (Colour(own, ShaderParam.Emissive), Colour(drawn, ShaderParam.Emissive));
        static Vector4 Test(ModelMesh m, ShaderMaterial s) => m.AlphaTests ? V4(s.GetShaderParameter(ShaderParam.AlphaClip).AsVector3(), s.GetShaderParameter(ShaderParam.AlphaRef).AsSingle()) : Vector4.Zero;
        (boxTest[rows], iconTest[rows]) = (Test(box, own), Test(icon, drawn));

        var mesh = MeshOf(Vertices(md, icon, At, out var low, out var high), iconAt, icon);
        var middle = (low + high) / 2;
        var shape = new Shape { Mesh = mesh, Row = rows++, Maps = maps, Casts = nodes.Values.Any(static n => n.GetNodeOrNull(n.Name + ModelBuilder.ShadowSuffix) != null) };
        // the client's sort key of a mesh is the depth of its bound's centre less its radius. The far and the near side take one
        // key each for their panels: from the box's middle, a panel's distance at the angle of a box seen along its diagonal
        shape.SortCenter = middle;
        float panel = 0;
        foreach (var m in md.Meshes) if (m != icon) panel = Mathf.Max(panel, m.Bound[3] * At(m).Basis.X.Length());
        float away = (high - low).X / 2 / Mathf.Sqrt(3);
        shape.IconRadius = icon.Bound[3] * iconAt.Basis.X.Length();
        (shape.FarRadius, shape.NearRadius) = (Mathf.Min(panel - away, shape.IconRadius - 1), Mathf.Max(panel + away, shape.IconRadius + 1));
        foreach (var (_, _, draw, shadow) in materials) { Rows(draw); Rows(shadow); }
        return shape;
    }

    void Rows(ShaderMaterial m)
    {
        m.SetShaderParameter(BoxAmbient, ambient);
        m.SetShaderParameter(BoxDiffuse, diffuse);
        m.SetShaderParameter(BoxEmissive, emissive);
        m.SetShaderParameter(IconAmbient, iconAmbient);
        m.SetShaderParameter(IconDiffuse, iconDiffuse);
        m.SetShaderParameter(IconEmissive, iconEmissive);
        m.SetShaderParameter(BoxTest, boxTest);
        m.SetShaderParameter(IconTest, iconTest);
    }

    static Vector3 V3(float[] v) => new(v[0], v[1], v[2]);
    static Vector4 V4(Vector3 v, float w) => new(v.X, v.Y, v.Z, w);

    static IEnumerable<T> Under<T>(Node n)
    {
        if (n is T t) yield return t;
        for (int i = 0; i < n.GetChildCount(); i++) foreach (var c in Under<T>(n.GetChild(i))) yield return c;
    }

    const int Floats = 13;   // position, normal, uv, part, key

    /// <summary>The triangles in the model's space, the box's, then the icon's, each by their place, so that grades whose files list
    /// them in another order give the same mesh; with the corners of the box.</summary>
    static float[] Vertices(ModelData md, ModelMesh icon, Func<ModelMesh, Transform3D> at, out Vector3 low, out Vector3 high)
    {
        var box = new List<float[]>();
        var flat = new List<float[]>();
        low = new(float.MaxValue, float.MaxValue, float.MaxValue); high = -low;
        foreach (var m in md.Meshes)
        {
            if (m == icon) continue;
            var x = at(m);
            for (int i = 0; i + 2 < m.Positions.Length; i += 3)
            {
                var p = x * new Vector3(m.Positions[i], m.Positions[i + 1], m.Positions[i + 2]);
                low = low.Min(p); high = high.Max(p);
            }
        }
        Vector4 Bound(ModelMesh m) => V4(at(m) * new Vector3(m.Bound[0], m.Bound[1], m.Bound[2]), m.Bound[3] * at(m).Basis.X.Length());
        foreach (var m in md.Meshes)
        {
            var x = at(m);
            var key = Bound(m) - Bound(icon);
            for (int t = 0; t + 2 < m.Indices.Length; t += 3)
            {
                Vector3 P(int c) { int i = m.Indices[t + c] * 3; return x * new Vector3(m.Positions[i], m.Positions[i + 1], m.Positions[i + 2]); }
                var tri = new float[Floats * 3];
                for (int c = 0; c < 3; c++)
                {
                    int i = m.Indices[t + c];
                    var p = P(c);
                    var n = (x.Basis * new Vector3(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2])).Normalized();
                    new[] { p.X, p.Y, p.Z, n.X, n.Y, n.Z, m.Uvs[i * 2], m.Uvs[i * 2 + 1], m == icon ? 0f : 1f, key.X, key.Y, key.Z, key.W }.CopyTo(tri, c * Floats);
                }
                (m == icon ? flat : box).Add(tri);
            }
        }
        static int ByPlace(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++) if (MathF.Round(a[i] * 16) is var x && MathF.Round(b[i] * 16) is var y && x != y) return x.CompareTo(y);
            return 0;
        }
        box.Sort(ByPlace);
        flat.Sort(ByPlace);
        var all = new List<float>();
        foreach (var tri in box) all.AddRange(tri);
        foreach (var tri in flat) all.AddRange(tri);
        return all.ToArray();
    }

    const float Same = 2e-3f;
    const float Bob = 20f;   // more than half the bounce height of a style that lies in the shader (Lies)

    ArrayMesh MeshOf(float[] v, Transform3D iconAt, ModelMesh icon)
    {
        foreach (var (made, kept) in meshes)
            if (made.Length == v.Length && made.AsSpan().SequenceEqual(v, Close.Instance)) return kept;
        int n = v.Length / Floats;
        var pos = new Vector3[n]; var normal = new Vector3[n]; var uv = new Vector2[n]; var part = new Vector2[n]; var key = new float[n * 4];
        for (int i = 0, o = 0; i < n; i++, o += Floats)
        {
            pos[i] = new(v[o], v[o + 1], v[o + 2]); normal[i] = new(v[o + 3], v[o + 4], v[o + 5]);
            uv[i] = new(v[o + 6], v[o + 7]); part[i] = new(v[o + 8], 0);
            Array.Copy(v, o + 9, key, i * 4, 4);
        }
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = pos; arrays[(int)Mesh.ArrayType.Normal] = normal;
        arrays[(int)Mesh.ArrayType.TexUV] = uv; arrays[(int)Mesh.ArrayType.TexUV2] = part; arrays[(int)Mesh.ArrayType.Custom0] = key;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)CustomFormat);
        // the culling box holds the item at every turn and bob
        var bounds = mesh.GetAabb().Merge(iconAt * ModelBuilder.BillboardAabb(icon));
        float side = Mathf.Max(bounds.Position.Length(), bounds.End.Length());
        mesh.CustomAabb = new Aabb(-side, bounds.Position.Y - Bob, -side, 2 * side, bounds.Size.Y + 2 * Bob, 2 * side);
        meshes.Add((v, mesh));
        return mesh;
    }

    sealed class Close : IEqualityComparer<float>
    {
        public static readonly Close Instance = new();
        public bool Equals(float a, float b) => MathF.Abs(a - b) <= Same;
        public int GetHashCode(float v) => 0;
    }

    /// <summary>A dropped item's draw: its node, and the values it was given.</summary>
    internal sealed class Item
    {
        public MeshInstance3D Node;
        internal IconLayers Icons;
        internal int Layer;
        internal int Row;
        internal Vector4 Look;
        internal ShaderMaterial Shadow;
        internal bool Casts;
        internal readonly MeshInstance3D[] Parts = new MeshInstance3D[4];   // the icon, the far side, the near side, the caster

        /// <summary>It lies on the ground: the shader moves it.</summary>
        public bool Lies => Look.W >= 0;

        /// <summary>SetNodeAlpha's factor on the item (<see cref="NodeFade"/>).</summary>
        public void Alpha(float alpha) { Look.Z = alpha; Write(); }

        /// <summary>The item came to rest at <paramref name="since"/> on <see cref="Tick"/>'s clock where its node stands, unturned.</summary>
        public void Lie(float since) { Look.W = Mathf.Max(since, 0f); Write(); }

        /// <summary>Its node carries it again.</summary>
        public void Rise() { Look.W = -1; Write(); }

        internal void Write()
        {
            for (int part = 0; part < Parts.Length; part++)
                if (Parts[part] is { } p) { Look.X = Row + MaxModels * part; p.SetInstanceShaderParameter(DropLook, Look); }
        }

        /// <summary>The mesh that casts the item's shadow, made when the shadow option first asks for one.</summary>
        public void Caster()
        {
            if (!Casts || Parts[Whole] != null) return;
            Node.AddChild(Parts[Whole] = new MeshInstance3D { Name = Node.Name + ModelBuilder.ShadowSuffix, Mesh = Node.Mesh, MaterialOverride = Shadow, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly });
            Write();
        }

        /// <summary>The item goes: its icon's layer may take another.</summary>
        public void Free() { Icons?.Release(Layer); Icons = null; }
    }

    /// <summary>An item of <paramref name="shape"/> with the icon <paramref name="key"/>, whose pixels <paramref name="read"/> gives at its first use;
    /// null without an icon.</summary>
    internal Item Add(Shape shape, string key, Func<string, Image> read)
    {
        if (IconOf(key, read) is not { } at) return null;
        var (draw, shadow) = MaterialOf(shape.Maps, at.Icons);
        var item = new Item { Icons = at.Icons, Layer = at.Layer, Row = shape.Row, Look = new Vector4(0, at.Layer, 1, -1), Shadow = shadow, Casts = shape.Casts };
        MeshInstance3D Part(int part, StringName name, float radius)
        {
            var node = item.Parts[part] = new MeshInstance3D { Name = name, Mesh = shape.Mesh, MaterialOverride = draw, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            if (NativeSort.On) NativeSort.Sphere(node.GetInstance(), shape.SortCenter, radius);
            item.Node?.AddChild(node);
            return node;
        }
        item.Node = Part(Icon, IconName, shape.IconRadius);
        Part(Far, FarName, shape.FarRadius);
        Part(Near, NearName, shape.NearRadius);
        item.Write();
        return item;
    }

    const int Icon = 0, Far = 1, Near = 2, Whole = 3;
    static readonly StringName IconName = "Item_Icon", FarName = "Item_Box_Far", NearName = "Item_Box_Near";

    /// <summary>The period of the bob of the items that lie, s.</summary>
    internal float Period => lying?.BouncePeriod ?? 1f;

    DropStyle lying;   // the style whose rest the materials hold

    /// <summary>Whether an item of <paramref name="style"/> can lie in the shader: the first such style's values are the materials', and all
    /// ordinary items have one style. Its turn is about the up axis.</summary>
    internal bool Lies(DropStyle style)
    {
        if (ReferenceEquals(style, lying)) return true;
        if (style.BeAni[0] != 0 || style.BeAni[1] != 0 || style.BouncePeriod <= 0 || style.BounceHeight > 2 * Bob) return false;
        if (lying != null) return (style.BounceHeight, style.BouncePeriod, style.BeAni[2] * style.BeAniSpeed) == (lying.BounceHeight, lying.BouncePeriod, lying.BeAni[2] * lying.BeAniSpeed);
        lying = style;
        foreach (var (_, _, draw, shadow) in materials) { Rest(draw); Rest(shadow); }
        return true;
    }

    void Rest(ShaderMaterial m)
    {
        if (lying == null) return;
        m.SetShaderParameter(RestBob, new Vector2(lying.BounceHeight, lying.BouncePeriod));
        m.SetShaderParameter(RestTurn, lying.BeAni[2] * lying.BeAniSpeed * Mathf.Tau);
    }

    /// <summary>The time for the items that lie.</summary>
    internal void Tick(float time, bool shadows)
    {
        foreach (var (_, _, draw, shadow) in materials)
        {
            draw.SetShaderParameter(DropTime, time);
            if (shadows) shadow.SetShaderParameter(DropTime, time);
        }
    }

    (ShaderMaterial Draw, ShaderMaterial Shadow) MaterialOf(Maps maps, IconLayers icons)
    {
        foreach (var (m, i, draw, shadow) in materials) if (i == icons && m == maps) return (draw, shadow);
        ShaderMaterial New(Shader s)
        {
            var sm = new ShaderMaterial { Shader = s };
            Rows(sm);
            Rest(sm);
            sm.SetShaderParameter(ShaderParam.BaseTex, maps.Base);
            sm.SetShaderParameter(ShaderParam.GlossTex, maps.Gloss);
            sm.SetShaderParameter(ShaderParam.EnvTex, maps.Env);
            sm.SetShaderParameter(ShaderParam.EnvU, maps.EnvU);
            sm.SetShaderParameter(ShaderParam.EnvV, maps.EnvV);
            sm.SetShaderParameter(IconTex, icons.Texture);
            sm.SetShaderParameter(ShaderParam.BbMode, maps.BbMode);
            sm.SetShaderParameter(ShaderParam.BbX, new Projection(maps.BbX));
            sm.SetShaderParameter(ShaderParam.BbXInv, new Projection(maps.BbX.AffineInverse()));
            return sm;
        }
        var made = (New(Shader), New(Caster));
        materials.Add((maps, icons, made.Item1, made.Item2));
        return made;
    }

    // the icon arrays by the icons' size; a full one gets another beside it
    readonly Dictionary<Vector2I, List<IconLayers>> icons = new();
    readonly HashSet<string> noIcon = new();

    (IconLayers Icons, int Layer)? IconOf(string key, Func<string, Image> read)
    {
        foreach (var list in icons.Values)
            foreach (var a in list)
                if (a.Take(key) is >= 0 and int kept) return (a, kept);
        if (noIcon.Contains(key)) return null;
        using var img = read(key);
        if (img == null || img.IsEmpty()) { noIcon.Add(key); return null; }
        img.ClearMipmaps();
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
        var into = Room(img.GetSize());
        return (into, into.Put(key, img));
    }

    IconLayers Room(Vector2I size)
    {
        if (!icons.TryGetValue(size, out var list)) icons[size] = list = new();
        foreach (var a in list) if (a.HasRoom) return a;
        var made = new IconLayers(size);
        list.Add(made);
        return made;
    }

    /// <summary>Makes the arrays and materials the first items will ask for: those of <paramref name="size"/> icons, behind the loading screen.</summary>
    internal void Prepare(Vector2I size)
    {
        var room = Room(size);
        foreach (var s in shapes.Values) if (s != null) MaterialOf(s.Maps, room);
    }

    /// <summary>Icons of one size as the layers of one texture. A layer without an item keeps its icon until another icon needs it.</summary>
    internal sealed class IconLayers
    {
        // the data's icons, 60 x 60, take 64 layers, 1 MB; larger ones of a server's own files take fewer, for the array is made in one frame
        const int Most = 64, Least = 4, Pixels = Most * 64 * 64;
        internal readonly Texture2DArray Texture = new();
        readonly string[] keys;
        readonly int[] items;
        readonly long[] left;
        readonly Dictionary<string, int> at = new();
        long clock;

        internal IconLayers(Vector2I size)
        {
            int layers = Math.Clamp((int)(Pixels / ((long)size.X * size.Y)), Least, Most);
            keys = new string[layers]; items = new int[layers]; left = new long[layers];
            using var blank = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
            var all = new Godot.Collections.Array<Image>();   // perf-ok: once, when the layer is made
            for (int i = 0; i < layers; i++) all.Add(blank);
            Texture.CreateFromImages(all);
        }

        /// <summary>A layer no item shows.</summary>
        internal bool HasRoom { get { foreach (int n in items) if (n == 0) return true; return false; } }

        /// <summary>The icon's layer with one more item on it; -1 when it has none.</summary>
        internal int Take(string key)
        {
            if (!at.TryGetValue(key, out int layer)) return -1;
            items[layer]++;
            return layer;
        }

        /// <summary>The icon in the layer that has been without an item the longest.</summary>
        internal int Put(string key, Image img)
        {
            int layer = -1;
            for (int i = 0; i < items.Length; i++) if (items[i] == 0 && (layer < 0 || left[i] < left[layer])) layer = i;
            if (keys[layer] != null) at.Remove(keys[layer]);
            keys[layer] = key; at[key] = layer; items[layer] = 1;
            Texture.UpdateLayer(img, layer);
            return layer;
        }

        internal void Release(int layer) { items[layer]--; left[layer] = ++clock; }
    }
}
