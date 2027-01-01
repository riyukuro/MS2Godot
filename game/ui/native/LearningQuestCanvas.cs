using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The learning quests drawn natively: the picture of <see cref="LearningQuestWindow"/>.</summary>
public sealed partial class LearningQuestCanvas : PlacedCanvas
{
    public const string Movie = "uilearningquestdialog";
    const string Dialog = "UILearningQuestDialog", Name_ = "m_name", Ok = "UILearningQuestDialog_ok", Shut = "UILearningQuestDialog_close",
        Chapter = "UILearningQuestDialog_renderer_category", Quest = "UILearningQuestDialog_renderer_contents", New = "export_icon_new", Exp = "exp", Meso = "meso";
    /// <summary>The window's ground is below this depth.</summary>
    const int Words = 19;
    /// <summary>The exp and the mesos stand this much higher when no item is over them.</summary>
    const double Up = 60;
    static readonly StringName NodeName = "LearningQuestCanvas";
    static readonly Func<string, string, bool> words = static (n, _) => n is null or TextField;

    readonly LearningQuestWindow win;
    readonly LearningQuestView view;
    readonly WindowFilm film;

    public LearningQuestCanvas(LearningQuestWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        film = new WindowFilm(this, assets.Packs);
        Name = NodeName;
    }

    static string Reward(NativePictures p) => p.ClassOf(Dialog, "m_rewardAccept") ?? "";
    static NativePicture GroundOf(NativePictures p) => p.Part(Dialog, "ground", static (n, _) => n is null or "m_video", 0, Transform2D.Identity, to: Words - 1);
    static NativePicture RewardOf(NativePictures p) => p.Part(Reward(p), "ground", static (n, _) => n is "m_createGuildText1" or TextField, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, WoodBar, LearningQuestWindow.BarWide, LearningQuestWindow.BarTrack);
        AskSlots(p);
        AskSlotLight(p, LearningQuestWindow.ItemSize);
        GroundOf(p); Only(p, Dialog, TextField); Only(p, Dialog, Name_);
        Rests(p, Ok); Rests(p, Shut); Rests(p, Chapter, f => p.Part(Chapter, "face", words, f, Transform2D.Identity)); Rests(p, Quest);
        p.Get(New);
        RewardOf(p); Only(p, Reward(p), Exp); Only(p, Reward(p), Meso);
        p.AskImage("export_common_icon_meso");      // in s_learning_quest_meso, in every language
    }

    protected override bool HasLight => false;

    /// <summary>The movie that plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, GroundOf(pics), Vector2.Zero);
        DrawText(back, Named(Only(pics, Dialog, TextField), TextField), assets.Str("$s_learningquest_title"), Vector2.Zero);
        var name = Named(Only(pics, Dialog, Name_), Name_);
        DrawTextWithin(front, name, view.Title, Vector2.Zero, name.Rect.Size.X - 4);
        DrawRewards(back, front, LearningQuestWindow.AcceptX, "$s_learningquest_reward_accept", view.Accept, "", "");
        DrawRewards(back, front, LearningQuestWindow.CompleteX, "$s_learningquest_reward_complete", view.Complete, view.Exp, view.Meso);
        film.Show(Over, Box(LearningQuestWindow.FilmX, LearningQuestWindow.FilmY, LearningQuestWindow.FilmWidth, LearningQuestWindow.FilmHeight), view.Video);
    }

    void DrawRewards(DrawLayer back, DrawLayer front, double x, string title, IReadOnlyList<ItemInfoSlot> items, string exp, string meso)
    {
        var at = At(x, LearningQuestWindow.RewardY);
        var ground = RewardOf(pics);
        DrawPicture(back, ground, at);
        var head = Named(ground, TextField);
        DrawTextWithin(back, head, assets.Str(title), at, head.Rect.Size.X - 4);
        for (int i = 0; i < Math.Min(LearningQuestWindow.Slots, items.Count); i++)
            GroundSlot(at + At(LearningQuestWindow.ItemX + i * LearningQuestWindow.ItemStep, LearningQuestWindow.ItemY), LearningQuestWindow.ItemSize, view, items[i]);
        var low = at - At(0, (items.Count == 0 ? Up : 0) - 2);
        if (exp.Length > 0) DrawRich(front, Named(Only(pics, Reward(pics), Exp), Exp), exp, low);
        // alone the mesos stand where the exp would
        if (meso.Length > 0) DrawRich(front, Named(Only(pics, Reward(pics), Meso), Meso), meso, low + At(0, exp.Length > 0 ? 2 : -28));
    }

    protected override Face? FaceOf(in Place p) => (LearningSpot)p.Part switch
    {
        LearningSpot.Close => new(Shut),
        LearningSpot.Accept or LearningSpot.Complete => SlotFace(p),
        LearningSpot.Start => new(Ok, "$s_learningquest_ok"),
        LearningSpot.Row => new(view.Rows[p.Index].Quest < 0 ? Chapter : Quest, view.LabelOf(p.Index)) { Part = view.Rows[p.Index].Quest < 0 ? words : null, Selected = p.Index == view.Row },
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (view.Rows[index].Quest < 0 && view.ChapterOf(index).IsNew) DrawPicture(v.Over, pics.Get(New), pics.PlaceOf(Chapter, "m_new") ?? At(217.85, 5));
    }
}
