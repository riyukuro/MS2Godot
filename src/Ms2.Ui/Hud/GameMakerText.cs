using Ms2.Formats.World;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// The Design Lab console's own English text (our feature: the client has no project row, so its string tables hold none): the button
/// labels, the notice for each answer code of the server's Ugd project reply, and the two confirm questions. Kept in one table so
/// the console, its tests and a later translation read the same place.
/// </summary>
public static class GameMakerText
{
    public static string Save => OwnWords.Of("Save");
    public static string Load => OwnWords.Of("Load");
    public static string Start => OwnWords.Of("Start");
    public static string Stop => OwnWords.Of("Stop");
    public static string Rename => OwnWords.Of("Rename");
    public static string Delete => OwnWords.Of("Delete");

    /// <summary>The name box is empty where a name is needed (a first save, a rename): nothing is sent.</summary>
    public static string NameNeeded => OwnWords.Of("Type a project name in the box first.");
    /// <summary>Save between a Load and its answer: nothing is sent.</summary>
    public static string StillLoading => OwnWords.Of("The project is still loading. Try again in a moment.");
    /// <summary>The list line when the account holds no project.</summary>
    public static string NoProjects => OwnWords.Of("No projects saved yet.");
    /// <summary>The Start question when cubes were placed or removed since the last save or load.</summary>
    public static string StartDropsCubes => OwnWords.Of("Start puts the saved project back and removes the cubes you placed since the last save. Start anyway?");
    /// <summary>The Load question under the same condition.</summary>
    public static string LoadDropsCubes => OwnWords.Of("Loading replaces the cubes in this room, and the ones you placed since the last save are lost. Load anyway?");
    /// <summary>The Load question when the held project is loaded again over script text that was not saved, alone or with the cubes'.</summary>
    public static string LoadDropsText => OwnWords.Of("Loading this project again puts its saved script back, and the script text you did not save is lost. Load anyway?");
    public static string LoadDropsBoth => OwnWords.Of("Loading replaces the cubes in this room and puts the saved script back. The cubes and the script text you did not save are lost. Load anyway?");
    /// <summary>The question before a project is deleted.</summary>
    public static string DeleteAsk => OwnWords.Of("Delete this project? This cannot be undone.");

    /// <summary>The result codes the server's reply carries, with their notice. Ok is not here: its notice depends on the request.</summary>
    static Dictionary<UgdCode, string> refusals => new()
    {
        [UgdCode.Name] = OwnWords.Of("That project name cannot be used. Use 1 to 30 letters or numbers."),
        [UgdCode.Script] = OwnWords.Of("The script is too long to keep in a project."),
        [UgdCode.Cubes] = OwnWords.Of("Too many cubes for one project."),
        [UgdCode.Full] = OwnWords.Of("You already have the most projects. Delete one first."),
        [UgdCode.NotFound] = OwnWords.Of("That project no longer exists."),
        [UgdCode.Failed] = OwnWords.Of("The project could not be stored. Try again."),
        [UgdCode.NotYourLab] = OwnWords.Of("Projects work only inside your own Design Lab."),
        [UgdCode.NoProject] = OwnWords.Of("Save or load a project first."),
        [UgdCode.ScriptError] = OwnWords.Of("The project's script did not start."),
        [UgdCode.TooSoon] = OwnWords.Of("Wait a moment, then try again."),
        [UgdCode.TooOften] = OwnWords.Of("You can publish once every 10 minutes."),
        [UgdCode.Description] = DescriptionRule,
        [UgdCode.NotCleared] = OwnWords.Of("Clear this version of the project first."),
        [UgdCode.AlreadyRated] = OwnWords.Of("You already rated this version."),
        [UgdCode.Score] = OwnWords.Of("A rating is 1-5."),
        [UgdCode.OwnEntry] = OwnWords.Of("That is your own project."),
        [UgdCode.AlreadyReported] = OwnWords.Of("You already reported this project."),
        [UgdCode.Reason] = OwnWords.Of("Give a report reason of 1-5."),
        [UgdCode.Hidden] = OwnWords.Of("This published project is hidden."),
        [UgdCode.NotGm] = OwnWords.Of("Only a GM may hide or unhide a published project."),
        [UgdCode.PublishedHeld] = OwnWords.Of("A published project is played, not saved. Load one of your own projects first."),
        [UgdCode.Search] = SearchRule,
    };

    // ---- Published projects (publish from the console, the browse dialog, the script editor) ----

