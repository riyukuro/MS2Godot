using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The banner of a mass event, drawn from <see cref="NativeMassiveEvent"/> with the clips of the player's own movie file: its words
/// are written once, then only its layers move and fade. A result's clip is made the first time it plays.</summary>
public sealed partial class MassiveEventCanvas : NativeWindowCanvas
{
    public const string Movie = "uimassiveevent";
    static readonly StringName NodeName = "MassiveEvent";
    const string Band = "massive_dialog_popup/m_panel", Counter = "massive_dialog_popup/m_counter", Line = "massive_label_desc", Clip = "massive_movie_";
    const string Said = "resultLabel/textField", Before = "countLabel/textField", Seconds = "time";
    /// <summary>The screen the movie was drawn for; its band is as wide.</summary>
    const float Wide = 1920;
    /// <summary>The room of a line; how far down the first of three begins, one of fewer for each that is not there, and from one to the next.</summary>
    const float LineWide = 646, LinesTop = 38, LineLess = 15, LineHigh = 34;
    /// <summary>Beside a count the words begin here, from the middle; without one they stand in it, and so much lower.</summary>
    const float CountLeft = -404, NoticeDown = 26;
    const int Lines = 3;
    /// <summary>The frames from one line to the next, and in which one comes up and settles.</summary>
    const int LineApart = 9, LineComes = 9, LineSettles = 6;
    /// <summary>The row of rounds: its lower edge above the screen's.</summary>
    const float RoundsUp = 242, RoundsHigh = 65;

    static readonly RoundRow Rounds = new("massive_common_num", "massive_common_panel", RoundsHigh, 18, 19);
    static readonly NoticeFilm.Rules Results = new() { Cuts = true }, Counts = new() { Holes = [Seconds] };

    sealed class Sheet { public DrawLayer Under; public NoticeFilm Film; public NoticeFilm.Words Said; }

    readonly NativeMassiveEvent part;
    readonly Dictionary<string, Sheet> sheets = new();
    readonly List<DrawLayer> lines = new();
    readonly Action<NoticeFilm.Words, Color?> write;
    DrawLayer bandUnder, linesUnder, countUnder, rounds;
    NoticeFilm band, count;
    CountDigit digit;
    Sheet up;
    int shown;          // the lines that are written

    public MassiveEventCanvas(NativeMassiveEvent part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        write = (w, _) => DrawText(w.Layer, w.Field, w.Text, Vector2.Zero);
        Name = NodeName;
    }

