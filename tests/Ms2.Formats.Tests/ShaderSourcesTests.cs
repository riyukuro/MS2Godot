using Ms2Godot.Build;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The shader source hash in setup's pipeline warm-up key (game/msbuild/ShaderSources.cs), with made-up files.</summary>
public class ShaderSourcesTests
{
    static KeyValuePair<string, string> F(string path, string text) => new(path, text);

    static readonly KeyValuePair<string, string>[] Files =
    {
        F("shaders/field_lit.gdshader", "shader_type spatial;\nvoid fragment() { ALBEDO = vec3(1.0); }\n"),
        F("shaders/ms2_fog.gdshaderinc", "uniform float fog_start;\n"),
        F("scripts/Ms2Bloom.cs", "class B { const string Code = \"#version 450\\n\"; }"),
    };

    [Test]
    public void ShaderFileChangeChangesTheHash()
    {
        string h = ShaderSources.Hash(Files);
        var changed = (KeyValuePair<string, string>[])Files.Clone();
        changed[1] = F("shaders/ms2_fog.gdshaderinc", "uniform float fog_end;\n");
        Assert.That(ShaderSources.Hash(changed), Is.Not.EqualTo(h));
        Assert.That(ShaderSources.Hash(Files.Take(2)), Is.Not.EqualTo(h), "a file taken away");
        Assert.That(ShaderSources.Hash(Files.Append(F("shaders/new.gdshader", ""))), Is.Not.EqualTo(h), "a file added");
        Assert.That(ShaderSources.Hash(Files.Select(f => f.Key == "shaders/ms2_fog.gdshaderinc" ? F("shaders/fog.gdshaderinc", f.Value) : f)),
                    Is.Not.EqualTo(h), "a file renamed");
        Assert.That(h, Has.Length.EqualTo(16));
    }

    [Test]
    public void SameSourcesSameHashOnAnySystem()
    {
        string h = ShaderSources.Hash(Files);
        Assert.That(ShaderSources.Hash(Files.Reverse()), Is.EqualTo(h), "file order");
        Assert.That(ShaderSources.Hash(Files.Select(f => F(f.Key.Replace('/', '\\'), f.Value.Replace("\n", "\r\n")))), Is.EqualTo(h),
                    "Windows paths and line ends");
    }

    [Test]
    public void CsFilesCountOnlyWithShaderCode()
    {
        Assert.That(ShaderSources.IsSource("shaders/a.gdshader", ""), Is.True);
        Assert.That(ShaderSources.IsSource("net/SwooshEffect.cs", "Code = \"shader_type spatial;\\n\""), Is.True);
        Assert.That(ShaderSources.IsSource("scripts/PtEncode.cs", "SourceCompute = \"#version 450\\n\" + Code"), Is.True);
        Assert.That(ShaderSources.IsSource("scripts/ModelBuilder.cs", "$\"#define {cull}\\n\""), Is.True);
        Assert.That(ShaderSources.IsSource("scripts/ModelBuilder.cs", "code.IndexOf(\"shader_type\")"), Is.False, "a search for the word is no shader code");
        Assert.That(ShaderSources.IsSource("ui/HudScene.cs", "class H { }"), Is.False);
    }
}
