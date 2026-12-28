using System.Reflection;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The scripts of the classes a fight makes objects of, loaded once behind the loading screen and kept. The engine reads a
/// C# class by reflection (its methods, properties and attributes: 0.3 to 12 ms, 70 to 500 KB) when its script loads,
/// and it drops the script with the last object of the class: the first weapon trail, beam or attached effect after a while
/// without one read its class again in the frame of the cast. A kept script is read once.
/// </summary>
public static class ScriptsAhead
{
    static readonly List<Resource> kept = new();
    static bool done;

    /// <summary>The scripts kept (tests).</summary>
    internal static IReadOnlyList<Resource> Kept => kept;

    /// <summary>The engine classes of the field and its objects with a file of their own: every one, so a new effect class is
    /// in it too. A window's class loads with its window.</summary>
    internal static IEnumerable<string> Paths()
    {
        foreach (var t in typeof(ScriptsAhead).Assembly.GetTypes())
        {
            if (!typeof(GodotObject).IsAssignableFrom(t) || t.Namespace is not ("Ms2Godot.Net" or "Ms2Godot.World")) continue;
            foreach (var at in t.GetCustomAttributes<ScriptPathAttribute>(false)) { yield return at.Path; break; }
        }
    }

    /// <summary>The ones that share a file with another class: the engine knows those by their objects only.</summary>
    static readonly Func<Node>[] Others =
    {
        static () => new Net.EffectDummyNode3D(), static () => new Net.EffectBoneNode3D(), static () => new Ui.SeparateNode3D(),
    };

    /// <summary>Loads and keeps them, one a step; nothing after the first time.</summary>
    public static IEnumerable<bool> Steps()
    {
        if (done) yield break;
        done = true;
        foreach (var make in Others)
        {
            var node = make();
            if (node.GetScript().As<Resource>() is { } script) kept.Add(script);
            node.Free();
            yield return true;
        }
        foreach (string path in Paths())
        {
            if (ResourceLoader.Load(path) is { } script) kept.Add(script);
            yield return true;
        }
    }
}
