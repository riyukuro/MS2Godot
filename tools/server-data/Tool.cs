using Ms2.Formats.Nif;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>The author's tool for server data packs (docs/server-data.md, "For authors").</summary>
static class Tool
{
    const string Usage = """
        server-data show <name> --data <game folder> [--find <text>] [--all]
        server-data check <folder> --data <game folder> [--all] [--nifxml <file>]
        server-data build <folder> --data <game folder> --out <folder> [--all] [--nifxml <file>]
        server-data merge <folder> --data <game folder> --out <folder> [--import] [--all] [--nifxml <file>]
        server-data compare <game folder> <changed folder> --out <folder> [--nifxml <file>]

        <game folder> is the game's Data folder. docs/server-data.md of the client's source says what an author's folder holds.
        merge writes a copy of the game folder with the author's folder laid over it, for a server's import: changed archives are
        new, all else are links. --import is for the import's own data folder, which is laid out in another way than the client's.
        show prints rows of the game's tables, each with the name that a row change gives it: "show string/en/npcname.xml --find Mushroom".
        A part of a name stands for all files that have it in theirs. Without --find it lists the names, or the first rows of the one table.
        Pictures, models and map parts are found with their archive before the name: "show Resource/Image/item/icon/132".
        Many files of a folder with the same fault take one line; --all has a line for each.
        nif.xml describes the model files; it is needed for a pack with models. Without --nifxml it is the file that
        MS2_NIFXML names, or the one beside the tool.
        """;

    /// <returns>0: done, 1: something is wrong with the data, 2: the command line is.</returns>
    public static int Run(string[] args, TextWriter to)
    {
        if (Help.For(args, Usage) is { } help) { to.WriteLine(help); return 0; }
        var folders = new List<string>();
        var report = new Report();
        bool import = false;
        string data = null, output = null, nifXml = null, find = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] is "--data" or "--out")
            {
                if (i + 1 == args.Length) return Wrong(args[i] + " needs a folder");
                if (args[i] == "--data") data = args[++i]; else output = args[++i];
            }
            else if (args[i] == "--nifxml")
            {
                if (++i == args.Length) return Wrong("--nifxml needs a file");
                nifXml = args[i];
            }
            else if (args[i] == "--find")
            {
                if (++i == args.Length || args[i].Length == 0) return Wrong("--find needs a text");
                find = args[i];
            }
            else if (args[i] == "--all") report.All = true;
            else if (args[i] == "--import") import = true;
            else if (args[i].StartsWith("--", StringComparison.Ordinal)) return Wrong($"{args[i]} is not known");
            else folders.Add(args[i]);
        }
        var models = new ModelFiles(nifXml);
        if (folders.Count == 1) report.Folder = folders[0];
        try
        {
            switch (args.FirstOrDefault())
            {
                case var _ when import && args[0] != "merge":
                    return Wrong("--import is for merge");
                case "show" when folders.Count == 1 && data != null && output == null && nifXml == null:
                    using (var plain = new PackSet(FolderFiles.Data(data))) TableRows.Show(plain, folders[0], find, report);
                    break;
                case "merge" when find == null && folders.Count == 1 && data != null && output != null:
                    var own = AuthorFolder.Read(folders[0], models, report);
                    using (var plain = new PackSet(FolderFiles.Data(data))) own.Merge(plain, output, import, report);
                    break;
                case "check" when find == null && folders.Count == 1 && data != null && output == null:
                case "build" when find == null && folders.Count == 1 && data != null && output != null:
                    var pack = AuthorFolder.Read(folders[0], models, report);
                    using (var plain = new PackSet(FolderFiles.Data(data))) pack.Check(plain, report);
                    if (output != null && report.Errors.Count == 0) pack.Build(output, report);
                    if (output != null && report.Errors.Count == 0) report.Note(Help.Clients(output));
                    break;
                case "compare" when find == null && folders.Count == 2 && data == null && output != null && !report.All:
                    FolderCompare.Run(folders[0], folders[1], output, models, report);
                    break;
                default:
                    return Wrong(null);
            }
        }
        catch (Exception e) when (ForTheAuthor(e)) { report.Error(e.Message); }
        // from several threads, each with its own fault: the first says it
        catch (AggregateException e) when (e.Flatten().InnerExceptions is var all && all.All(ForTheAuthor)) { report.Error(all[0].Message); }
        report.Write(to);
        return report.Errors.Count == 0 ? 0 : 1;

        static bool ForTheAuthor(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or ToolException;
        int Wrong(string why)
        {
            if (why != null) to.WriteLine(why);
            to.WriteLine(Usage);
            return 2;
        }
    }
}

/// <summary>The description of the model files (nif.xml), looked for when the first model is checked.</summary>
sealed class ModelFiles(string named)
{
    NifSpec spec;

    /// <summary>--nifxml, else what MS2_NIFXML names, else the copy beside the tool; null for none.</summary>
    public string Path => named ?? (Environment.GetEnvironmentVariable("MS2_NIFXML") is { Length: > 0 } set ? set : NifXmlLookup.ShippedPath(AppContext.BaseDirectory));

    public NifSpec Spec
    {
        get
        {
            if (spec != null) return spec;
            if (Path is not { } path) throw new ToolException("the pack has models, and there is no nif.xml to check them with: name it with --nifxml");
            if (!NifXmlLookup.IsValidNifXml(path)) throw new ToolException($"{path}: it is no nif.xml; name another with --nifxml");
            try { return spec = new NifSpec(path); }
            catch (Exception e) { throw new ToolException($"{path}: {e.Message}"); }
        }
    }
}

/// <summary>The tool can not go on; the message is for the author.</summary>
sealed class ToolException(string message) : Exception(message);
