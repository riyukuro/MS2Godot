using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

public enum SnapshotTheme { Dark, Yellow }

/// <summary>What the player has chosen for the two damage meters of an extended server, kept on this computer for every character: the
/// value on show, "boss only", the further columns in their order, and the colour.</summary>
public sealed class SnapshotMeterChoices
{
    public const string TypeName = "SnapshotMeter", File = TypeName + ".xml";
    /// <summary>The further columns beside the value itself.</summary>
    public const int MostColumns = Hud.NativeDamageMeter.MostColumns;

    public sealed class Side
    {
        public SnapshotFigure Value { get; internal set; }
        public bool BossOnly { get; internal set; }
        public IReadOnlyList<SnapshotFigure> Columns => columns;
        internal readonly List<SnapshotFigure> columns = new(MostColumns);
    }

    readonly ICharacterFolder folder;
    readonly Side[] sides = [new(), new()];

    public SnapshotTheme Theme { get; private set; }
    /// <summary>Goes up with every change.</summary>
    public int Version { get; private set; }

    public SnapshotMeterChoices(ICharacterFolder folder = null)
    {
        this.folder = folder;
        Load();
    }

    public Side Of(MeterDialog dialog) => sides[(int)dialog];

    public void NextValue(MeterDialog dialog)
    {
        var s = Of(dialog);
        s.Value = SnapshotMeterFigures.Next(s.Value, s.BossOnly);
        Changed();
    }

    public void SetBossOnly(MeterDialog dialog, bool on)
    {
        var s = Of(dialog);
        if (s.BossOnly == on) return;
        s.BossOnly = on;
        s.Value = SnapshotMeterFigures.Fitting(s.Value, on);
        Changed();
    }

    public void SetTheme(SnapshotTheme theme)
    {
        if (theme == Theme) return;
        Theme = theme;
        Changed();
    }

    /// <summary>A column more at the end, or the one there is taken out; false when there is no room for another.</summary>
    public bool Toggle(MeterDialog dialog, SnapshotFigure figure)
    {
        var c = Of(dialog).columns;
        if (!c.Remove(figure))
        {
            if (c.Count == MostColumns) return false;
            c.Add(figure);
        }
        Changed();
        return true;
    }

    /// <summary>The column goes one place to the left (-1) or right (1); false at the end of the row.</summary>
    public bool Move(MeterDialog dialog, SnapshotFigure figure, int by)
    {
        var c = Of(dialog).columns;
        int at = c.IndexOf(figure), to = at + by;
        if (at < 0 || to < 0 || to >= c.Count) return false;
        (c[at], c[to]) = (c[to], c[at]);
        Changed();
        return true;
    }

    /// <summary>The file has been written by something else: the choices are read anew.</summary>
    public void Reload()
    {
        Theme = SnapshotTheme.Dark;
        foreach (var s in sides)
        {
            (s.Value, s.BossOnly) = (SnapshotFigure.Damage, false);
            s.columns.Clear();
        }
        Load();
        Version++;
    }

    void Changed()
    {
        Version++;
        Save();
    }

    static string Child(int side) => side == (int)MeterDialog.Party ? "party" : "solo";

    void Load()
    {
        if (DialogSettings.Parse(TypeName, folder?.Read(File)) is not { } saved) return;
        Theme = saved.GetAttrText("theme") == "yellow" ? SnapshotTheme.Yellow : SnapshotTheme.Dark;
        for (int i = 0; i < sides.Length; i++)
        {
            var s = sides[i];
            bool bossOnly = false;
            int value = 0;
            saved.Get(Child(i), "bossOnly", ref bossOnly);
            saved.Get(Child(i), "value", ref value);
            s.BossOnly = bossOnly;
            s.Value = SnapshotMeterFigures.Fitting(Known(value) ?? SnapshotFigure.Damage, bossOnly);
            foreach (int of in saved.Rows(Child(i) + "Column", "of"))
                if (Known(of) is { } figure && s.columns.Count < MostColumns && !s.columns.Contains(figure)) s.columns.Add(figure);
        }

        static SnapshotFigure? Known(int of) => of is >= 0 and < SnapshotMeterFigures.Count ? (SnapshotFigure)of : null;
    }

    void Save()
    {
        if (folder == null) return;
        var to = new DialogSettings(TypeName);
        to.SetAttr("theme", Theme == SnapshotTheme.Yellow ? "yellow" : "dark");
        for (int i = 0; i < sides.Length; i++)
        {
            to.Set(Child(i), "value", (int)sides[i].Value);
            to.Set(Child(i), "bossOnly", sides[i].BossOnly);
            foreach (var c in sides[i].columns) to.AddRow(Child(i) + "Column", "of", (int)c);
        }
        folder.Write(File, to.ToString());
    }
}
