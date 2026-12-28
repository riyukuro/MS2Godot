using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Every shader form the game's data can ask for: shaders/shader_forms.txt, written by tests/ShaderFormScan, which walks all
/// models and effects of the client's data (Korean and global) through the functions the game itself picks a form with
/// (<see cref="ModelBuilder.CharacterFormsOf"/>, <see cref="ModelBuilder.FieldFormsOf"/>, <see cref="Net.EffectInstance.FormsOf"/>).
/// A line holds names of ours alone: the family, the render modes, the defines, the vertex formats a form is drawn from and
/// how many meshes take it, the most used first. The setup's warm-up compiles them (<see cref="PipelineWarmup"/>), so that none
/// is left for play; the scan fails when a mesh takes a form that is not here.
/// </summary>
internal static class ShaderFormList
{
    internal const string Resource = "shader-forms.txt", Source = "res://shaders/shader_forms.txt";

    /// <summary>A form. <paramref name="Modes"/>: the render mode line of a character form, the name of an effect form
    /// (<see cref="Net.EffectInstance.ShaderForms"/>); <paramref name="Defines"/>: the define lines.</summary>
    internal sealed record Form(string Family, string Modes, string Defines, ulong[] Formats, int Uses)
    {
        /// <summary>The layer of the one pass that draws it (<see cref="ShaderStore.OnLayer"/>), 0 for the world's forms.</summary>
        public uint Layer => Family == "glow" || Modes.StartsWith("effect mask", StringComparison.Ordinal) || Modes.StartsWith("shared effect mask", StringComparison.Ordinal) ? GlowPass.Bit
            : Defines.Contains("SHIMMER", StringComparison.Ordinal) || Modes.Contains(" shimmer", StringComparison.Ordinal) ? Field.ShimmerLayer : 0;

        public string Key => $"{Family}\t{Modes}\t{Defines.Replace("#define ", "").Replace('\n', ' ').Trim()}";
        public string Line => $"{Key}\t{string.Join(',', Formats.Select(static f => f.ToString("x", CultureInfo.InvariantCulture)))}\t{Uses.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The list this build was made with.</summary>
    internal static List<Form> Load()
    {
        using var s = typeof(ShaderFormList).Assembly.GetManifestResourceStream(Resource);
        return s == null ? new() : Parse(new StreamReader(s).ReadToEnd());
    }

    internal static List<Form> Parse(string text)
    {
        var forms = new List<Form>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            forms.Add(new Form(f[0], f[1], string.Concat(f[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static d => $"#define {d}\n")),
                f[3].Split(',').Select(static x => ulong.Parse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray(), int.Parse(f[4], CultureInfo.InvariantCulture)));
        }
        return forms;
    }

    static Dictionary<string, string> effectCodes;

    /// <summary>The shader text of a form, letter for letter the one a mesh's material gets, so the engine's stored shaders are
    /// found by it; null for a name the builders no longer have.</summary>
    internal static string Code(Form f) => f.Family switch
    {
        "character" => ModelBuilder.CharacterFormCode(f.Modes, f.Defines),
        "glow" => ModelBuilder.GlowFormCode(f.Defines),
        "field" => ModelBuilder.FieldFormCode(f.Defines),
        _ => EffectCode(f.Modes),
    };

    // a leader's form with its switches fixed is made from the form it names (EffectInstance.FixSwitches)
    static string EffectCode(string name)
    {
        effectCodes ??= EffectCodes();
        int at = name.IndexOf(Net.EffectInstance.FixedMark, StringComparison.Ordinal);
        if (at < 0) return effectCodes.GetValueOrDefault(name);
        return effectCodes.TryGetValue(name[..at], out var from) ? Net.EffectInstance.FixedCode(from, name[(at + Net.EffectInstance.FixedMark.Length)..]) : null;
    }

    /// <summary>Lets go of the texts of all the effect builders' forms, of which the list names few.</summary>
    internal static void Forget() => effectCodes = null;

    static Dictionary<string, string> EffectCodes()
    {
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, code) in Net.EffectInstance.ShaderForms()) codes.TryAdd(name, code);
        return codes;
    }
}
