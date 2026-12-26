using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The scene of the item merge window: the forge, the item's mould on its chain, the moulds of what the merge takes, and the new mould that
/// comes down, opens and shows the item with its value. The clips are the movie's own, stepped by <see cref="MergeWindowState"/>; what
/// moves without end in them (the arrow of an empty mould, the breathing notice) is played by the renderer.
/// </summary>
sealed class MergeFilm(NativeWindowCanvas canvas, NativePictures pics, Func<string, string> words, Func<string, Texture2D> image, MergeWindowState win, bool whole = true) : IUpgradeFilm
{
    public const string Dialog = "UIItemMergeOptionDialog", ValueButton = Dialog + "_btn_itemoption";
    const string Forge = Dialog + "/m_movie", Preview = Dialog + "/m_optionPreview", New = Dialog + "/m_mold", NewLight = New + "/m_eff1", NewIcon = New + "/iconLayer",
        Result = New + "/fusionResult", Choice = New + "/fusionOptionSelect", Needs = Dialog + "/m_ingredient", NeedsBody = Needs + "/instance", Need = NeedsBody + "/ingredient0",
        Holder = Dialog + "/m_mergeSlot", MouldClip = Holder + "/mold", Arrow = MouldClip + "/@4,0", Notice = Dialog + "/m_notify";
    const string IconLayer = "iconLayer", OptionName = "option";
    /// <summary>The frames of the new item's picture before and after it has grown.</summary>
    const int SmallIcon = 9, GrownIcon = 10;
    const int LineOnTop = 5;
    /// <summary>The square an item's picture fills in the slots, which the clips scale.</summary>
    static readonly Rect2 IconBox = new(0, 0, 60, 60);
    /// <summary>The scene: its clips are far larger than what is seen of them.</summary>
    static readonly Rect2 Hole = new((float)MergeWindow.Scene.X, (float)MergeWindow.Scene.Y, (float)MergeWindow.Scene.Width, (float)MergeWindow.Scene.Height);

    /// <summary>A mould: its picture, its glow, the arrow of an empty one, and the item in it.</summary>
    sealed class Mould
    {
        public readonly List<LayerTrack> Parts = new();
        public DrawLayer Root, Icon, Name;
        public void Show(int frame) { foreach (var p in Parts) p.Show(frame); }
    }

    readonly List<LayerTrack> forge = new(), preview = new(), needs = new(), holder = new(), made = new(), light = new(), result = new(), choice = new(), grown = new();
    /// <summary>The flames and sparks, which have frames of their own: drawn anew with each frame of the clip they are in.</summary>
    readonly List<(DrawLayer Layer, NativeSweep.Part Part)> flames = new(), sparks = new();
    readonly Mould[] moulds = new Mould[1 + MergeWindowState.MostNeeds];
    readonly List<(DrawLayer Layer, PictureText Field, int Line)> lines = new();
    readonly List<(DrawLayer Layer, PictureText Field)> names = new();
    DrawLayer newIcon, notice, resultLayer, choiceLayer;
    PictureText noticeField;
    NativeSweep noticeClip;
    string noticeShown;
    int flameShown = -1, sparkShown = -1;
    /// <summary>The first line beside the two values says what to do, the second what happens else.</summary>
    int hints;

    /// <summary>The clip that carries the values which can come of it, and the two to choose from: their owner draws in them.</summary>
    public DrawLayer Values { get; private set; }
    public readonly DrawLayer[] Choices = new DrawLayer[2];
    /// <summary>The items lie in the film's own layers.</summary>
    public DrawLayer Slot(int index) => null;

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    // ---- pictures

    static bool HasChoice(NativePictures p) => p.Tracks(New).Parts.Exists(static c => c.Name == "fusionOptionSelect");
    static bool OwnFrames(NativeSweep.Part p) => p.Name == null && p.Pictures.Length > 1;

