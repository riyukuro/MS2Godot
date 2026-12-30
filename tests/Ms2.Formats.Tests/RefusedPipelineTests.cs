using NUnit.Framework;
using Ms2.Formats.Options;

namespace Ms2.Formats.Tests;

public class RefusedPipelineTests
{
    [Test]
    public void NamesTheShaderOfARefusedSpecializedPipeline()
    {
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the specialized pipeline of \"form:BLEND cull_back\" (version 1, render pass 0, specialization 2 0)."),
            Is.EqualTo("form:BLEND cull_back"));
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the ubershader of \"form:cull_back\" (version 1)."), Is.Null, "the renderer has the specialized one for it");
        Assert.That(RefusedPipeline.ShaderOf("The driver refused the specialized pipeline of \"\" (version 1)."), Is.Null, "a shader without a name");
        Assert.That(RefusedPipeline.ShaderOf("Couldn't create Vulkan graphics pipelines (VkResult error -13)."), Is.Null);
        Assert.That(RefusedPipeline.ShaderOf(null), Is.Null);
    }

    [Test]
    public void AFormsNameIsOneShortLineThatComesBack()
    {
        string name = RefusedPipeline.NameOf("#define BLEND\n#define ONE\nblend_mix, cull_back");
        Assert.That(name, Is.EqualTo("form:BLEND ONE blend_mix, cull_back"));
        Assert.That(RefusedPipeline.ShaderOf($"The driver refused the specialized pipeline of \"{name}\" (version 1)."), Is.EqualTo(name));
        string a = RefusedPipeline.NameOf(new string('x', 400) + "a"), b = RefusedPipeline.NameOf(new string('x', 400) + "b");
        Assert.That(a, Has.Length.LessThanOrEqualTo(200));
        Assert.That(a, Is.Not.EqualTo(b));
    }
}
