using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>What an empty search field says. The game has a sentence for it, and a window makes that smaller until the field holds it.</summary>
public static class SearchHint
{
    /// <summary>The smallest share of its size a hint is still read at.</summary>
    public const double Least = .7;

    /// <summary>The game's sentence, or the one word of ours where the sentence would be too small to read.</summary>
    /// <param name="width">The sentence's width at its own size.</param><param name="room">What the field has for it.</param>
    public static string For(string sentence, double width, double room) =>
        string.IsNullOrEmpty(sentence) || width * Least > room ? OwnWords.Of("Search") : sentence;

    /// <summary>A field that cuts a text off instead (the phone's): the sentence when it is whole, else the one word.</summary>
    public static string Whole(string sentence, double width, double room) => width > room ? OwnWords.Of("Search") : sentence;
}
