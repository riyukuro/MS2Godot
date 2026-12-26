using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The row of notice buttons drawn natively: the picture of <see cref="HighlightBarHost"/>'s bar
/// (<see cref="NativeWindowCanvas"/>). The light that turns behind each button is the renderer's own flip book: a row at rest draws
/// nothing again.</summary>
public sealed partial class HighlightCanvas : NativeWindowCanvas
{
    public const string Movie = "uihighlightgamemenu";

    const string Entity = "UIHighlightGameMenu_entity", Button = "UIHighlightGameMenu_menu", Glow = Entity + "/effect", Tag = Button + "/m_tag",
        Face = "m_layerBtn", Shine = "m_layerEffect";
    /// <summary>The pictures of the main menu's entries, which the notice buttons share with it.</summary>
    const string Faces = "export_common_menu_";

    static readonly StringName NodeName = "HighlightCanvas";

    /// <summary>A kind's items. The root holds its place in the row, the rest move with it.</summary>
    sealed class Look
    {
        public DrawLayer Root, Glow, GlowAdd, Shine, Tag;
        public Part Button;
        public NativePicture Face;
        public bool Lit;
    }

    readonly HighlightBar bar;
    readonly Look[] looks = new Look[HighlightGameMenuController.Kinds.Length];

    public HighlightCanvas(HighlightBarHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Bar, assets, art, image, missing)
    {
        Name = NodeName;
        bar = host.Bar;
    }

    /// <summary>What the row shows, flattened on the worker that prepares the art.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (string kind in HighlightGameMenuController.Kinds) pics.Get(Faces + kind);
        pics.Get(Tag);
        pics.Sweep(Glow);
    }

    protected override void Make()
    {
        var glowAt = pics.TransformOf(Entity, "effect") ?? Transform2D.Identity;
        var buttonAt = pics.TransformOf(Entity, "m_button")?.Origin ?? Vector2.Zero;
        for (int i = 0; i < looks.Length; i++)
        {
            var look = looks[i] = new Look { Root = NewLayer() };
            look.Face = pics.Get(Faces + HighlightGameMenuController.Kinds[i]);
            look.Glow = NewLayer(look.Root);
            look.GlowAdd = NewLayer(look.Root, additive: true);
            Put(look.Glow, glowAt);
            Put(look.GlowAdd, glowAt);
            var button = NewLayer(look.Root);
            Put(button, new Transform2D(0, buttonAt));
            look.Button = NewPart(Button, i, DrawButton, NewLayer(button));
            look.Shine = NewLayer(button, additive: true);
            if (i != HighlightBar.Tagged) continue;
            look.Tag = NewLayer(button);
            Put(look.Tag, pics.TransformOf(Button, "m_tag"));
        }
    }

    protected override void Fill()
    {
        if (!bar.TakeDirty()) return;
        for (int i = 0; i < looks.Length; i++)
        {
            var look = looks[i];
            bool lit = bar.Shows(i);
            if (lit != look.Lit) Light(look, lit);
            if (!lit) continue;
            // it grows from its foot
            float scale = (float)bar.Scale;
            Put(look.Root, new Transform2D(0, Vector2.One * scale, 0, new Vector2((float)bar.PlaceOf(i), (float)(HighlightBar.Foot * (1 - scale) - bar.Lift))));
            Show(look.Button, bar.StateOf(i));
        }
    }

    void Light(Look look, bool lit)
    {
        look.Lit = lit;
        look.Glow.Clear();
        look.GlowAdd.Clear();
        look.Shine.Clear();
        look.Tag?.Clear();
        Hide(look.Button);
        if (!lit) return;
        var glow = pics.Sweep(Glow);
        glow.Draw(look.Glow, add: false);
        glow.Draw(look.GlowAdd, add: true);
        if (look.Tag != null) DrawPicture(look.Tag, pics.Get(Tag), Vector2.Zero);
    }

    /// <summary>The picture grows under the mouse and gives way under a press; the same picture added to itself makes it light up.</summary>
    void DrawButton(Part p)
    {
        var look = looks[p.Index];
        DrawPicture(p.Layer, look.Face, Vector2.Zero);
        Put(p.Layer, pics.PlaceAt(Button, Face, p.Frame));
        look.Shine.Clear();
        DrawPicture(look.Shine, look.Face, Vector2.Zero);
        Put(look.Shine, pics.PlaceAt(Button, Shine, p.Frame));
    }
}
