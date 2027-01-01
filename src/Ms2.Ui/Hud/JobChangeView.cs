namespace Ms2.Ui.Hud;

/// <summary>A skill of the job in its preview, with its place among the eight.</summary>
public readonly record struct PreviewSkill(int Place, uint Id, string Name, string Level, string Icon);

/// <summary>What the preview of a job shows, for a mouse and for fingers: the job's names and texts, its film, how hard it is and its
/// skills. <see cref="JobChangeDialogController"/> fills it; it reports nothing, the talk below it asks.</summary>
public sealed class JobChangeView : WindowView
{
    /// <summary>The symbols go by the character's job number, which is ten times the number of the job here (10 is the knight's, 100 in the symbols).
    /// The movie asks for the short number, finds only 10, the beginner's, and so stays at the beginner's sign for every job.</summary>
    public const int SymbolStep = 10;
    public const string FilmPath = "Common/jobPreview_";

    public Action Moved = static () => { };

    public int Job { get; private set; }
    public string Main { get; private set; } = "";
    public string Sub { get; private set; } = "";
    public string Specific { get; private set; } = "";
    public string History { get; private set; } = "";
    /// <summary>The film of the job, empty for a job that has no texts: the client starts both together.</summary>
    public string Film { get; private set; } = "";
    /// <summary>How hard the job is, the frame of the stars' picture (0 to 5); -1 while nothing is known.</summary>
    public int Difficulty { get; private set; } = -1;
    public IReadOnlyList<PreviewSkill> Skills { get; private set; } = [];

    /// <summary>The tooltip of the skill at a place.</summary>
    public Func<int, IDictionary<string, object>> TipOfSkill = static _ => null;

    public void SetJob(int job, string main, string sub, string specific, string history)
    {
        (Job, Main, Sub, Specific, History, Film) = (job, main, sub, specific, history, FilmPath + job.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".usm");
        Moved();
    }

    public void SetSkills(IReadOnlyList<PreviewSkill> skills, int difficulty) { (Skills, Difficulty) = (skills, difficulty); Moved(); }
}
