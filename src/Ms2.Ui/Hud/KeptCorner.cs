namespace Ms2.Ui.Hud;

/// <summary>
/// Where the player moved a part of the main display that the client places by its CAlignmentInfo (the quest tracker, the minimap):
/// the corner of the stage and how far from it, kept in the part's settings file. The client goes by the part's height of the moment,
/// and one that is moved low stands elsewhere when it has other lines; ours goes by its width and its top.
/// </summary>
sealed class KeptCorner(int align, float x, float y)
{
    /// <summary>Marks a lower corner's offset as ours: the client's own files measure it from the part's bottom.</summary>
    const string From = "offsetFrom", Top = "top";

    readonly AlignmentInfo info = new(align, x, y);

    /// <summary>The player moved the part: it does not stand where it stands by itself.</summary>
    public bool Moved => !info.AtDefault;

    /// <summary>Where <see cref="Place"/> put the part last: one that still stands there was not moved, also when a small stage held it off
    /// its place.</summary>
    (int X, int Y)? stood;

    public void Reset()
    {
        info.Reset();
        stood = null;
    }

    /// <summary>In whole steps: a place read back from the file is off by a hair, and the corner rounds up.</summary>
    public void Take(UiHost host, (float X, float Y) at, double width)
    {
        var now = ((int)MathF.Round(at.X), (int)MathF.Round(at.Y));
        if (stood == now) return;
        info.Classify(now.Item1, now.Item2, (float)width, 0, (float)host.Player.StageW, (float)host.Player.StageH);
        stood = now;
    }

    /// <summary>The corner the file has. A file without one, as all before it was kept, has the part's place, and with it the size of the
    /// stage it was on: the corner follows from the two. A part that was never moved, and the place of a map over the whole screen, say
    /// nothing.</summary>
    public void Load(DialogSettings s, UiHost host, double width)
    {
        Reset();
        if (info.Load(s) && (info.Align is not (7 or 8) || s.GetAttrText(From) == Top)) return;
        info.Reset();
        const string place = "transform";
        int moved = -1;
        bool large = false;
        float px = 0, py = 0, rateX = -1, rateY = -1;
        s.Get(place, "editAlign", ref moved);
        s.Get(place, "fullmap", ref large);
        s.Get(place, "x", ref px);
        s.Get(place, "y", ref py);
        s.Get(place, "rateX", ref rateX);
        s.Get(place, "rateY", ref rateY);
        // our own minimap wrote neither the mark nor the rates; at the stage's top it stood where it stands by itself
        if (large || moved == 0 || moved < 0 && py == 0 || rateX > 1 || rateY > 1) return;
        info.Classify(MathF.Round(px), MathF.Round(py), (float)width, 0,
            Stage(px, rateX, host.Player.StageW, host.ClientStageW), Stage(py, rateY, host.Player.StageH, host.ClientStageH));
    }

    /// <summary>The stage a place was saved on; the rate is of the client's size, which the stage goes a little beyond.</summary>
    static float Stage(float at, float rate, double now, double client) => at > 0 && rate > 0 ? MathF.Round((float)(at / rate + now - client)) : (float)now;

    public void Save(DialogSettings s)
    {
        info.Save(s);
        s?.SetAttr(From, Top);
    }

    /// <summary>Puts the part there; a stage that became smaller still shows it.</summary>
    public (int X, int Y) Place(UiHost host, double width, double height)
    {
        double w = host.Player.StageW, h = host.Player.StageH;
        double px = (info.Align is 6 or 8 ? (int)w - (int)width : 0) + (int)info.X, py = (info.Align is 7 or 8 ? (int)h : 0) + (int)info.Y;
        var at = ((int)Math.Clamp(px, 0, Math.Max(0, w - width)), (int)Math.Clamp(py, 0, Math.Max(0, h - DockPolicy.Below(host.Model) - height)));
        stood = at;
        return at;
    }
}
