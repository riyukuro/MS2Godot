using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>The author's tool for server data packs (docs/server-data.md, "For authors").</summary>
static class Tool
{
    const string Usage = """
        server-data check <folder> --data <game folder> [--all]
        server-data build <folder> --data <game folder> --out <folder> [--all]
        server-data compare <game folder> <changed folder> --out <folder>

        <game folder> is the game's Data folder. docs/server-data.md says what an author's folder holds.
        Many files of a folder with the same fault take one line; --all has a line for each.
        """;

    /// <returns>0: done, 1: something is wrong with the data, 2: the command line is.</returns>
    public static int Run(string[] args, TextWriter to)
    {
        var folders = new List<string>();
        var report = new Report();
        string data = null, output = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] is "--data" or "--out")
            {
                if (i + 1 == args.Length) return Wrong(args[i] + " needs a folder");
                if (args[i] == "--data") data = args[++i]; else output = args[++i];
            }
            else if (args[i] == "--all") report.All = true;
            else if (args[i].StartsWith("--", StringComparison.Ordinal)) return Wrong($"{args[i]} is not known");
            else folders.Add(args[i]);
        }
        try
        {
            switch (args.FirstOrDefault())
            {
                case "check" when folders.Count == 1 && data != null && output == null:
                case "build" when folders.Count == 1 && data != null && output != null:
                    var pack = AuthorFolder.Read(folders[0], report);
                    using (var plain = new PackSet(data)) pack.Check(plain, report);
                    if (output != null && report.Errors.Count == 0) pack.Build(output, report);
                    break;
                case "compare" when folders.Count == 2 && data == null && output != null && !report.All:
                    FolderCompare.Run(folders[0], folders[1], output, report);
                    break;
                default:
                    return Wrong(null);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ToolException) { report.Error(e.Message); }
        report.Write(to);
        return report.Errors.Count == 0 ? 0 : 1;

        int Wrong(string why)
        {
            if (why != null) to.WriteLine(why);
            to.WriteLine(Usage);
            return 2;
        }
    }
}

/// <summary>The tool can not go on; the message is for the author.</summary>
sealed class ToolException(string message) : Exception(message);
