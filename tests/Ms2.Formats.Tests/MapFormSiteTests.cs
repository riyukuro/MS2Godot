using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The clamp and filter modes of a model's maps are code only in the MAP_MODES form of the field, glow and character shaders,
/// the environment map and the glass of the character shader only in its ENV_MAP form. The form is picked from the mesh when the
/// material is made (ModelBuilder), so one of these values set on a material later is lost without an error. This holds the
/// places in game/ that set or copy them to the ones that pick the form from the same mesh or material; a new one fails here
/// until it does so too and is added. The scene check tests/map_modes_check holds the values of the made materials against
/// their forms. The effects' own shaders (EffectInstance) have their own forms and parameter names; the scene checks under
/// game/tests/ are not scanned.
/// </summary>
public class MapFormSiteTests
{
    /// <summary>A file under game/, the method the write stands in, and what it writes, once each.</summary>
    static readonly string[] Reviewed =
    {
        // the map modes of a material in the form FieldModes, GlowModes or CharacterForm gave it for the same mesh
        "scripts/ModelBuilder.cs SetUvTransforms UvClamp", "scripts/ModelBuilder.cs SetUvTransforms UvFilter",
        // a placed mesh's material: field_lit has the environment map and the glass in every form
        "scripts/ModelBuilder.cs BuildMaterial EnvTex", "scripts/ModelBuilder.cs BuildMaterial Glass", "scripts/ModelBuilder.cs BuildMaterial HasEnv",
        // a character mesh's material, in the form CharacterForm gave it for the same mesh
        "scripts/ModelBuilder.cs CharacterMaterial EnvTex", "scripts/ModelBuilder.cs CharacterMaterial Glass", "scripts/ModelBuilder.cs CharacterMaterial HasEnv",
        // a dropped item's one material: drop_item.gdshader has the environment map in every form
        "net/DropItemDraw.cs MaterialOf EnvTex",
        // the interact outline's mask, in the form BaseMapModes gives it for the same material
        "scripts/world/FieldInteractDraws.cs OutlineMaterialFor UvClamp", "scripts/world/FieldInteractDraws.cs OutlineMaterialFor UvFilter",
    };

    static readonly Regex Write = new(
        @"(?:SetShaderParameter\(\s*|CopyParam\([^;]*?)(?:ShaderParam\.(UvClamp|UvFilter|HasEnv|EnvTex|Glass)\b|""(uv_clamp|uv_filter|has_env|env_tex|glass)"")(?!\s*,\s*false\s*\))");
    static readonly Regex Method = new(@"^ {4}(?! )(?!//)[^=;\n]*?\b(\w+)(?:<\w+>)?\(", RegexOptions.Multiline);

    [Test]
    public void MapFormValuesAreSetOnlyWhereTheFormIsPicked()
    {
        var found = new List<string>();
        foreach (var path in Directory.EnumerateFiles(GameDir(), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(GameDir(), path).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith(".godot/", StringComparison.Ordinal) || rel.Contains("/obj/") || rel.StartsWith("tests/", StringComparison.Ordinal)) continue;
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (Match m in Write.Matches(text))
            {
                var method = Method.Matches(text[..m.Index]).LastOrDefault()?.Groups[1].Value;
                found.Add($"{rel} {method} {m.Groups[1].Value}{m.Groups[2].Value}");
            }
        }
        Assert.That(found.Distinct(), Is.EquivalentTo(Reviewed), "a map mode, environment map or glass value set in a place that does not pick the form for it");
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }
}