    /// <summary>Names every picture of the scene, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p)
    {
        foreach (string s in new[] { Dialog, Forge, Preview, New, NewLight, NewIcon, Result, Needs, NeedsBody, Need, Holder, MouldClip, Notice }) p.Tracks(s);
        foreach (string s in new[] { Forge, New, Arrow }) p.Sweep(s);
        foreach (string s in new[] { Forge + "/videoLayer", NewLight + "/eff3", Need, Notice }) p.Get(s);
        AskNamed(p, Result);
        if (!HasChoice(p)) return;
        p.Tracks(Choice);
        AskNamed(p, Choice);
    }

    static void AskNamed(NativePictures p, string clip)
    {
        foreach (var c in p.Tracks(clip).Parts) if (c.Name != null) p.Get(clip + "/" + c.Name);
    }

    // ---- layers

    public void Make(DrawLayer inside, Vector2 at)
    {
        var root = canvas.NewLayer(false, inside);
        Put(root, at);
        RenderingServer.CanvasItemSetCustomRect(root.Id, true, Hole);
        RenderingServer.CanvasItemSetClip(root.Id, true);
        foreach (var part in pics.Tracks(Dialog).Parts.OrderBy(static p => p.Depth))
        {
            if (part.Name is not ("m_movie" or "m_optionPreview" or "m_mold" or "m_ingredient" or "m_mergeSlot" or "m_notify")) continue;
            if (!whole && part.Name is "m_optionPreview" or "m_notify") continue;
            var l = canvas.NewLayer(root);
            RenderingServer.CanvasItemSetTransform(l.Id, part.Frames[0].Xf);
            switch (part.Name)
            {
                case "m_movie": MakeClip(forge, Forge, l, (p, own) => NativeWindowCanvas.DrawPicture(own, pics.Get(Forge + "/" + p.Name), Vector2.Zero), flames); break;
                case "m_optionPreview": MakeClip(preview, Preview, l, (_, own) => Values = own); break;
                case "m_mold": MakeNew(l); break;
                case "m_ingredient": MakeClip(needs, Needs, l, (_, own) => MakeNeeds(own)); break;
                case "m_mergeSlot": MakeClip(holder, Holder, l, (_, own) => MakeMould(moulds[0] = new() { Root = own })); break;
                case "m_notify": MakeNotice(l); break;
            }
        }
    }

    /// <summary>A layer for each child of a clip, in the clip's order; <paramref name="own"/> fills those with a name. Children with frames
    /// of their own go to <paramref name="running"/>.</summary>
    void MakeClip(List<LayerTrack> tracks, string symbol, DrawLayer inside, Action<NativeSweep.Part, DrawLayer> own, List<(DrawLayer, NativeSweep.Part)> running = null)
    {
        foreach (var part in pics.Tracks(symbol).Parts.OrderBy(static p => p.Depth))
        {
            var l = canvas.NewLayer(inside, part.Add);
            if (part.Pictures == null && part.Name == null)
            {
                if (running != null && pics.Sweep(symbol).Parts.Find(p => p.Depth == part.Depth && p.First == part.First && OwnFrames(p)) is { } frames) running.Add((l, frames));
                else if (running == null) { tracks.Add(new LayerTrack(l, part)); own(part, l); }
                continue;
            }
            tracks.Add(new LayerTrack(l, part));
            if (part.Pictures != null) NativeWindowCanvas.DrawPicture(l, part.Pictures[0], Vector2.Zero, part.Add && part.Pictures[0].HasAdd);
            if (part.Pictures == null || part.Pictures[0].Texts.Count > 0) own(part, l);
        }
    }

    void MakeMould(Mould m)
    {
        MakeClip(m.Parts, MouldClip, m.Root, (p, l) =>
        {
            if (p.Name == IconLayer) { m.Icon = l; return; }
            var arrow = pics.Sweep(Arrow);
            arrow.Draw(canvas.NewLayer(l), add: false);
            arrow.Draw(canvas.NewLayer(l, true), add: true);
        });
    }

