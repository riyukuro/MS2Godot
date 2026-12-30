using System;

namespace Ms2.Formats.Options;

/// <summary>The engine's line about a pipeline the graphics driver refused, and the names our shader forms have in it.</summary>
public static class RefusedPipeline
{
    const string Start = "The driver refused the ", Of = " of \"";

    /// <summary>The refused shader's name in <paramref name="line"/>; null for any other line, and for an ubershader's, which the
    /// renderer replaces with the specialized pipeline itself.</summary>
    public static string ShaderOf(string line)
    {
        if (line == null || !line.StartsWith(Start + "specialized", StringComparison.Ordinal)) return null;
        int a = line.IndexOf(Of, StringComparison.Ordinal);
        if (a < 0) return null;
        a += Of.Length;
        int b = line.IndexOf('"', a);
        return b > a ? line[a..b] : null;
    }

    /// <summary>A form's name from the key its store keeps it under: one line, its defines without the word, at most 200 characters.</summary>
    public static string NameOf(string key)
    {
        string s = "form:" + (key ?? "").Replace("#define ", "").Replace('\n', ' ').Replace('"', '\'').Trim();
        if (s.Length <= 200) return s;
        uint h = 2166136261;
        foreach (char c in s) h = (h ^ c) * 16777619;
        return $"{s[..190]}~{h:x8}";
    }
}
