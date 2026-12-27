using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The abilities drawn natively: the picture of <see cref="CharacterAbilityWindow"/>.</summary>
public sealed partial class CharacterAbilityCanvas : PlacedCanvas
{
    public const string Movie = "uicharacterabilitydialog";
    const string Dialog = "UICharacterAbilityDialog", Row = "UICharacterAbilityDialog_Category", Kind = "UICharacterAbilityDialog_CategoryIcon", AbilityFace = "UICharacterAbilityDialog_Ability",
        Slot = "UICharacterAbilityDialog_Slot", Learn = "UICharacterAbilityDialog_AbilityAddButton", Info = "export_btn_info", Reset = "export_btn_type_d_b", Wait = "export_btn_type_d";
    /// <summary>The frames of an ability, and how the kinds' follow each other: one that shines and one at rest for each.</summary>
    const int Fresh = 0, Learned = 20, Locked = 30, KindRest = 10, KindStep = 20;
    /// <summary>Where the line behind a row's abilities begins, and how wide it is.</summary>
    const double LineX = -387.9, LineWide = 350;
    const double ResetWide = 70, WaitWide = 52;
    static readonly StringName NodeName = "CharacterAbilityCanvas";

    readonly CharacterAbilityView view;
    DrawLayer light;
    /// <summary>The kinds whose signs shine, a bit for each, and those <see cref="light"/> has.</summary>
    int open, shone;

    public CharacterAbilityCanvas(CharacterAbilityWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static readonly Func<string, string, bool> bare = static (n, _) => n == null;
    static NativePicture GroundOf(NativePictures p) => p.Part(AbilityFace, "ground", bare, Fresh, Transform2D.Identity, to: 1);
    static NativePicture CheckOf(NativePictures p) => p.Part(AbilityFace, "check", bare, Learned, Transform2D.Identity, from: 2);
    static NativePicture LevelOf(NativePictures p) => p.Part(AbilityFace, "level", static (n, _) => n == "m_requireLevel", Locked, Transform2D.Identity);

    /// <summary>The line behind the abilities of a kind ends behind the last of them.</summary>
    static NativePicture LineOf(NativePictures p, int abilities)
    {
        double end = CharacterAbilityWindow.TraitX - CharacterAbilityWindow.RowX + (abilities - 1) * CharacterAbilityWindow.TraitStep + CharacterAbilityWindow.SlotSize / 2;
        double by = (end - LineX) / LineWide;
        return p.Part(Row, "m_bgLine", static (n, _) => n == "m_bgLine", 0, new Transform2D(new Vector2((float)by, 0), Vector2.Down, At(LineX * (1 - by), 0)));
    }
    static int SignOf(int kind, bool lit) => kind * KindStep + (lit ? 0 : KindRest);

    /// <summary>The lights that run over a kind's sign while one of its abilities is open; they are the same for every kind.</summary>
    static NativeSweep LightOf(NativePictures p) => p.Sweep(Kind + "/" + NativeArt.Standing + "3," + SignOf(0, true), added: true);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        for (int k = 0; k < CharacterAbilityWindow.MostKinds; k++) { p.Get(Kind, SignOf(k, true)); p.Get(Kind, SignOf(k, false)); }
        LightOf(p);
        for (int n = 1; n <= CharacterAbilityWindow.MostInRow; n++) LineOf(p, n);
        GroundOf(p); CheckOf(p); LevelOf(p);
        p.Get("export_slot_up"); Only(p, Slot, "m_lockIcon");
        Only(p, Dialog, "m_disabled"); Only(p, Dialog, "m_bottomDescText"); Only(p, Dialog, "m_bottomPointText");
        Rests(p, Learn); Rests(p, Info);
        AskStretched(p, Reset, CharacterAbilityWindow.ResetWidth / ResetWide); AskStretched(p, Wait, CharacterAbilityWindow.ResetWidth / WaitWide);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_characterability_title"), pics.PlaceOf(Dialog, "m_title") ?? At(78, 19));
        open = 0;
        for (int k = 0; k < Math.Min(view.Kinds.Count, CharacterAbilityWindow.MostKinds); k++) DrawKind(back, front, k);
        DrawLights(back);
        DrawWrapped(front, Named(Only(pics, Dialog, "m_bottomDescText"), "m_bottomDescText"), assets.Str("$s_characterability_bottom_desc"), Vector2.Zero);
        if (view.Points.Length > 0) DrawRich(front, Named(Only(pics, Dialog, "m_bottomPointText"), "m_bottomPointText"), view.Points, Vector2.Zero, shrinks: true);
        if (view.Shut.Length == 0) return;
        DrawPicture(front, Only(pics, Dialog, "m_disabled"), Vector2.Zero);
        DrawRich(front, Named(Only(pics, Dialog, "m_disabled"), TextField), view.Shut, Vector2.Zero, shrinks: true);
    }

