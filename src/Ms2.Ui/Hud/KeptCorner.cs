namespace Ms2.Ui.Hud;

/// <summary>
/// Where the player moved a part of the main display that the client places by its CAlignmentInfo (the quest tracker, the minimap):
/// the corner of the stage and how far from it, kept in the part's settings file. The client goes by the part's height of the moment,
/// and one that is moved low stands elsewhere when it has other lines; ours goes by its width and its top.
/// </summary>
sealed class KeptCorner(int align, float x, float y)
{
    readonly AlignmentInfo info = new(align, x, y);

    public void Reset() => info.Reset();

    /// <summary>In whole steps: a place read back from the file is off by a hair, and the corner rounds up.</summary>
    public void Take(UiHost host, (float X, float Y) at, double width) =>
        info.Classify(MathF.Round(at.X), MathF.Round(at.Y), (float)width, 0, (float)host.Player.StageW, (float)host.Player.StageH);

    // says that a lower corner's distance is that of the part's top: the client's own files have the bottom's
    const string MeasuredFrom = "offsetFrom", Top = "top";

    /// <summary>A file without a corner has a place that was never used again (the client takes none from it either): the part starts in
    /// its first one. For a lower corner of the client's the file's place counts.</summary>
    public void Load(DialogSettings s, UiHost host, double width)
    {
        if (!info.Load(s)) info.Reset();
        else if (info.Align is 7 or 8 && s.GetAttrText(MeasuredFrom) != Top)
        {
            var (x, y, _) = DialogTransform.Read(s, host.Player.StageW, host.Player.StageH);
            Take(host, (x, y), width);
        }
    }

    public void Save(DialogSettings s)
    {
        info.Save(s);
        s.SetAttr(MeasuredFrom, Top);
    }

    /// <summary>Puts the part there; a stage that became smaller still shows it.</summary>
    public (double X, double Y) Place(UiHost host, double width, double height)
    {
        double w = host.Player.StageW, h = host.Player.StageH;
        double px = (info.Align is 6 or 8 ? (int)w - (int)width : 0) + (int)info.X, py = (info.Align is 7 or 8 ? (int)h : 0) + (int)info.Y;
        return (Math.Clamp(px, 0, Math.Max(0, w - width)), Math.Clamp(py, 0, Math.Max(0, h - DockPolicy.Below(host.Model) - height)));
    }
}
