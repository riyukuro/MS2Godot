using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the small windows of the skills and of what is done by itself: the ready ways to spend skill points, and what
/// is picked up.</summary>
public partial class HudScene
{
    /// <summary>A window whose controller holds nothing but its <typeparamref name="TView"/>: the PC's window or the phone's page.</summary>
    MovieDialog NewViewOf<TView>(ProgressLook look, UiController c, TView view, Action<TView> take, Func<TView> taken, int phoneWidth,
        Func<Action, (NativeWindowHost Host, Func<Native.NativeWindowArt, Func<string, Texture2D>, Action<string>, INativeContent> Canvas)> desktop, Func<PhoneKit, PhoneProgressWindow> phone) where TView : WindowView
    {
        take(null);
        _ = ProgressLooks;
        void Released() { if (taken() == view) take(null); }
        return NewProgressView(look, c, phoneWidth,
            () =>
            {
                var made = desktop(Released);
                take(view);
                return made;
            },
            kit =>
            {
                var page = phone(kit);
                take(view);
                return (new PhoneProgressHost(c, page, Released), page);
            });
    }

    // ---- what is picked up by itself

    ProgressLook lootLook;
    ProgressLook LootLook() => lootLook ??= new(Native.LootOptionCanvas.Movie, Native.LootOptionCanvas.Ask)
    {
        Shown = () => ItemGetOptionOpen ? itemGetOptionMovie : null,
        IsNative = () => itemGetOption?.Native != null,
        Again = () => { itemGetOption.ShowAgain(); itemGetOptionMovie = itemGetOptionMovie.ReplacedBy(NewLootView); },
    };

    MovieDialog NewLootView()
    {
        var c = itemGetOption;
        var view = new LootOptionView();
        return NewViewOf(LootLook(), c, view, v => c.Native = v, () => c.Native, PhoneLootOptionWindow.LayoutWidth,
            released =>
            {
                var h = new LootOptionWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.LootOptionCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneLootOptionWindow(kit, view));
    }

    // ---- the ready ways to spend the skill points

    ProgressLook presetLook;
    ProgressLook PresetLook() => presetLook ??= new(Native.SkillPresetCanvas.Movie, Native.SkillPresetCanvas.Ask)
    {
        Shown = () => skillAutoDistribute is { IsClosed: false } ? skillAutoDistributeMovie : null,
        IsNative = () => skillAutoDistribute?.Native != null,
        Again = () => skillAutoDistributeMovie = skillAutoDistributeMovie.ReplacedBy(NewPresetView),
    };

    MovieDialog NewPresetView()
    {
        var c = skillAutoDistribute;
        var view = new SkillPresetView();
        return NewViewOf(PresetLook(), c, view, v => c.Native = v, () => c.Native, PhoneSkillPresetWindow.LayoutWidth,
            released =>
            {
                var h = new SkillPresetWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.SkillPresetCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneSkillPresetWindow(kit, view));
    }

    // ---- what the pet uses by itself

    ProgressLook petUseLook;
    ProgressLook PetUseLook() => petUseLook ??= new(Native.PetUseCanvas.Movie, Native.PetUseCanvas.Ask)
    {
        Shown = () => ItemAutoUseOpen ? itemAutoUseMovie : null,
        IsNative = () => itemAutoUse?.Native != null,
        Again = () => { itemAutoUse.ShowAgain(); itemAutoUseMovie = itemAutoUseMovie.ReplacedBy(NewPetUseView); },
    };

    MovieDialog NewPetUseView()
    {
        var c = itemAutoUse;
        var view = new PetUseView();
        return NewViewOf(PetUseLook(), c, view, v => c.Native = v, () => c.Native, PhonePetUseWindow.LayoutWidth,
            released =>
            {
                var h = new PetUseWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.PetUseCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePetUseWindow(kit, view));
    }

    // ---- the named sets of skills

    ProgressLook skillSetLook;
    ProgressLook SkillSetLook() => skillSetLook ??= new(Native.SkillSetCanvas.Movie, Native.SkillSetCanvas.Ask)
    {
        Shown = () => SkillCompactOpen ? skillCompactMovie : null,
        IsNative = () => skillCompact?.Native != null,
        Again = () => { skillCompact.ShowAgain(); skillCompactMovie = skillCompactMovie.ReplacedBy(NewSkillSetView); },
    };

    MovieDialog NewSkillSetView()
    {
        var c = skillCompact;
        var view = new SkillSetView();
        c.TouchPlaces = touchOn ? touchSets : null;
        return NewViewOf(SkillSetLook(), c, view, v => c.Native = v, () => c.Native, PhoneSkillSetWindow.LayoutWidth,
            released =>
            {
                var h = new SkillSetWindowHost(c, view, released);
                return (h, (art, image, missing) => new Native.SkillSetCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                touchReader ??= new Ms2.Ui.Touch.TouchReader(touchLayout);
                RefreshTouchLayout(GetViewport(), TouchAreaSeconds);
                return new PhoneSkillSetWindow(kit, view)
                {
                    TouchPages = (touchLayout.PagePlaces, touchLayout.PageCount), QuickIcon = QuickLook, QuickFree = i => playerInfo?.IsFixedOrBound(i) != true,
                    HasKeys = static () => SystemKeyboard.KeysAtHand || GameOptions.GamePad.Use && Input.GetConnectedJoypads().Count > 0,
                };
            });
    }
}
