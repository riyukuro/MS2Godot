using System.Collections.Generic;
using Godot;

namespace Ms2Godot;

/// <summary>
/// A copy of a ShaderMaterial as <c>Duplicate()</c> makes it (same shader, render priority, next pass shared, the
/// parameters the material has set), without asking the rendering server each time. <c>Resource.Duplicate</c> walks the
/// material's property list: the shader's uniform list (<c>get_shader_parameter_list</c>) and each uniform's default
/// (<c>shader_get_parameter_default</c>). Both return a value, so with a separate render thread each one waits for the
/// render thread to finish the frame before: one NPC bake made 16 such waits per material, and the warp into a town of
/// NPCs held one frame for 3 s. Here the uniform names are asked once per shader and kept; a copy sets the parameters
/// the source holds (<see cref="ShaderMaterial.GetShaderParameter"/> reads the material's own cache, no server call).
/// </summary>
public static class MaterialCopy
{
    static readonly Dictionary<Shader, StringName[]> uniforms = new();
    static readonly StringName NameKey = "name";

    /// <summary>A new material equal to <paramref name="src"/>, as <c>(ShaderMaterial)src.Duplicate()</c>.</summary>
    public static ShaderMaterial Of(ShaderMaterial src)
    {
        var c = new ShaderMaterial
        {
            Shader = src.Shader,
            RenderPriority = src.RenderPriority,
            NextPass = src.NextPass,
            ResourceName = src.ResourceName,
            ResourceLocalToScene = src.ResourceLocalToScene,
        };
        if (src.Shader is { } shader)
            foreach (var name in UniformNames(shader))
            {
                // the Variant of a texture, transform or array value registers a disposer with GodotSharp's tracker;
                // SetShaderParameter copies the value, so it is disposed here instead of left to the finalizer
                using var v = src.GetShaderParameter(name);
                if (v.VariantType != Variant.Type.Nil) c.SetShaderParameter(name, v);
            }
        return c;
    }

    /// <summary>The material uniforms of <paramref name="shader"/> (the names Duplicate copies), asked once per shader and
    /// kept (GetShaderUniformList waits on the render thread and builds a new array of dictionaries per call).</summary>
    public static StringName[] UniformNames(Shader shader)
    {
        lock (uniforms)
            if (uniforms.TryGetValue(shader, out var names)) return names;
        using var list = shader.GetShaderUniformList();
        var found = new StringName[list.Count];
        for (int i = 0; i < found.Length; i++)
        {
            using var item = list[i];
            using var d = item.AsGodotDictionary();
            using var n = d[NameKey];
            found[i] = n.AsStringName();
        }
        lock (uniforms) uniforms[shader] = found;
        return found;
    }
}
