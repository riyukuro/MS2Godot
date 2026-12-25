using Godot;

namespace Ms2Godot;

/// <summary>
/// Characters drawn from shared tables: the character and glow materials keep their values in one table of the engine and
/// their meshes lie in shared buffers, so pieces next to each other in a draw list that share a shader go to the driver in
/// one call instead of one call each. The nodes, materials and values stay as they are, and so does the picture. Needs the
/// patched engine (engine/patches) and a device that can pick a texture by number in a shader and take a list of draws in
/// one call; both are asked once at the start (the engine's "draw_tables" feature). Anywhere else, on phones and tablets, and
/// with <see cref="Settings.CharacterDrawTables"/> off, every piece is drawn on its own.
/// </summary>
public static class DrawTables
{
    // the engine patch's mesh format flag: the surface may lie in buffers it shares with other meshes
    const ulong SharedBuffers = 1UL << 31;
    const string TableMode = "render_mode material_table;\n";

    static bool? on;

    /// <summary>Whether this run draws characters from the tables: chosen at the first question, and logged then.</summary>
    public static bool On => on ??= Choose();

    static bool Choose()
    {
        var (tables, why) = Ms2.Formats.Options.DrawTablesChoice.Decide(Settings.CharacterDrawTables, OS.HasFeature("mobile"),
            RenderingServer.HasOsFeature("draw_tables"));
        GD.Print($"characters: shared draw tables {why}");
        return tables;
    }

    /// <summary>What to add to a character mesh's surface format: nothing when the tables are off.</summary>
    internal static ulong MeshFlag => On ? SharedBuffers : 0;

    /// <summary><paramref name="code"/> with its material values in the table (a render mode line of its own after the
    /// shader_type line, so the forms made from the code have it too); unchanged when the tables are off.</summary>
    internal static string Code(string code) => On ? code.Insert(code.IndexOf('\n', code.IndexOf("shader_type")) + 1, TableMode) : code;

    /// <summary>The code without the table line (the picture checks draw one frame both ways).</summary>
    internal static string PlainCode(string code) => code.Replace(TableMode, "");

    /// <summary><paramref name="shader"/> itself, or its table form when the tables are on.</summary>
    internal static Shader Form(Shader shader) => On ? new Shader { Code = Code(shader.Code) } : shader;
}