    static Vector2 SignAt(NativePictures p, int k) => At(CharacterAbilityWindow.RowX, CharacterAbilityWindow.RowY(k)) + (p.PlaceOf(Row, "m_icon") ?? At(-452, -48.05));

    /// <summary>The renderer plays the lights: they are drawn again only when other signs shine.</summary>
    void DrawLights(DrawLayer back)
    {
        if (open == shone) return;
        shone = open;
        light ??= NewLayer(true, back);
        light.Clear();
        for (int k = 0; k < CharacterAbilityWindow.MostKinds; k++) if ((open >> k & 1) != 0) LightOf(pics).Draw(light, SignAt(pics, k));
    }

    void DrawKind(DrawLayer back, DrawLayer front, int k)
    {
        var kind = view.Kinds[k];
        var row = At(CharacterAbilityWindow.RowX, CharacterAbilityWindow.RowY(k));
        if (kind.Traits.Count > 0) DrawPicture(back, LineOf(pics, Math.Min(kind.Traits.Count, CharacterAbilityWindow.MostInRow)), row);
        bool lit = false;
        foreach (var t in kind.Traits) lit |= !t.Locked;
        if (lit) open |= 1 << k;
        var sign = pics.Get(Kind, SignOf(k, lit));
        var at = SignAt(pics, k);
        DrawPicture(back, sign, at);
        DrawText(back, Named(sign, "m_name"), kind.Name, at);
        for (int i = 0; i < kind.Traits.Count; i++)
        {
            var t = kind.Traits[i];
            at = At(CharacterAbilityWindow.TraitX + i * CharacterAbilityWindow.TraitStep, CharacterAbilityWindow.RowY(k) + CharacterAbilityWindow.TraitDown);
            var slot = at + At(CharacterAbilityWindow.SlotIn, CharacterAbilityWindow.SlotIn);
            DrawPicture(back, GroundOf(pics), at);
            DrawPicture(back, pics.Get("export_slot_up"), slot);
            GroundIcon(new Rect2(slot, new Vector2(60, 60)), t.Icon);
            if (t.Locked)
            {
                DrawPicture(front, Only(pics, Slot, "m_lockIcon"), slot);
                DrawText(front, Named(LevelOf(pics), "m_requireLevel"), assets.Str("$s_characterability_level").Replace("{0}", t.Level.ToString(CultureInfo.InvariantCulture)), at);
            }
            else if (t.Learned) DrawPicture(front, CheckOf(pics), at);
        }
    }

    protected override Face? FaceOf(in Place p) => (TraitSpot)p.Part switch
    {
        TraitSpot.Close => new(Exit),
        TraitSpot.Info => new(Info),
        TraitSpot.Learn => new(Learn),
        TraitSpot.Reset => view.Cooling ? new(Wait, view.Wait) { Wide = WaitWide } : new(Reset, "$s_characterability_reset_button") { Wide = ResetWide },
        _ => null,
    };
}
