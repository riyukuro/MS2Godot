using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>What a material draws with: the value it was given, else the default its shader declares. A material made by
/// EffectInstance is not given a value that is the shader's default.</summary>
static class ShaderDefault
{
    static readonly Regex Uniform = new(@"^\s*(?:instance\s+)?uniform\s+(\w+)\s+(\w+)\s*(?::[^=;]*)?(?:=\s*([^;]+))?;", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    static readonly Regex Instance = new(@"^\s*instance\s+uniform\s+\w+\s+(\w+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    static readonly Dictionary<Shader, Dictionary<string, Variant>> known = new();
    static readonly Dictionary<Shader, string[]> instances = new();

    /// <summary>The defaults a shader text declares, by name; a sampler is not among them, one without a default has zeros.</summary>
    public static Dictionary<string, Variant> Of(string code)
    {
        var res = new Dictionary<string, Variant>();
        foreach (Match m in Uniform.Matches(code))
        {
            string type = m.Groups[1].Value, text = m.Groups[3].Value.Trim();
            int paren = text.IndexOf('(');
            var n = (paren < 0 ? text : text[(paren + 1)..text.LastIndexOf(')')]).Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
            float F(int i) => n.Length == 0 ? 0 : float.Parse(n[n.Length == 1 ? 0 : i].TrimEnd('f'), CultureInfo.InvariantCulture);
            Variant? v = type switch
            {
                "bool" => text == "true", "int" => (int)F(0), "float" => F(0),
                "vec2" => new Vector2(F(0), F(1)), "vec3" => new Vector3(F(0), F(1), F(2)), "vec4" => new Vector4(F(0), F(1), F(2), F(3)),
                _ => null,
            };
            if (v != null) res[m.Groups[2].Value] = v.Value;
        }
        return res;
    }

    public static Dictionary<string, Variant> Of(Shader shader)
    {
        if (!known.TryGetValue(shader, out var res)) known[shader] = res = Of(shader.Code);
        return res;
    }

    /// <summary>The values a shader reads from the instance it draws, not from the material: Godot leaves them out of its list of the uniforms.</summary>
    public static string[] OnInstance(Shader shader)
    {
        if (!instances.TryGetValue(shader, out var res)) instances[shader] = res = Instance.Matches(shader.Code).Select(static m => m.Groups[1].Value).ToArray();
        return res;
    }

    /// <summary>The value <paramref name="drawn"/> is drawn with: its own where the shader reads one, else the material's.</summary>
    public static Variant Get(GeometryInstance3D drawn, ShaderMaterial mat, string name)
    {
        var v = RenderingServer.InstanceGeometryGetShaderParameter(drawn.GetInstance(), name);
        return v.VariantType == Variant.Type.Nil ? Get(mat, name) : v;
    }

    /// <summary>The value <paramref name="mat"/> draws with; Nil for an unset texture and for a name its shader does not have.</summary>
    public static Variant Get(ShaderMaterial mat, string name)
    {
        var v = mat.GetShaderParameter(name);
        return v.VariantType == Variant.Type.Nil && mat.Shader != null && Of(mat.Shader).TryGetValue(name, out var d) ? d : v;
    }
}