    void MakeNeeds(DrawLayer inside)
    {
        int made = 0;
        foreach (var part in pics.Tracks(NeedsBody).Parts.OrderBy(static p => p.Depth))
        {
            var l = canvas.NewLayer(inside);
            if (part.Name == null)
            {
                // a data set without the text shows its name in the movie
                if (part.Pictures?[0].Texts is { Count: > 0 } heading && words(heading[0].Initial) is { } text && text != heading[0].Initial)
                {
                    RenderingServer.CanvasItemSetTransform(l.Id, part.Frames[0].Xf);
                    canvas.DrawTextWithin(l, heading[0], text, Vector2.Zero, heading[0].Rect.Size.X - 4);
                }
                continue;
            }
            if (made >= MergeWindowState.MostNeeds) continue;
            var m = moulds[++made] = new() { Root = l };
            var clip = pics.Tracks(Need).Parts.Find(static p => p.Name == "mold");
            var mould = canvas.NewLayer(l);
            if (clip != null) RenderingServer.CanvasItemSetTransform(mould.Id, clip.Frames[0].Xf);
            m.Name = canvas.NewLayer(l);
            MakeMould(new() { Root = mould }, m);
        }
    }

    /// <summary>A mould inside a holder with a name under it.</summary>
    void MakeMould(Mould inner, Mould outer)
    {
        MakeMould(inner);
        outer.Parts.AddRange(inner.Parts);
        outer.Icon = inner.Icon;
    }

    void MakeNew(DrawLayer inside)
    {
        MakeClip(made, New, inside, (p, l) =>
        {
            switch (p.Name)
            {
                case "m_eff1": MakeClip(light, NewLight, l, (c, own) => NativeWindowCanvas.DrawPicture(own, pics.Get(NewLight + "/" + c.Name), Vector2.Zero)); break;
                case IconLayer: MakeClip(grown, NewIcon, l, (_, own) => newIcon = own); break;
                case "fusionResult": MakeClip(result, Result, resultLayer = canvas.NewLayer(l), (c, own) => MakeWords(Result, c, own)); break;
                case "fusionOptionSelect": MakeClip(choice, Choice, choiceLayer = canvas.NewLayer(l), (c, own) => MakeWords(Choice, c, own)); break;
            }
        }, sparks);
    }

    void MakeWords(string clip, NativeSweep.Part part, DrawLayer l)
    {
        if (part.Name == null)
        {
            var t = part.Pictures[0].Texts[0];
            canvas.DrawRich(l, t, Ms2.Formats.World.ReservedWords.StripTags(words(hints++ == 0 ? MergeWindowState.ChooseText : MergeWindowState.UnchosenText)), Vector2.Zero, shrinks: true);
            return;
        }
        if (part.Name is "oldOption" or "newOption") { Choices[part.Name == "newOption" ? 1 : 0] = l; return; }
        var pic = pics.Get(clip + "/" + part.Name);
        if (pic.Texts.Count == 0) { pics.Fail("no text in " + part.Name); return; }
        if (!part.Name.StartsWith(OptionName, StringComparison.Ordinal)) { names.Add((l, pic.Texts[0])); return; }
        int line = part.Name.Length > OptionName.Length ? part.Name[^1] - '1' : 0;
        if ((uint)line < LineOnTop) lines.Add((l, pic.Texts[0], line));
    }

    void MakeNotice(DrawLayer l)
    {
        notice = canvas.NewLayer(l);
        noticeClip = pics.Tracks(Notice);
        if (pics.Get(Notice).Texts is { Count: > 0 } said) noticeField = said[0];
        else pics.Fail("no notice");
    }

    // ---- what is in the clips

    public void DrawResult()
    {
        DrawMoulds();
        DrawOutcome();
        DrawNotice();
    }

    void DrawIcon(DrawLayer l, string path)
    {
        l.Clear();
        if (string.IsNullOrEmpty(path) || image(path) is not { } icon) return;
        l.Pages.Add(icon);
        RenderingServer.CanvasItemAddTextureRect(l.Id, IconBox, icon.GetRid());
    }

