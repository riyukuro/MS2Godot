namespace Ms2.Ui.ServerBlocks;

/// <summary>The switches of the option page "From the server". Each kind of block that can be seen has one, and "hide all" is over them.</summary>
public readonly record struct ServerBlockWishes(bool HideAll, bool Panels, bool Marks)
{
    public static readonly ServerBlockWishes All = new(false, true, true);

    public bool ShowsPanels => Panels && !HideAll;
    public bool ShowsMarks => Marks && !HideAll;
}
