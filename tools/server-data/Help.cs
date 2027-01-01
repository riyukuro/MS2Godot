using System.Reflection;
using System.Text.Json;

namespace ServerData;

/// <summary>What the tool says about itself: each command in plain words, its version, and the clients a pack is for.</summary>
static class Help
{
    /// <summary>The first number of a client that takes server data packs.</summary>
    const string FirstClient = "0.826";

    static readonly (string Command, string Text)[] commands =
    [
        ("show", """
            server-data show <name> --data <game folder> [--find <text>] [--all]

            Prints rows of the game's tables, so that you can find what you want to change and how to name it.

            <name>           a table, or a part of a name: it then stands for all files that have it in theirs
            --data <folder>  the game's Data folder, the one with Xml.m2d
            --find <text>    only the rows with this text or number in them
            --all            every line, also when there are very many

            Example: server-data show string/en/npcname.xml --data "C:\Game\Data" --find Mushroom
            """),
        ("check", """
            server-data check <folder> --data <game folder> [--all] [--nifxml <file>]

            Looks for everything that is wrong with your pack and writes nothing. An error is something that a client would refuse,
            or that does nothing. A warning can be meant.

            <folder>         your folder, the one with pack.json
            --data <folder>  the game's Data folder, of the game that "base" in pack.json names
            --all            a line for each file, also when many have the same fault
            --nifxml <file>  another description of the model files than the one beside this program

            Example: server-data check my-pack --data "C:\Game\Data"
            """),
        ("build", """
            server-data build <folder> --data <game folder> --out <folder> [--all] [--nifxml <file>]

            Checks your pack as "check" does and, when there is no error, writes the pack that the server gives to the players:
            list.json and the folder files. Your own folder stays as it is.

            <folder>         your folder, the one with pack.json
            --data <folder>  the game's Data folder, of the game that "base" in pack.json names
            --out <folder>   where the pack goes: an empty or new folder, or one with an earlier build of a pack
            --all            a line for each file, also when many have the same fault
            --nifxml <file>  another description of the model files than the one beside this program

            Example: server-data build my-pack --data "C:\Game\Data" --out my-pack-built
            """),
        ("merge", """
            server-data merge <folder> --data <game folder> --out <folder> [--import] [--all] [--nifxml <file>]

            Writes a copy of the game folder with your pack in it, for a server that reads its data from such a folder. Only changed
            archives are new; all else are links to the files of the game folder, which stays as it is.

            <folder>         your folder, the one with pack.json
            --data <folder>  the game folder that the server reads
            --out <folder>   a new folder for the copy
            --import         the game folder is the import's own, which is laid out in another way than a player's
            --all            a line for each file, also when many have the same fault
            --nifxml <file>  another description of the model files than the one beside this program

            Windows lets you make links in its developer mode, or as an administrator.

            Example: server-data merge my-pack --data "C:\Game\Data" --out "C:\Game\Merged"
            """),
        ("compare", """
            server-data compare <game folder> <changed folder> --out <folder> [--nifxml <file>]

            Makes a folder for a pack from a game folder that somebody has changed already: a row change for each changed row of a
            table, whole files for the rest. left-out.txt names what can not be in a pack.

            <game folder>     the Data folder as it came with the game
            <changed folder>  the Data folder with the changes
            --out <folder>    an empty or new folder for the result
            --nifxml <file>   another description of the model files than the one beside this program

            Example: server-data compare "C:\Game\Data" "C:\Changed\Data" --out my-pack
            """),
    ];

    const string Answers = """
        server-data <command> --help explains a command, server-data --version says for which clients this program makes packs.
        The program ends with 0 when all is well, 1 when something is wrong with the data, and 2 when the command line is wrong.
        """;

    /// <summary>The answer to a command line that asks for help or for the version, or null.</summary>
    public static string For(string[] args, string usage)
    {
        bool Asks(string a) => a is "--help" or "-h" or "-?" or "/?";
        if (args.Length == 1 && args[0] == "--version") return Version();
        string command = args.Length == 2 && args[0] == "help" ? args[1]
            : args.Length > 0 && !Asks(args[0]) && args.Skip(1).Any(Asks) ? args[0]
            : args.Length > 0 && (Asks(args[0]) || args is ["help"]) ? "" : null;
        if (command == null) return null;
        return commands.FirstOrDefault(c => c.Command == command).Text ?? (command.Length == 0 ? usage + "\n\n" + Answers : null);
    }

    static string Built(string key) => typeof(Help).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } v ? v : null;

    static string Version() => $"""
        server-data {(Built("ClientNumber") is { } number ? $"{number} ({Built("ClientCommit")})" : "built from the source")}
        It makes packs of format 1, for MS2Godot {FirstClient} and later, and for one of two sets of game data: KMS (2525) or GMS2 (12).
        A pack that uses something newer needs a newer client; "build" says which.
        """;

    /// <summary>Which clients can use the pack that was built into <paramref name="folder"/>.</summary>
    public static string Clients(string folder)
    {
        using var list = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, Ms2.Formats.Pack.ServerPack.ListName)));
        var words = list.RootElement.TryGetProperty("requires", out var r) ? r.EnumerateArray().Select(w => w.GetString()).ToList() : [];
        // the client that came with this program knows every word the program writes; an older one may not
        string from = words.Count == 0 ? FirstClient + " and later" : (Built("ClientNumber") is { } own ? own + " and later" : "of the same source and later") + $" (it needs: {string.Join(", ", words)})";
        return $"the pack is for MS2Godot {from}, with {list.RootElement.GetProperty("base").GetProperty("region").GetString()} game data";
    }
}
