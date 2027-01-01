using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>Puts the line of the author's file behind a message about a row change or a field of pack.json.</summary>
sealed class Lines(string folder)
{
    static readonly Regex change = new(@"^(rows/.+?\.json): change ([0-9]+): ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        reader = new(@"\s*(?:Path: \S* \| )?LineNumber: ([0-9]+) \| BytePositionInLine: [0-9]+\.", RegexOptions.CultureInvariant),
        field = new("\"([^\"]+)\"", RegexOptions.CultureInvariant),
        id = new("model id ([0-9a-fA-F-]{32,36})", RegexOptions.CultureInvariant);

    readonly Dictionary<string, List<int>> changes = new(StringComparer.Ordinal);

    public string Put(string message)
    {
        // the JSON reader counts from 0
        if (reader.Match(message) is { Success: true } r) return With(reader.Replace(message, "", 1), int.Parse(r.Groups[1].Value) + 1);
        int line = folder == null ? 0
            : change.Match(message) is { Success: true } c ? OfChange(c.Groups[1].Value, int.Parse(c.Groups[2].Value))
            : message.StartsWith(AuthorFolder.Head + ": ", StringComparison.Ordinal) ? OfHead(message) : 0;
        return With(message, line);
    }

    /// <summary>Behind the first line of a message that lists rows below it.</summary>
    static string With(string message, int line)
    {
        int end = message.IndexOf('\n');
        return line <= 0 ? message : end < 0 ? $"{message} (line {line})" : $"{message[..end]} (line {line}){message[end..]}";
    }

    byte[] Bytes(string file)
    {
        string path = Path.Combine(folder, file);
        try { return FolderFiles.Fault(path, ServerPackRules.MaxFile) == null ? File.ReadAllBytes(path) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    int OfChange(string file, int number)
    {
        if (!changes.TryGetValue(file, out var lines)) changes[file] = lines = Starts(Bytes(file));
        return number <= lines.Count ? lines[number - 1] : 0;
    }

    /// <summary>The line on which each change of a row file begins.</summary>
    static List<int> Starts(byte[] b)
    {
        var lines = new List<int>();
        int mark = ServerPackRules.Mark(b), line = 1, seen = mark;
        try
        {
            var r = new Utf8JsonReader(b.AsSpan(mark), new JsonReaderOptions { MaxDepth = 8 });
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) return lines;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                bool own = r.ValueTextEquals("changes"u8);
                r.Read();
                if (!own) { r.Skip(); continue; }
                if (r.TokenType != JsonTokenType.StartArray) return lines;
                while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                {
                    int at = mark + (int)r.TokenStartIndex;
                    line += b.AsSpan(seen, at - seen).Count((byte)'\n');
                    seen = at;
                    lines.Add(line);
                    r.Skip();
                }
                return lines;
            }
        }
        catch (JsonException) { }       // the changes before the fault have their lines
        return lines;
    }

    int OfHead(string message)
    {
        string text = Encoding.UTF8.GetString(Bytes(AuthorFolder.Head));
        int at = id.Match(message) is { Success: true } model ? text.IndexOf(model.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
            : field.Match(message) is { Success: true } f && Regex.Match(text, Regex.Escape(f.Value) + @"\s*:") is { Success: true } named ? named.Index : -1;
        return at < 0 ? 0 : text.AsSpan(0, at).Count('\n') + 1;
    }
}
