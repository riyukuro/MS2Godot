using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Ui.Skills;

/// <summary>One &lt;job&gt; of Table/jobPreview.xml (JobPreview, uijobchangedialog.cpp:207-238): the difficulty and the preview
/// skills with the level each is learned at, in file order.</summary>
public sealed class JobPreview
{
    public int Difficulty;
    public readonly List<uint> Skills = new();
    public readonly List<ushort> Levels = new();
}

/// <summary>One &lt;job&gt; of korJobDescription.xml (JobDescription, uijobchangedialog.cpp:240-262): the two job names and the
/// two texts, whose "\n" escapes are new lines.</summary>
public sealed class JobDescription
{
    public string Main = "", Sub = "", Specific = "", History = "";
}

/// <summary>
/// UIJobChangeDialog::LoadTables (@0x1419db600, uijobchangedialog.cpp:200): the job change dialog's own two tables, read at
/// its construction. LoadJobPreview (@0x1419db630) reads Table/jobPreview.xml and LoadJobDescription (@0x1419db970)
/// korJobDescription.xml of the string folder (FUN_14071ae20); both take the &lt;job&gt; children of &lt;ms2&gt; by "code" into a
/// CMap (SetAt: a later row of a code replaces the earlier one). A missing file or a document without &lt;ms2&gt; leaves the
/// table empty.
/// </summary>
public sealed class JobPreviewTable
{
    public static readonly JobPreviewTable Empty = new();

    readonly Dictionary<int, JobPreview> previews = new();
    readonly Dictionary<int, JobDescription> descs = new();

    /// <summary>The preview codes (the whole-list tests walk them).</summary>
    public IEnumerable<int> PreviewJobs => previews.Keys;
    public IEnumerable<int> DescriptionJobs => descs.Keys;

    public static JobPreviewTable Parse(XDocument preview, XDocument description)
    {
        var t = new JobPreviewTable();
        if (preview?.Root is { Name.LocalName: "ms2" } p)
            foreach (var job in p.Elements("job"))
            {
                var d = new JobPreview { Difficulty = I(job, "difficulty") };
                foreach (var s in job.Elements("skill"))
                {
                    d.Skills.Add(unchecked((uint)I(s, "id")));
                    d.Levels.Add(unchecked((ushort)I(s, "level")));
                }
                t.previews[I(job, "code")] = d;
            }
        if (description?.Root is { Name.LocalName: "ms2" } r)
            foreach (var job in r.Elements("job"))
                t.descs[I(job, "code")] = new JobDescription
                {
                    Main = (string)job.Attribute("mainJobName") ?? "",
                    Sub = (string)job.Attribute("subJobName") ?? "",
                    Specific = ((string)job.Attribute("specific") ?? "").Replace("\\n", "\n"),
                    History = ((string)job.Attribute("history") ?? "").Replace("\\n", "\n"),
                };
        return t;
    }

    public JobPreview Preview(int job) => previews.GetValueOrDefault(job);
    public JobDescription Description(int job) => descs.GetValueOrDefault(job);

    /// <summary>IsHardJob (@0x1419dc530, uijobchangedialog.cpp:333): the job's preview difficulty is 5 or more.</summary>
    public bool IsHardJob(int job) => Preview(job) is { } p && p.Difficulty >= 5;

    /// <summary>XmlGetAttr(int): an absent or unreadable attribute leaves 0.</summary>
    static int I(XElement e, string name) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}
