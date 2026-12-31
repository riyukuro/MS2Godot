using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Ms2.Formats.Text;

/// <summary>
/// The rows of a string table whose keys are numbers written one way ("2040998", or "02040998" with eight digits): the numbers
/// ascending in one array and the texts beside them, in place of a key string and a dictionary entry per row. It is asked by the key
/// as the file writes it, or by the number (<see cref="Ids"/>), and gives the row's own text object both times. The few rows whose
/// key is written another way are kept by their key. Listed in the order of the rows it was made from. Nothing changes it.
/// </summary>
public sealed class NumberedTexts : IReadOnlyDictionary<string, string>
{
    /// <summary>The digits a number has at least: 1 (as it is) or 8 (filled with zeros).</summary>
    readonly int digits;
    readonly int[] numbers;
    readonly string[] texts;
    /// <summary>The index of each number row in the order of the source; null when the numbers ascend there.</summary>
    readonly int[] order;
    readonly KeyValuePair<string, string>[] others;
    /// <summary>The place of each of <see cref="others"/> among all rows of the source.</summary>
    readonly int[] otherPlaces;
    readonly Dictionary<string, string> otherByKey;

    /// <summary>The rows with a text by the number their key parses to; of two rows with one number the later one.</summary>
    public IReadOnlyDictionary<int, string> Ids { get; }

    /// <summary>The rows as numbered texts, or <paramref name="rows"/> itself when they are already or when most keys are no numbers.</summary>
    public static IReadOnlyDictionary<string, string> Of(IReadOnlyDictionary<string, string> rows)
    {
        if (rows is null or NumberedTexts || rows.Count == 0) return rows;
        int plain = 0, filled = 0;
        foreach (var (key, _) in rows)
        {
            if (TryNumber(key, 1, out _)) plain++;
            if (TryNumber(key, 8, out _)) filled++;
        }
        int most = Math.Max(plain, filled);
        return most * 2 < rows.Count ? rows : new NumberedTexts(rows, plain >= filled ? 1 : 8, most);
    }

    NumberedTexts(IReadOnlyDictionary<string, string> rows, int digits, int count)
    {
        this.digits = digits;
        numbers = new int[count];
        texts = new string[count];
        others = count == rows.Count ? Array.Empty<KeyValuePair<string, string>>() : new KeyValuePair<string, string>[rows.Count - count];
        otherPlaces = others.Length == 0 ? Array.Empty<int>() : new int[others.Length];
        var places = others.Length == 0 ? null : new int[count];
        int at = 0, other = 0, place = 0;
        bool ascending = true;
        foreach (var row in rows)
        {
            if (TryNumber(row.Key, digits, out int n))
            {
                ascending &= at == 0 || numbers[at - 1] < n;
                if (places != null) places[at] = place;
                (numbers[at], texts[at]) = (n, row.Value);
                at++;
            }
            else (others[other], otherPlaces[other++]) = (row, place);
            place++;
        }
        if (!ascending)
        {
            var keys = new long[count];
            for (int i = 0; i < count; i++) keys[i] = numbers[i];
            var from = Cache.IdSort.Order(keys);
            var words = texts;
            var before = places;
            texts = new string[count];
            if (before != null) places = new int[count];
            order = new int[count];
            for (int i = 0; i < count; i++)
            {
                int row = from[i];
                numbers[i] = (int)keys[row];
                texts[i] = words[row];
                if (before != null) places[i] = before[row];
                order[row] = i;
            }
        }
        if (others.Length > 0) otherByKey = new(others, StringComparer.Ordinal);
        Ids = new ById(this, places);
    }

    public int Count => numbers.Length + others.Length;

    public string this[string key] => TryGetValue(key, out var text) ? text : throw new KeyNotFoundException(key);

