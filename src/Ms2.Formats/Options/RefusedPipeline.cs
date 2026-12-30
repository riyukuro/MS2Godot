using System;

namespace Ms2.Formats.Options;

/// <summary>The engine's line about a pipeline the graphics driver refused, and the names our shader forms have in it.</summary>
public static class RefusedPipeline
{
    const string Start = "The driver refused the ", Of = " of \"";

    /// <summary>The refused shader's name in <paramref name="line"/>, null for any other line. <paramref name="ubershader"/>: it was the
    /// general form, which draws until the specialized one for a surface is there.</summary>
    public static string ShaderOf(string line, out bool ubershader)
    {
        ubershader = false;
        if (line == null || !line.StartsWith(Start, StringComparison.Ordinal)) return null;
        ubershader = line.AsSpan(Start.Length).StartsWith("ubershader", StringComparison.Ordinal);
        if (!ubershader && !line.AsSpan(Start.Length).StartsWith("specialized", StringComparison.Ordinal)) return null;
        int a = line.IndexOf(Of, StringComparison.Ordinal);
        if (a < 0) return null;
        a += Of.Length;
        int b = line.IndexOf('"', a);
        return b > a ? line[a..b] : null;
    }

    /// <summary>Collects the lines and says when a shader draws nothing any more: its specialized pipeline is refused and there is no
    /// ubershader that draws in its place. <paramref name="alone"/>: the specialized one's line is enough, as on the drivers for which the
    /// engine makes no ubershaders or keeps quiet about them (Qualcomm's). Any thread.</summary>
    public sealed class Tally(bool alone)
    {
        readonly System.Collections.Generic.Dictionary<string, int> seen = new(StringComparer.Ordinal);

        /// <summary>The shader that <paramref name="line"/> leaves without any form, once; null otherwise.</summary>
        public string Lost(string line)
        {
            if (ShaderOf(line, out bool uber) is not { } name) return null;
            lock (seen)
            {
                seen.TryGetValue(name, out int had);
                int now = had | (uber ? 1 : alone ? 3 : 2);
                seen[name] = now;
                return now == 3 && had != 3 ? name : null;
            }
        }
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
