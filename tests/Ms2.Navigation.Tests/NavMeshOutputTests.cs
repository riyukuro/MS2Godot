using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DotRecast.Recast;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Navigation.Tests;

/// <summary>
/// The Recast build is kept from the DotRecast release but changed to allocate less (struct spans on a free list, compact spans
/// written in place). These tests pin its output: the saved navmesh of a set of fields is byte-equal to what the unchanged release
/// built, on every data set (the fields' geometry is the same on all of them), and the build stays within an allocation bound the
/// release's per-span objects broke.
/// </summary>
[DataFixture]
public class NavMeshOutputTests
{
    /// <summary>Field, SHA-256 of its navigation geometry (vertices, triangles, areas), SHA-256 of the saved navmesh the
    /// DotRecast 2024.2.3 release built from that geometry.</summary>
    static readonly (string Field, string Geometry, string Navmesh)[] Fields =
    {
        ("02000062_tw_lith",
            "ac8fb39d07164e9b290a02cbeb05b7eae198d9f82ba678c3edc5f572d3e49b5e",
            "e929626aef5a5942a447df627eae9ca49e57ae79837d9d3090b33f6201b2fd99"),
        ("02000076_tw_henesysvillage",
            "8ac200964274f5c5e274e205acfc750a3dbe7566e4b0a73f4109c1f463994a54",
            "294fc908088b9e0dd2cf5471923f26132f6d135f3779869b90cc259dd3124d5d"),
        ("02000292_bf",
            "f548c8a876b8ec21b7ec5b639eca256de3dfb42cd4bb9a16be60349b18bdab3f",
            "f18c282be6b56748511c94922efba432d8b1f53af37e310fe5e6599a15351010"),
        ("02000432_bf",
            "4909ec88d656afa5dc36478d3bcbd3650bddfb5a4e9b306e33d1c603110659ba",
            "038519c4754e81a4120d9f0fa35e606128be60b1573ee663090e1909960d1006"),
    };

    static (PackSet packs, NifSpec spec) Data()
    {
        var data = DataSets.Dir();
        var xml = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(data)) Assert.Ignore("MS2_DATA is not set");
        if (string.IsNullOrEmpty(xml) || !File.Exists(xml)) Assert.Ignore("MS2_NIFXML is not set");
        return (new PackSet(data), new NifSpec(xml));
    }

    static NavGeometry Geometry(PackSet packs, NifSpec spec, string field)
    {
        var flats = new FlatLibrary(packs);
        return NavGeometry.Build(packs, AssetIndex.For(packs), spec, FieldMap.Load(packs, flats, field));
    }

    static string Sha(NavGeometry g)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(g.Verts)));
        h.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(g.Tris)));
        h.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(g.Areas)));
        return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
    }

    [Test]
    public void SpansAreValues()
    {
        Assert.That(typeof(RcSpan).IsValueType, Is.True, "a class span is one heap object per span (millions per field)");
        Assert.That(typeof(RcCompactSpan).IsValueType, Is.True);
        Assert.That(typeof(RcSpan).Assembly.GetType("DotRecast.Recast.RcCompactSpanBuilder"), Is.Null,
            "compact spans are written in place, not built through a builder object each");
    }

    [Test]
    [GameData]
    public void SavedNavmeshIsTheReleasesBytes()
    {
        var (packs, spec) = Data();
        var dir = Path.Combine(Path.GetTempPath(), "ms2nav-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Multiple(() =>
            {
                foreach (var (field, geometry, navmesh) in Fields)
                {
                    var g = Geometry(packs, spec, field);
                    var gsha = Sha(g);
                    var file = Path.Combine(dir, field + ".navmesh");
                    NavMeshBuilder.Save(NavMeshBuilder.Build(g), file);
                    var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
                    TestContext.Out.WriteLine($"{field} geometry {gsha} navmesh {sha}");
                    Assert.That(gsha, Is.EqualTo(geometry),
                        $"{field}: the navigation geometry differs from the one the pinned navmesh was built from (a geometry change, not a Recast one): rebuild the pin with the unchanged release");
                    Assert.That(sha, Is.EqualTo(navmesh), $"{field}: same geometry, different navmesh: the Recast build's output changed");
                }
            });
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The release allocated 531 MB building 02000292_bf (a class object per span, a builder per compact span); the struct
    /// spans take 212 MB. Run with -c Release.</summary>
    [Test]
    [GameData]
    public void BuildAllocationStaysBounded()
    {
        var (packs, spec) = Data();
        var g = Geometry(packs, spec, "02000292_bf");
        NavMeshBuilder.Build(g);   // warm
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        var mesh = NavMeshBuilder.Build(g);
        long mb = (GC.GetAllocatedBytesForCurrentThread() - a0) >> 20;
        TestContext.Out.WriteLine($"02000292_bf build allocated {mb} MB");
        Assert.That(mesh, Is.Not.Null);
        Assert.That(mb, Is.LessThan(320));
    }
}
