using Godot;

namespace Ms2Godot;

/// <summary>
/// Keeps the C# script of a node type loaded once one has been made. A C# script is a resource held by its instances only:
/// for a type whose nodes all live a short while (an effect part a skill cast makes) the last one going frees the script,
/// and the next <c>new</c> loads it again, rebuilding its method, property and signal lists (2-6 ms and ~100 tracked
/// Dictionary and Variant wrappers per load, left to the GC). Held from the first node on, the script is loaded once.
/// </summary>
public static class ScriptKeep
{
    /// <summary>Returns <paramref name="node"/>; the first call for its type keeps the type's script.</summary>
    public static T Hold<T>(T node) where T : GodotObject
    {
        if (Held<T>.Script == null && node != null)
        {
            using var v = node.GetScript();
            Held<T>.Script = v.As<Script>();
        }
        return node;
    }

    static class Held<T> where T : GodotObject
    {
        // a RefCounted wrapper keeps its native object referenced: the script stays loaded
        public static Script Script;
    }
}