    /// <summary>All the pictures of the banner.</summary>
    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Band);
        NoticeFilm.Ask(pics, Counter, Counts);
        foreach (string result in NativeMassiveEvent.Results) if (result != null) NoticeFilm.Ask(pics, Clip + result, Results);
        pics.Get(Line);
        Rounds.Ask(pics);
        CountDigit.Ask(pics);
    }

    protected override void Make()
    {
        band = new NoticeFilm(this, pics, bandUnder = NewLayer(), Band);
        linesUnder = NewLayer();
        count = new NoticeFilm(this, pics, countUnder = NewLayer(), Counter, Counts);
        if (count.Hole(Seconds) is { } hole) digit = new CountDigit(this, pics, hole);
        rounds = NewLayer();
    }

    float Top => (float)(part.Screen.H * NativeMassiveEvent.Down);

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (anew) Place();
        Show(bandUnder, part.Frame >= 0);
        if (part.Frame >= 0) band.Show(part.Frame);
        ShowResult(anew);
        ShowLines(anew);
        Show(countUnder, part.CountFrame >= 0);
        if (part.CountFrame >= 0)
        {
            if (anew) { count.Renew(); count.Text(Before)?.Say(part.Label); }
            count.Show(part.CountFrame);
            digit?.Show(part.Digit, part.DigitAge);
            count.Write(write);
        }
        part.Drawn();
    }

    static void Show(DrawLayer l, bool shows) => RenderingServer.CanvasItemSetVisible(l.Id, shows);

    /// <summary>The band goes from edge to edge of the screen, the others stand in its middle.</summary>
    void Place()
    {
        float larger = (float)part.Larger, across = (float)part.Screen.W / Wide / larger;
        RenderingServer.CanvasItemSetTransform(bandUnder.Id, new Transform2D(across, 0, 0, 1, -Wide / 2 * across, Top));
        RenderingServer.CanvasItemSetTransform(countUnder.Id, new Transform2D(0, new Vector2(-Wide / 2, Top)));
        rounds.Clear();
        if (part.RoundCount == 0) return;
        var row = part.Rounds;
        // the whole is larger around the banner's place: the row stays on its own
        float edge = (float)part.Screen.H - RoundsUp + row.Lower;
        Rounds.Draw(rounds, pics, new Vector2(-RoundRow.WidthOf(part.RoundCount) / 2, Top + (edge - Top) / larger - RoundsHigh), row.First, row.Last, row.Now);
    }

    void ShowResult(bool anew)
    {
        Sheet sheet = null;
        if (part.Result is { } result && !sheets.TryGetValue(result, out sheet))
        {
            sheet = sheets[result] = new Sheet { Under = NewLayer() };
            sheet.Film = new NoticeFilm(this, pics, sheet.Under, Clip + result, Results);
            sheet.Said = sheet.Film.Text(Said);
            anew = true;
        }
        if (sheet != up)
        {
            if (up != null) Show(up.Under, false);
            if ((up = sheet) != null) Show(up.Under, true);
        }
        if (sheet == null) return;
        if (anew)
        {
            RenderingServer.CanvasItemSetTransform(sheet.Under.Id, new Transform2D(0, new Vector2(-Wide / 2, Top)));
            sheet.Film.Renew();
        }
        sheet.Said?.Say(part.Text);
        sheet.Film.Show(part.ResultFrame, part.ResultAge, part.ResultGoes);
        sheet.Film.Write(write);
    }

    void ShowLines(bool anew)
    {
        Show(linesUnder, part.LinesAge >= 0);
        if (part.LinesAge < 0) { shown = 0; return; }
        if (anew || shown == 0) WriteLines();
        for (int i = 0; i < shown; i++)
        {
            int age = part.LinesAge - LineApart * i;
            Show(lines[i], age >= 0 && part.LinesAge > 0);
            if (age < 0) continue;
            if (i > 0 && age + LineApart < LineComes + LineSettles) age++;     // a step ahead while the line before it still moves
            float down = age < LineComes ? 25 - 30f * age / LineComes : Math.Min(0, -5 + 5f * (age - LineComes) / LineSettles);
            RenderingServer.CanvasItemSetTransform(lines[i].Id, new Transform2D(0, new Vector2(0, LineHigh * i + down)));
        }
    }

    /// <summary>The words in lines the movie has the width for, the widest in the middle. The movie loses what is more than three lines: here
    /// all of them are smaller then.</summary>
    void WriteLines()
    {
        var field = pics.Get(Line).Texts[0];
        float size = 1;
        var all = Broken(field, LineWide);
        for (; all.Count * size > Lines && size > .4f; all = Broken(field, LineWide / size)) size -= .05f;
        shown = all.Count;
        while (lines.Count < shown) lines.Add(NewLayer(linesUnder));
        float wide = 0;
        foreach (string line in all) wide = Math.Max(wide, WidthOf(field, line));
        for (int i = 0; i < lines.Count; i++)
        {
            lines[i].Clear();
            if (i < shown) DrawText(lines[i], field, all[i], Vector2.Zero, whole: true);
            else Show(lines[i], false);
        }
        float top = Top + LinesTop + (part.Counts ? 0 : NoticeDown) + LineLess * Math.Max(0, Lines - shown);
        RenderingServer.CanvasItemSetTransform(linesUnder.Id, new Transform2D(size, 0, 0, size, part.Counts ? CountLeft : -wide / 2 * size, top));
    }

    /// <summary>The movie's own measure, unless the text size option makes the letters larger. The space a line was broken at counts.</summary>
    float WidthOf(PictureText field, string line) => LargeText ? TextWidth(field, line) : (float)MovieWidth(field, line);

    List<string> Broken(PictureText field, float wide)
    {
        var all = new List<string>();
        foreach (string part in this.part.Text.Split('\n'))
        {
            string line = "";
            int at = 0;
            foreach (string word in WordWrapRules.Unbreakable(part))
            {
                int from = part.IndexOf(word, at, StringComparison.Ordinal);
                string longer = line + part[at..from] + word;
                if (line.Length > 0 && WidthOf(field, longer) > wide) { all.Add(line + part[at..from]); longer = word; }
                (line, at) = (longer, from + word.Length);
            }
            all.Add(line);
        }
        return all;
    }
}
