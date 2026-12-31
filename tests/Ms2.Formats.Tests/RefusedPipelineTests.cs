using NUnit.Framework;
using Ms2.Formats.Options;

namespace Ms2.Formats.Tests;

public class RefusedPipelineTests
{
    [Test]
    public void NamesTheShaderOfARefusedSpecializedPipeline()
    {
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the specialized pipeline of \"form:BLEND cull_back\" (version 1, render pass 0, specialization 2 0).", out _),
            Is.EqualTo("form:BLEND cull_back"));
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the ubershader of \"form:cull_back\" (version 1).", out bool uber), Is.EqualTo("form:cull_back"));
        Assert.That(uber, Is.True);
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the specialized pipeline of \"\" (version 1).", out _), Is.Null, "a shader without a name");
        Assert.That(RefusedPipeline.ShaderOf("Couldn't create Vulkan graphics pipelines (VkResult error -13).", out _), Is.Null);
        Assert.That(RefusedPipeline.ShaderOf(null, out _), Is.Null);
    }

    [Test]
    public void AFormsNameIsOneShortLineThatComesBack()
    {
        string name = RefusedPipeline.NameOf("#define BLEND\n#define ONE\nblend_mix, cull_back");
        Assert.That(name, Is.EqualTo("form:BLEND ONE blend_mix, cull_back"));
        Assert.That(RefusedPipeline.ShaderOf($"The driver refused the specialized pipeline of \"{name}\" (version 1).", out _), Is.EqualTo(name));
        string a = RefusedPipeline.NameOf(new string('x', 400) + "a"), b = RefusedPipeline.NameOf(new string('x', 400) + "b");
        Assert.That(a, Has.Length.LessThanOrEqualTo(200));
        Assert.That(a, Is.Not.EqualTo(b));
    }

    static string Refused(string form, string shader = "a") => $"The driver refused the {form} of \"{shader}\" (version 1).";

    [Test]
    public void ShaderTheUbershaderStillDrawsIsNotLost()
    {
        var t = new RefusedPipeline.Tally(alone: false);
        Assert.That(t.Lost(Refused("specialized pipeline")), Is.Null, "drawn in full by its ubershader");
        Assert.That(t.Lost(Refused("ubershader", "b")), Is.Null, "its specialized pipeline can still come");
        Assert.That(t.Lost(Refused("ubershader")), Is.EqualTo("a"), "no form is left");
        Assert.That(t.Lost(Refused("specialized pipeline")), Is.Null, "said once");
        Assert.That(t.Lost(Refused("specialized pipeline", "b")), Is.EqualTo("b"));
    }

    [Test]
    public void WithoutUbershadersTheSpecializedOneIsAll()
    {
        var t = new RefusedPipeline.Tally(alone: true);
        Assert.That(t.Lost(Refused("ubershader")), Is.Null);
        Assert.That(t.Lost(Refused("specialized pipeline")), Is.EqualTo("a"));
        Assert.That(t.Lost(Refused("specialized pipeline")), Is.Null, "said once");
        Assert.That(t.Lost("Couldn't create Vulkan graphics pipelines (VkResult error -13)."), Is.Null);
    }
}