    public static string Publish => OwnWords.Of("Publish");
    public static string Browse => OwnWords.Of("Browse");
    public static string Editor => OwnWords.Of("Script");
    public static string Play => OwnWords.Of("Play");
    public static string Rate => OwnWords.Of("Rate");
    public static string Report => OwnWords.Of("Report");
    public static string Withdraw => OwnWords.Of("Withdraw");
    public static string Hide => OwnWords.Of("Hide");
    public static string Unhide => OwnWords.Of("Unhide");
    public static string Cancel => OwnWords.Of("Cancel");
    public static string Search => OwnWords.Of("Search");
    public static string Clear => OwnWords.Of("Clear");

    /// <summary>The longest description and search the server takes (UgdPublishRules.MaxDescriptionLength, MaxSearchLength).</summary>
    public const int MaxDescription = 200, MaxSearch = 30;
    /// <summary>The refusal of a description over <see cref="MaxDescription"/> or not one line (also shown before sending).</summary>
    public static string DescriptionRule => OwnWords.Of("A description is at most 200 characters on one line.");
    /// <summary>The refusal of a search over <see cref="MaxSearch"/> characters (also shown before sending).</summary>
    public static string SearchRule => OwnWords.Of("A search is at most 30 characters.");
    /// <summary>The line above the description box of a publish.</summary>
    public static string DescriptionOf(string name) => OwnWords.Of("Description of {0} (one line, up to 200 characters):", name);

    /// <summary>The description the server keeps (UgdPublishRules.Description): trimmed, at most <see cref="MaxDescription"/>
    /// characters and no control character; null when it breaks the rule (nothing is sent then).</summary>
    public static string CleanDescription(string text)
    {
        string t = (text ?? "").Trim();
        if (t.Length > MaxDescription) return null;
        foreach (char c in t) if (char.IsControl(c)) return null;
        return t;
    }

    /// <summary>The search the server takes (UgdPublishRules.Search): trimmed, at most <see cref="MaxSearch"/> characters; null when longer.</summary>
    public static string CleanSearch(string text)
    {
        string t = (text ?? "").Trim();
        return t.Length > MaxSearch ? null : t;
    }

    /// <summary>The browse dialog's title and its column heads.</summary>
    public static string BrowseTitle => OwnWords.Of("Published Projects");
    public static string AuthorHead => OwnWords.Of("Author");
    public static string ProjectHead => OwnWords.Of("Project");
    public static string RatingHead => OwnWords.Of("Rating");
    /// <summary>The sort tabs, in UgdBrowseSort order.</summary>
    public static string[] Sorts => new[] { OwnWords.Of("Newest"), OwnWords.Of("Top Rated"), OwnWords.Of("Friends"), OwnWords.Of("Mine") };
    /// <summary>The report reasons, in UgdReportReason order (1-5).</summary>
    public static string[] Reasons => new[] { OwnWords.Of("Offensive"), OwnWords.Of("Copied"), OwnWords.Of("Broken"), OwnWords.Of("Spam"), OwnWords.Of("Other") };
    /// <summary>The page of the browse dialog when no entry is selected, and when the page is empty.</summary>
    public static string PickEntry => OwnWords.Of("Select a published project to see it here.");
    public static string NoEntries => OwnWords.Of("No published projects here.");
    /// <summary>The line above the score buttons, and above the reason buttons.</summary>
    public static string RateAsk => OwnWords.Of("Your rating for this version:");
    public static string ReportAsk => OwnWords.Of("Why do you report this project?");

    /// <summary>The rating column: the average with one decimal and the count, or a dash with none.</summary>
    public static string Rating(int count, short average100) =>
        count <= 0 ? "-" : $"{(average100 / 100.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} ({count})";

    /// <summary>The list column of the project: its name, marked when hidden (only the own list shows hidden ones).</summary>
    public static string EntryName(UgdPublishedEntry e) => e.Hidden ? OwnWords.Of("[Hidden] {0}", e.Name) : e.Name;

    /// <summary>The lines of the selected entry's page under its name and author: the description, then the facts.</summary>
    public static IEnumerable<string> EntryLines(UgdPublishedEntry e)
    {
        if (e.Hidden) yield return OwnWords.Of("Hidden: only you and GMs can see or play it.");
        yield return e.Description.Length > 0 ? e.Description : OwnWords.Of("(no description)");
        yield return "";
        yield return OwnWords.Of("Version {0}, {1} cubes, script {2} B", e.Version, e.Cubes, e.ScriptBytes);
        yield return e.RatingCount <= 0 ? OwnWords.Of("Not rated yet") : OwnWords.Of("Rating {0}", Rating(e.RatingCount, e.Average100));
        yield return e.Clears == 1 ? OwnWords.Of("Cleared once") : OwnWords.Of("Cleared {0} times", e.Clears);
        if (e.ClearedByMe)
            yield return e.MyScore > 0 ? OwnWords.Of("You cleared this version and rated it {0}.", e.MyScore) : OwnWords.Of("You cleared this version. You can rate it.");
        else
            yield return OwnWords.Of("Clear this version to rate it.");
    }

