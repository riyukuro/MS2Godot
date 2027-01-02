using System;
using System.Text;

namespace Ms2.Formats.Text;

/// <summary>
/// Text keys by number, from one constant text: the keys in the order of their numbers, white space between them, - for a number
/// without one. The first use notes where each key starts; a key becomes a string when it is asked for. (An array of string
/// literals has every one of them made, and its place in the code filled in, when the first key is asked for.)
/// </summary>
public sealed class NumberedKeys
{
    /// <summary>A constant of the program, a "..."u8 literal: it is read where it lies.</summary>
    public delegate ReadOnlySpan<byte> Constant();

    readonly Constant text;
    readonly int[] starts;
    readonly string[] made;

    public NumberedKeys(Constant constant)
    {
        text = constant;
        var all = constant();
        int count = 0;
        for (int at = Next(all, 0); at < all.Length; at = Next(all, End(all, at))) count++;
        starts = new int[count];
        made = new string[count];
        count = 0;
        for (int at = Next(all, 0); at < all.Length; at = Next(all, End(all, at))) starts[count++] = at;
    }

    public int Count => starts.Length;

    /// <summary>The key of a number; null for one without a key.</summary>
    public string Key(int number)
    {
        if ((uint)number >= (uint)starts.Length) return null;
        if (made[number] is { } known) return known;
        var all = text();
        int from = starts[number];
        var key = all[from..End(all, from)];
        return key is [(byte)'-'] ? null : made[number] = Encoding.ASCII.GetString(key);
    }

    static int Next(ReadOnlySpan<byte> all, int at)
    {
        while (at < all.Length && all[at] <= ' ') at++;
        return at;
    }

    static int End(ReadOnlySpan<byte> all, int at)
    {
        while (at < all.Length && all[at] > ' ') at++;
        return at;
    }
}