    public bool ContainsKey(string key) => TryGetValue(key, out _);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (TryNumber(key, digits, out int n))
        {
            int i = IndexOf(n);
            value = i < 0 ? null : texts[i];
            return i >= 0;
        }
        value = null;
        return otherByKey != null && otherByKey.TryGetValue(key, out value);
    }

    /// <summary>The number of a key that is written with at least <paramref name="digits"/> digits and no zero more: one number has one such key.</summary>
    static bool TryNumber(string key, int digits, out int number)
    {
        number = 0;
        if (key.Length < digits || key.Length > 10 || (key.Length > digits && key[0] == '0')) return false;
        long n = 0;
        foreach (char c in key)
        {
            if (!char.IsAsciiDigit(c)) return false;
            n = n * 10 + (c - '0');
        }
        if (n > int.MaxValue) return false;
        number = (int)n;
        return true;
    }

    /// <summary>The index of the number, or -1. The halves are chosen without a branch: the asks come in no order, and a wrongly
    /// guessed branch costs more than the step.</summary>
    int IndexOf(int number)
    {
        if (number < 0 || numbers.Length == 0) return -1;
        int at = 0;
        for (int left = numbers.Length; left > 1;)
        {
            int half = left >> 1;
            at += half & ((numbers[at + half - 1] - number) >> 31);   // both are 0 or more: the sign bit is "smaller"
            left -= half;
        }
        return numbers[at] == number ? at : -1;
    }

    string KeyOf(int number) => number.ToString(digits == 1 ? "D" : "D8", CultureInfo.InvariantCulture);

    /// <summary>The rows in the source's order: the index of a number row, or the complement of the index of another one.</summary>
    IEnumerable<int> Places()
    {
        int at = 0, other = 0, count = Count;
        for (int place = 0; place < count; place++)
        {
            if (other < otherPlaces.Length && otherPlaces[other] == place) yield return ~other++;
            else yield return order == null ? at++ : order[at++];
        }
    }

    public IEnumerable<string> Keys => Places().Select(i => i < 0 ? others[~i].Key : KeyOf(numbers[i]));

    public IEnumerable<string> Values => Places().Select(i => i < 0 ? others[~i].Value : texts[i]);

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
    {
        foreach (int i in Places()) yield return i < 0 ? others[~i] : new(KeyOf(numbers[i]), texts[i]);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The same rows by number, without the rows that have no text.</summary>
    sealed class ById : IReadOnlyDictionary<int, string>
    {
        readonly NumberedTexts rows;
        /// <summary>The rows of another key form that are the last with their number; null when there are none.</summary>
        readonly Dictionary<int, string> odd;

        /// <param name="places">The place of each number row among all rows; null when every row is a number row.</param>
        public ById(NumberedTexts rows, int[] places)
        {
            this.rows = rows;
            for (int o = 0; o < rows.others.Length; o++)
            {
                var (key, text) = rows.others[o];
                if (string.IsNullOrEmpty(text) || !int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) continue;
                int i = rows.IndexOf(n);
                if (i >= 0 && !string.IsNullOrEmpty(rows.texts[i]) && places[i] > rows.otherPlaces[o]) continue;
                (odd ??= new())[n] = text;
            }
            Count = odd?.Count ?? 0;
            for (int i = 0; i < rows.numbers.Length; i++)
                if (Own(i)) Count++;
        }

        bool Own(int i) => !string.IsNullOrEmpty(rows.texts[i]) && (odd == null || !odd.ContainsKey(rows.numbers[i]));

        public int Count { get; }

        public string this[int id] => TryGetValue(id, out var text) ? text : throw new KeyNotFoundException(id.ToString(CultureInfo.InvariantCulture));

        public bool ContainsKey(int id) => TryGetValue(id, out _);

        public bool TryGetValue(int id, [MaybeNullWhen(false)] out string value)
        {
            if (odd != null && odd.TryGetValue(id, out value)) return true;
            int i = rows.IndexOf(id);
            value = i < 0 || rows.texts[i] is not { Length: > 0 } text ? null : text;
            return value != null;
        }

        public IEnumerable<int> Keys => this.Select(r => r.Key);

        public IEnumerable<string> Values => this.Select(r => r.Value);

        public IEnumerator<KeyValuePair<int, string>> GetEnumerator()
        {
            for (int i = 0; i < rows.numbers.Length; i++)
                if (Own(i)) yield return new(rows.numbers[i], rows.texts[i]);
            if (odd == null) yield break;
            foreach (var row in odd) yield return row;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