    /// <summary>The publish date of an entry (UTC, unix seconds), as the date column of the mail page.</summary>
    public static string Date(long unixSeconds) =>
        DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, unixSeconds)).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    // ---- Script editor ----

    /// <summary>The editor's title: the project it saves into.</summary>
    public static string EditorTitle(string project) => OwnWords.Of("Script: {0}", project);
    /// <summary>The byte counter under the script (UTF-8 bytes, the limit the server and the console take).</summary>
    public static string Bytes(int used, int max) => $"{used} / {max} B";
    /// <summary>The script is over the limit: nothing is sent.</summary>
    public static string TooLarge(int max) => OwnWords.Of("The script is over {0} bytes. Shorten it before saving.", max);
    /// <summary>The editor's line under the counter: no error yet, or the server's errors since the last save or start.</summary>
    public static string NoErrors => OwnWords.Of("No script errors.");
    public static string ErrorsHead => OwnWords.Of("Script errors:");
    /// <summary>The editor opens on a project that is held: a first save needs a name (the console's box).</summary>
    public static string EditorNeedsProject => OwnWords.Of("Save or load a project in the console first, then open the script.");
    /// <summary>Save or Run while the console is closed (it opens again at the next entry of the lab): nothing is sent.</summary>
    public static string EditorNeedsConsole => OwnWords.Of("The console is closed, so nothing was sent. Enter your design lab again to open it.");
    /// <summary>Save with no change since the last save or load: nothing is sent.</summary>
    public static string EditorNothingChanged => OwnWords.Of("The script has no changes to save.");
    /// <summary>The editor's line for a project whose stored script this client has not seen.</summary>
    public static string EditorUnknown(int bytes) => bytes < 0
        ? OwnWords.Of("The saved script of this project is not loaded here, so the box is empty.")
        : OwnWords.Of("The saved script of this project ({0} bytes) is not loaded here, so the box is empty.", bytes);
    /// <summary>The editor's line when the stored script is another one than the text in the box was made from.</summary>
    public static string EditorForeign => OwnWords.Of("The project's saved script is not the text in the box.");
    /// <summary>The questions before a save replaces a stored script the player has not seen, or removes it.</summary>
    public static string ReplaceUnknownAsk(int bytes) => bytes < 0
        ? OwnWords.Of("This project already has a saved script that this window does not show. Replace it with the text in the box?")
        : OwnWords.Of("This project already has a saved script ({0} bytes) that this window does not show. Replace it with the text in the box?", bytes);
    public static string ReplaceForeignAsk => OwnWords.Of("The project's saved script changed after you started typing. Replace it with the text in the box?");
    public static string EraseAsk => OwnWords.Of("The new script is empty. Remove the project's saved script?");
    /// <summary>The editor's Save and Open file buttons.</summary>
    public static string OpenFile => OwnWords.Of("Open file");
    /// <summary>The editor's button that runs the typed script now (the console's script path).</summary>
    public static string Run => OwnWords.Of("Run");

    /// <summary>The pager under a list of more projects than one page holds.</summary>
    public static string PagePrev => OwnWords.Of("Prev");
    public static string PageNext => OwnWords.Of("Next");
    public static string Page(int page, int pages) => OwnWords.Of("Page {0} of {1}", page, pages);

    /// <summary>The notice for an answer that came with no known code (a newer server).</summary>
    public static string Unknown(byte code) => OwnWords.Of("The Design Lab answered with an unknown result ({0}).", code);

    /// <summary>The notice for an answer whose body does not fit its layout (it changes nothing).</summary>
    public static string Unreadable => OwnWords.Of("The Design Lab sent an answer this client cannot read.");

    /// <summary>The notice an answer shows: null when it shows none. A list only refreshes the rows. The server already puts a notice of its
    /// own, with the details, in the chat for a saved, loaded, stopped, renamed or deleted project, so an Ok for those shows nothing here;
    /// an Ok for a start has no server notice, so it keeps ours. A refusal always shows our text.</summary>
    public static string For(UgdReply r)
    {
        if (r.Malformed) return Unreadable;
        if (r.Ok) return r.Sub == UgdSub.Start ? OwnWords.Of("Script started.") : null;
        return refusals.TryGetValue((UgdCode)r.Code, out var text) ? text : Unknown(r.Code);
    }

    /// <summary>The line of one project in the list: its name, cubes and the script size.</summary>
    public static string Row(UgdProjectInfo p, bool held) =>
        $"{(held ? "> " : "")}{p.Name}  {OwnWords.Of("({0} cubes, {1} B)", p.Cubes, p.ScriptBytes)}";
}
