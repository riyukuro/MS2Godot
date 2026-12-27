using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The size of the Direct3D 12 driver's two descriptor heaps. Every uniform set takes its descriptors from them, and a set that finds
/// no room is not made: what it belongs to is not drawn. A field and its interface alone take about two thirds of the engine's own
/// 65536 views, and what a closed window held is given back only when the garbage collector gets to it, so opening the character
/// window again and again filled it. A heap of 1,000,000 views and one of 2048 samplers are what every Direct3D 12 card can make,
/// of any resource binding tier (learn.microsoft.com/windows/win32/direct3d12/hardware-support); a larger one could fail, and the
/// driver with it.
/// </summary>
public class ProjectDescriptorHeapTests
{
    [TestCase("rendering_device/d3d12/max_resource_descriptors", "1000000")]
    [TestCase("rendering_device/d3d12/max_sampler_descriptors", "2048")]
    public void TheDescriptorHeapsAreAsLargeAsEveryCardAllows(string key, string size)
    {
        bool inside = false;
        var set = new List<string>();
        foreach (var raw in File.ReadAllLines(ProjectFile()))
        {
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) inside = line == "[rendering]";
            else if (inside && line.StartsWith(key, StringComparison.Ordinal)) set.Add(line);
        }
        Assert.That(set, Is.EqualTo(new[] { $"{key}={size}" }), "[rendering] in game/project.godot, with no feature override");
    }

    static string ProjectFile()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game", "project.godot");
        Assert.Fail("source tree not found");
        return null!;
    }
}
