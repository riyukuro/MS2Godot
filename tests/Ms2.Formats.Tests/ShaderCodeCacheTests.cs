using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The compute shaders' compiled code is translated once per install, text and engine (<see cref="ShaderCodeCache"/>).</summary>
[TestFixture]
public class ShaderCodeCacheTests
{
    string dir;
    int asked;

    [SetUp] public void Make() { dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "shader-code-" + Guid.NewGuid().ToString("N")); asked = 0; }
    [TearDown] public void Remove() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    byte[] Code(string text)
    {
        asked++;
        var b = new byte[24];
        BitConverter.TryWriteBytes(b, 0x07230203u);
        BitConverter.TryWriteBytes(b.AsSpan(20), text.Length);
        return b;
    }

    [Test]
    public void AStartReadsWhatTheLastOneTranslated()
    {
        var first = new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code);
        var second = new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code);
        Assert.That(asked, Is.EqualTo(1));
        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void AnotherTextOrEngineIsTranslatedAgainAndKeepsOneFile()
    {
        new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code);
        Assert.That(new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "longer text", Code), Is.EqualTo(Code("longer text")));
        asked = 0;
        new ShaderCodeCache(dir, "engine 2", "vulkan").Get("pass-1", "longer text", Code);
        Assert.That(asked, Is.EqualTo(1));
        Assert.That(Directory.GetFiles(dir), Has.Length.EqualTo(1));
    }

    [Test]
    public void TheOtherDriverIsTranslatedForAgain()
    {
        new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code);
        new ShaderCodeCache(dir, "engine", "d3d12").Get("pass-1", "text", Code);
        Assert.That(asked, Is.EqualTo(2));
    }

    [Test]
    public void ADamagedFileIsTranslatedAgain()
    {
        new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code);
        var file = Directory.GetFiles(dir).Single();
        var b = File.ReadAllBytes(file);
        b[^1] ^= 0xFF;
        File.WriteAllBytes(file, b);
        Assert.That(new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", Code), Is.EqualTo(Code("text")));
        Assert.That(asked, Is.EqualTo(3), "the first, the one after the damage, and the comparison's own");
    }

    [Test]
    public void ATextThatDoesNotCompileLeavesNothing()
    {
        Assert.That(new ShaderCodeCache(dir, "engine", "vulkan").Get("pass-1", "text", _ => null), Is.Null);
        Assert.That(Directory.Exists(dir) && Directory.GetFiles(dir).Length > 0, Is.False);
    }
}
