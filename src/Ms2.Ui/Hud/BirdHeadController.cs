using Ms2.Formats.Model;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIBirdHead (UI 0x4e84, uibirdhead, uibirdhead.cpp): the world-anchored name over the local pc's construction guide. The
/// guide makes one for the local owner only (CConstructionGuideObject::FUN_1410a1ee0, cubecraft_1.cpp:554-560) and takes it
/// down with itself (its dtor: Hide, then the swf entity removed, :527-532). The ctor loads the swf on layer 2 hidden (m_58 0,
/// LoadSwf(2, 0, 0), :29-35), its root the entity (vfunc_41: CreateGameEntity). The movie (scaleform.ms2.entity.BirdHead)
/// makes no call; the client's vfunc_28 answers only UISwfEntity's.
/// </summary>
public sealed class BirdHeadController : UiController
{
    public const int UiId = 0x4e84;
    /// <summary>vfunc_52's setFontSize and setFontColor arguments.</summary>
    public const int FontSize = 0x12, FontColor = 0x3df0fb;
    /// <summary>CConstructionGuideObject::vfunc_53's head point above the guide (:910-915).</summary>
    public const float GuideHeadZ = 75f;

    public override string Movie => "uibirdhead";
    protected override string EntityMethod => "setAdditional";
    protected override bool IsDialog => false;
    /// <summary>LoadSwf(2).</summary>
    public override int LoadLayer => CommonDepth.NameTag;
    /// <summary>The ctor's m_58 = 0.</summary>
    public override bool VisibleOnLoad => false;
    public override string TypeName => "BirdHead";

    /// <summary>WorldToScreen at the movie's scale (CameraMgr::FUN_140af0700 times GetMovieScale); null when the point is
    /// not on screen.</summary>
    public Func<Vec3, (float X, float Y)?> Project = _ => null;

    /// <summary>m_78 (IsShown).</summary>
    public bool Shown { get; private set; }
    /// <summary>m_7c: the texts changed since vfunc_52 last wrote them.</summary>
    public bool Dirty { get; private set; }
    /// <summary>m_88: the main line.</summary>
    public string Main { get; private set; } = "";
    /// <summary>m_98: the top line.</summary>
    public string Top { get; private set; } = "";
    /// <summary>m_90: the additional line.</summary>
    public string Additional { get; private set; } = "";
    /// <summary>m_6c: the world point the head follows.</summary>
    public Vec3 At { get; private set; }
    /// <summary>m_a0: the screen y offset (0 from the ctor; nothing sets it).</summary>
    public float OffsetY { get; private set; }
    /// <summary>m_80: ToggleAdditionalText's state.</summary>
    bool additionalShown;
    bool? entityVisible;
    IGuideSign sign;

    /// <summary>The names are drawn by this from now on, without the movie; null: by the movie.</summary>
    public void Draw(IGuideSign by)
    {
        sign?.Free();
        sign = by;
        entityVisible = null;
        placedX = placedY = float.NaN;
        if (by == null) return;
        by.Show(Main, Top, FontColor);
        by.ShowBelow(Additional, additionalShown);
    }

    float placedX = float.NaN, placedY = float.NaN;

    /// <summary>Show (@0x1418ce800).</summary>
    public void Show() { Dirty = true; Shown = true; }

    /// <summary>Hide (@0x1418ce890): the entity itself goes hidden on the next <see cref="Tick"/>.</summary>
    public void Hide() { Dirty = false; Shown = false; }

    /// <summary>FUN_1418ce8c0 (@0x1418ce8c0).</summary>
    public void SetAt(Vec3 at) => At = at;

    /// <summary>FUN_1418ce8f0 (@0x1418ce8f0): the main and top lines.</summary>
    public void SetData(string main, string top)
    {
        Dirty = true;
        Main = main ?? "";
        Top = top ?? "";
    }

    /// <summary>SetAdditionalText (@0x1418ce970).</summary>
    public void SetAdditionalText(string text)
    {
        Dirty = true;
        Additional = text ?? "";
    }

    /// <summary>ToggleAdditionalText (@0x1418ce9d0): showAdditional with the flipped state.</summary>
    public void ToggleAdditionalText()
    {
        if (Host?.Entity == null) return;
        additionalShown = !additionalShown;
        if (sign != null) { sign.ShowBelow(Additional, additionalShown); return; }
        Host.Invoke(Host.Entity, "showAdditional", additionalShown);
    }

    /// <summary>vfunc_52 (@0x1418ceb10): shown at full alpha, the texts written, the font set, clean.</summary>
    void Apply()
    {
        SetEntityVisibleOnce(true);
        if (sign != null)
        {
            sign.Show(Main, Top, FontColor);
            sign.ShowBelow(Additional, additionalShown);
            Dirty = false;
            return;
        }
        Host.Set(Host.Entity, "alpha", 1.0);       // SetAlpha(100): the display info's percent
        Host.Invoke(Host.Entity, "setData", Main, Top);
        Host.Invoke(Host.Entity, "setAdditional", Additional, false);
        Host.Invoke(Host.Entity, "setFontSize", (double)FontSize);
        Host.Invoke(Host.Entity, "setFontColor", (double)FontColor);
        Dirty = false;
    }

    /// <summary>vfunc_15 (@0x1418ced90): nothing before the movie; dirty texts are written, then a shown head is placed
    /// (UpdateScreenPosition @0x1418cee70: off screen hides it) and a hidden one is hidden.</summary>
    public void Tick()
    {
        if (Host?.Entity == null) return;
        if (Dirty) Apply();
        if (!Shown) { SetEntityVisibleOnce(false); return; }
        if (Project(At) is not { } p) { SetEntityVisibleOnce(false); return; }
        SetEntityVisibleOnce(true);
        float x = p.X, y = p.Y + OffsetY;
        if (x == placedX && y == placedY) return;
        placedX = x; placedY = y;
        if (sign != null) { sign.Place(x, y); return; }
        Host.Set(Host.Entity, "x", (double)x);
        Host.Set(Host.Entity, "y", (double)y);
    }

    /// <summary>vfunc_8 on the entity; an unchanged visibility is not set again.</summary>
    void SetEntityVisibleOnce(bool visible)
    {
        if (entityVisible == visible) return;
        entityVisible = visible;
        if (sign != null) { sign.SetVisible(visible); return; }
        Host.SetVisible(Host.Entity, visible);
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        entityVisible = null;
        placedX = placedY = float.NaN;
        if (Shown) Dirty = true;        // a movie loaded in the place of the drawing has none of the texts
    }
}