    /// <summary>The items in the moulds; one or two of what the merge takes stand in the middle.</summary>
    public void DrawMoulds()
    {
        DrawIcon(moulds[0].Icon, win.ShownIcon);
        int count = win.ShownNeeds.Count, held = Math.Max(1, count);
        var first = pics.PlaceOf(NeedsBody, "ingredient0") ?? Vector2.Zero;
        var field = pics.Get(Need).Texts;
        for (int i = 0; i < MergeWindowState.MostNeeds && moulds[1 + i] is { } m; i++)
        {
            RenderingServer.CanvasItemSetVisible(m.Root.Id, i < held);
            Put(m.Root, first + At(MergeWindow.NeedPlace(i, held).X - MergeWindow.NeedPlace(0, MergeWindowState.MostNeeds).X, 0));
            m.Name.Clear();
            DrawIcon(m.Icon, i < count ? win.ShownNeeds[i].Icon : null);
            if (i < count && field.Count > 0) canvas.DrawRich(m.Name, field[0], win.ShownNeeds[i].Count, Vector2.Zero, shrinks: true);
        }
    }

    /// <summary>What came of it. The two values are the owner's to draw.</summary>
    public void DrawOutcome()
    {
        foreach (var n in names) n.Layer.Clear();
        foreach (var (l, _, _) in lines) l.Clear();
        if (win.Outcome is not { } o) return;
        DrawIcon(newIcon, o.Icon);
        foreach (var (l, field) in names) canvas.DrawRich(l, field, o.Name, Vector2.Zero, shrinks: true);
        foreach (var (l, field, line) in lines)
        {
            if (!whole || line >= o.Lines.Count) continue;
            NativeWindowCanvas.DrawPicture(l, pics.Get(Result + "/" + OptionName + (lines.Count > 1 ? (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "")), Vector2.Zero);
            canvas.DrawRich(l, field, o.Lines[line], Vector2.Zero, shrinks: true);
        }
        if (resultLayer != null) RenderingServer.CanvasItemSetVisible(resultLayer.Id, !Two);
        if (choiceLayer != null) RenderingServer.CanvasItemSetVisible(choiceLayer.Id, Two);
    }

    /// <summary>What to do next. Drawn only when it is another text: the renderer plays its breathing.</summary>
    public void DrawNotice()
    {
        if (notice == null || noticeField == null || noticeShown == win.Notice) return;
        noticeShown = win.Notice;
        notice.Clear();
        if (noticeShown != null) canvas.DrawPulsing(notice, noticeField, words(noticeShown), noticeClip);
    }

    // ---- frames

    public void Step()
    {
        Show(forge, win.FireFrame);
        Run(flames, win.FireFrame, ref flameShown);
        Show(preview, win.PreviewFrame);
        Show(needs, win.NeedsFrame);
        if (win.NeedsFrame >= 0) for (int i = 1; i < moulds.Length; i++) moulds[i]?.Show(win.NeedMouldFrame);
        Show(holder, win.SlotFrame);
        if (win.SlotFrame >= 0) moulds[0].Show(win.MouldFrame);
        int at = win.NewFrame;
        Show(made, at);
        Run(sparks, at, ref sparkShown);
        if (at < 0) return;
        Show(light, win.EffectFrame);
        Show(grown, win.Grown ? GrownIcon : SmallIcon);
        Show(Two ? choice : result, win.OutcomeFrame);
    }

    /// <summary>The two values stand under the item. A layout that has them elsewhere shows its name there.</summary>
    bool Two => whole && win.Outcome is { Choice: true };

    static void Show(List<LayerTrack> clip, int frame) { foreach (var t in clip) t.Show(frame); }

    static void Run(List<(DrawLayer Layer, NativeSweep.Part Part)> parts, int frame, ref int shown)
    {
        if (frame == shown) return;
        shown = frame;
        foreach (var (l, p) in parts)
        {
            if (l.Pages.Count > 0) l.Clear();
            if (frame >= p.First && frame < p.Frames.Length) NativeSweep.DrawPart(l, p, frame, p.At(frame));
        }
    }
}
