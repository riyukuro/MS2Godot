using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The result of a guild battle, drawn natively: the picture of <see cref="PvpGuildResultWindow"/>. The two marks part from the middle,
/// then the names, the signs, the scores and the foot come in, as the file has it.</summary>
public sealed partial class PvpGuildResultCanvas : PvpListCanvas
{
    public const string Movie = "uipvpguildteamresultdialog";
    const string Dialog = "pvp_guild_team_result_dialog", Sign = "battle_result", TextField = "m_msg", RewardChild = "m_reward", RewardField = "m_rewardText";
    const double MarkIn = 23, MarkSize = 150, IconX = 284, IconY = 9, IconSize = 60;
    static readonly string[] sides = ["m_left", "m_right"], results = ["win", "lose", "draw"];
    /// <summary>The colour the file gives the left guild's texts; the movie sets it by who won.</summary>
    static readonly Color Won = new(0xffd200ff);
    static readonly StringName NodeName = "PvpGuildResultCanvas";

    readonly PvpGuildResultWindow window;
    readonly PvpGuildResultView view;
    readonly Dictionary<string, LayerTrack> tracks = new();
    LayerTrack colon;
    int frame, last;
    double clock;

    public PvpGuildResultCanvas(PvpGuildResultWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        window = host.Window;
        view = window.View;
        Name = NodeName;
    }

    static NativePicture LabelOf(NativePictures p, string path, string label) => Array.IndexOf(results, label) < 0 ? null : p.Get(path, p.FrameOf(path, label));
    static string MarkPath(int side) => Dialog + "/" + sides[side] + "GuildMark";
    static NativePicture RewardOf(NativePictures p, bool item) => p.Get(Dialog + "/" + RewardChild, p.FrameOf(Dialog + "/" + RewardChild, item ? "item" : "text"));

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); p.Tracks(Dialog); Only(p, Dialog, TextField);
        foreach (string label in results) { LabelOf(p, Sign, label); LabelOf(p, MarkPath(0), label); }
        RewardOf(p, true); RewardOf(p, false);
        Rests(p, Leave);
    }

    protected override void Make()
    {
        base.Make();
        var all = pics.Tracks(Dialog);
        last = all.Frames - 1;
        foreach (var part in all.Parts)
        {
            if (part.Name is TextField or "m_closeButton" || part.Name == null && part.First == 0) continue;      // what stands still from the start
            var track = new LayerTrack(NewLayer(), part);
            if (part.Name != null) tracks[part.Name] = track;
            else { colon = track; One(track.Layer, Named(part.Pictures[0], TextField), ":", Vector2.Zero); }
        }
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        One(back, Dialog, TextField, view.Title, Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (PvpGuildResultSpot)p.Part == PvpGuildResultSpot.Leave ? new(Leave, PvpGuildResultView.CloseKey) { Most = LeaveLetters } : null;

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) != 0)
        {
            for (int i = 0; i < 2; i++)
            {
                var side = i == 0 ? view.Left : view.Right;
                string at = Dialog + "/" + sides[i];
                Text(at, sides[i], "GuildName", side.Name, side.Won);
                Text(at, sides[i], "GuildScore", side.Score.ToString(CultureInfo.InvariantCulture), side.Won);
                var l = Clean(sides[i] + "Result");
                if (LabelOf(pics, Sign, side.Result) is { } sign) DrawPicture(l, sign, Vector2.Zero);
                l = Clean(sides[i] + "GuildMark");
                if (LabelOf(pics, MarkPath(0), side.Result) is { } ground) DrawPicture(l, ground, Vector2.Zero);
                DrawImage(l, i == 0 ? view.LeftMark : view.RightMark, At(MarkIn, MarkIn), MarkSize, MarkSize);
                l = Clean(sides[i] + "GuildRating");
                var fields = pics.Get(at + "GuildRating").Texts;
                One(l, fields[0], side.Rating.Length > 0 ? Words(PvpGuildResultView.RatingKey) : "", Vector2.Zero);
                DrawRich(l, fields[1], side.Rating, Vector2.Zero, shrinks: true);
            }
            var foot = Clean(RewardChild);
            if (view.Reward.Length == 0) { ShowFrames(); return; }
            var look = RewardOf(pics, view.HasItem);
            DrawPicture(foot, look, Vector2.Zero);
            if (view.HasItem) DrawImage(foot, view.RewardIcon, At(IconX, IconY), IconSize, IconSize);
            One(foot, Named(look, RewardField), view.Reward, Vector2.Zero);
        }
        ShowFrames();

        DrawLayer Clean(string name) { var l = tracks[name].Layer; l.Clear(); return l; }
        void Text(string at, string side, string name, string text, bool won) => One(Clean(side + name), at + name, TextField, text, Vector2.Zero, color: won ? Won : Colors.White);
    }

    void ShowFrames()
    {
        foreach (var track in tracks.Values) track.Show(frame);
        colon?.Show(frame);
    }

    bool Playing => frame < last;
    protected override bool Moves => Playing || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (!Playing) return;
        int was = frame;
        clock += delta * pics.Rate;
        frame = Math.Min(last, (int)clock);
        if (was != frame) ShowFrames();
    }

    protected override void DrawRow(int list, int index, RowView v) { }
}
