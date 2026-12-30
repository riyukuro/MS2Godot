using System;
using System.Collections.Concurrent;
using System.Threading;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// A shader form the graphics driver refuses is drawn by a smaller one instead of not at all. The compilers of some phones'
/// drivers (Adreno 640 of 2019) give up on a pipeline of too much code; the renderer then leaves out every mesh of that shader, as
/// a player saw a town without characters. The engine names the refused shader in the log (<see cref="RefusedPipeline.ShaderOf"/>); its
/// text gets the define STANDIN, which leaves the field's lights and lamps out of every shader and cuts the character's
/// (character_lit.gdshader) down to its texture, dye, sun and fog. The shader stays the same object, so each material that
/// draws with it changes with it and keeps its values. A stand-in that is refused too stays as it is.
/// </summary>
internal static class ShaderStandIn
{
    const string Define = "#define STANDIN\n";
    static readonly ConcurrentDictionary<string, WeakReference<Shader>> named = new(StringComparer.Ordinal);
    static readonly ConcurrentDictionary<string, bool> refused = new(StringComparer.Ordinal);

    static int same;

    /// <summary>How many shaders draw with their stand-in (the bug report).</summary>
    internal static int Count;

    /// <summary>Gives a shader made from text a name for the engine's messages, before its first use; one from a file has its path.</summary>
    public static Shader Named(Shader s, string key)
    {
        if (s == null) return s;
        string name = s.ResourcePath;
        if (name.Length == 0)
        {
            name = RefusedPipeline.NameOf(key);
            if (named.ContainsKey(name)) name += $"#{Interlocked.Increment(ref same)}";   // another store's form of the same key
            s.SetPathCache(name);
        }
        named[name] = new WeakReference<Shader>(s);
        return s;
    }

    /// <summary>An error line of the engine, on any thread: a refused pipeline's shader is changed on the main thread.</summary>
    public static void Told(string line)
    {
        if (RefusedPipeline.ShaderOf(line) is not { } name || !refused.TryAdd(name, true)) return;
        Callable.From(() => Replace(name)).CallDeferred();
    }

    /// <summary>For the render checks: as if the driver had refused every shader with <paramref name="part"/> in its name.</summary>
    internal static int Refuse(string part)
    {
        int n = 0;
        foreach (var name in named.Keys)
            if (name.Contains(part, StringComparison.Ordinal)) { n++; Told($"The driver refused the specialized pipeline of \"{name}\""); }
        return n;
    }

    static void Replace(string name)
    {
        if (!named.TryGetValue(name, out var kept) || !kept.TryGetTarget(out var s) || !GodotObject.IsInstanceValid(s))
        {
            GD.Print($"stand-in: none for the refused shader {name}");
            return;
        }
        string code = s.Code;
        int at = code.IndexOf('\n', Math.Max(code.IndexOf("shader_type", StringComparison.Ordinal), 0)) + 1;
        s.Code = code.Insert(at, Define);
        Count++;
        GD.Print($"stand-in: {name} draws without the field's lights, the driver refused its full form");
    }
}
