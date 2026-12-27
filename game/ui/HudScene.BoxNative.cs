using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the windows of the reward boxes and when their movies open instead: with the option "Original windows", or
/// when the player's UI packs lack a part. An open window changes its view and keeps its controller (<see cref="MovieDialog.ReplacedBy"/>).</summary>
public partial class HudScene
{
    readonly DrawnLook selectBoxLook = new(Native.SelectBoxCanvas.Movie, Native.SelectBoxCanvas.Ask),
        multiOpenLook = new(Native.MultiOpenCanvas.Movie, Native.MultiOpenCanvas.Ask), previewLook = new(Native.PreviewCanvas.Movie, Native.PreviewCanvas.Ask),
        petBoxLook = new(Native.OpenBoxArt.PetMovie, Native.LulluCanvas.AskPet);
    /// <summary>The Lullu boxes by their theme: each has its own box with its own lights. The usual one is prepared, the others when one opens.</summary>
    readonly Dictionary<string, DrawnLook> lulluLooks = new();

    /// <summary>The capsule machines by their look, likewise: each has its own emblem, balls and base.</summary>
    readonly Dictionary<int, DrawnLook> capsuleLooks = new();

    DrawnLook CapsuleLook(int uiType)
    {
        int machine = Native.OpenBoxArt.LookOf(uiType);
        if (!capsuleLooks.TryGetValue(machine, out var look)) capsuleLooks[machine] = look = new(Native.CapsuleCanvas.Movie, pics => Native.CapsuleCanvas.Ask(pics, machine));
        return look;
    }

    DrawnLook LulluLook(string theme)
    {
        if (!lulluLooks.TryGetValue(theme, out var look)) lulluLooks[theme] = look = new(Native.OpenBoxArt.LulluMovie, pics => Native.LulluCanvas.AskLullu(pics, theme));
        return look;
    }

    DrawnLook[] BoxLooks => boxLooks ??= [selectBoxLook, multiOpenLook, previewLook, CapsuleLook(1), LulluLook("default"), petBoxLook];
    DrawnLook[] boxLooks;

    /// <summary>A view of one of these windows: for fingers, drawn as on the desktop, or its movie. A part that turns out to be missing while
    /// it is drawn gives the window the next of them (<paramref name="again"/>).</summary>
    MovieDialog NewBoxView<TPhone, TNative>(UiController c, DrawnLook look, Func<PhoneKit, TPhone> phoneHost, Func<TNative> nativeHost,
        Func<TPhone, MovieDialog, PhoneSet, Action<string>, INativeContent> phoneCanvas, Func<TNative, MovieDialog, Native.NativeWindowArt, Action<string>, INativeContent> nativeCanvas, Action again)
        where TPhone : PhoneWindowHost where TNative : NativeWindowHost
    {
        var art = BoardArt(look);
        var set = art != null && !look.PhoneBroken ? PhoneEnchantSet() : null;
        var phone = set == null ? null : phoneHost(set.Kit());
        var native = art == null || phone != null ? null : nativeHost();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: (INativeWindowHost)phone ?? native);
        if (phone != null)
            m.View.ShowNative(phoneCanvas(phone, m, set, what =>
            {
                GD.PushWarning($"{look.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
                look.PhoneBroken = true;
                if (IsInsideTree()) again();
            }));
        else if (native != null)
            m.View.ShowNative(nativeCanvas(native, m, art, what =>
            {
                RefuseBoardArt(look, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    MovieDialog NewSelectBoxView(SelectItemBoxController c)
    {
        c.Native = null;
        return NewBoxView(c, selectBoxLook, kit => new PhoneSelectBoxHost(c, new PhoneSelectBoxWindow(kit)), () => new SelectBoxWindowHost(c),
            (host, m, set, missing) => new Native.PhoneSelectBoxCanvas(host, assets, set, m.View.ResolveImage, missing),
            (host, m, art, missing) => new Native.SelectBoxCanvas(host, assets, art, m.View.ResolveImage, missing), ReplaceSelectBox);
    }

    MovieDialog NewMultiOpenView(ItemMultiOpenBoxController c)
    {
        c.Native = null;
        return NewBoxView(c, multiOpenLook, kit => new PhoneMultiOpenHost(c, new PhoneMultiOpenWindow(kit)), () => new MultiOpenWindowHost(c),
            (host, m, set, missing) => new Native.PhoneMultiOpenCanvas(host, assets, set, m.View.ResolveImage, missing),
            (host, m, art, missing) => new Native.MultiOpenCanvas(host, assets, art, m.View.ResolveImage, missing), ReplaceMultiOpen);
    }

    MovieDialog NewPreviewView(ItemPreviewController c)
    {
        c.Native = null;
        var m = NewBoxView(c, previewLook, kit => new PhonePreviewHost(c, new PhonePreviewWindow(kit, (name, args) => c.OnCallback(name, args))), () => new PreviewWindowHost(c),
            (host, m, set, missing) => new Native.PhonePreviewCanvas(host, m.Host.Id, assets, set, m.View.ResolveImage, missing),
            (host, m, art, missing) => new Native.PreviewCanvas(host, m.Host.Id, assets, art, m.View.ResolveImage, missing), ReplacePreview);
        HookItemPreviewAvatar(m, c);
        return m;
    }

    MovieDialog NewGachaBoxView(ItemGachaBoxDialogController c) => NewOpenBoxView(c, c, CapsuleLook(c.Look), ReplaceGachaBox);
    MovieDialog NewLulluBoxView(ItemLulluBoxDialogController c) => NewOpenBoxView(c, c, LulluLook(ItemLulluBoxDialogController.ThemeOf(hudModel.Tables.Items.Get(c.BoxItemId))), ReplaceLulluBox);
    MovieDialog NewPetBoxView(ItemPetBoxDialogController c)
    {
        var m = NewOpenBoxView(c, c, petBoxLook, ReplacePetBox);
        BindPetBoxAvatars(c, m);
        return m;
    }

    MovieDialog NewOpenBoxView(UiController c, IOpenBox box, DrawnLook look, Action again)
    {
        box.Native = null;
        return NewBoxView(c, look, kit => new PhoneOpenBoxHost(c, box, new PhoneOpenBoxWindow(kit, box.Kind, box.Film)), () => new OpenBoxWindowHost(c, box),
            (host, m, set, missing) => new Native.PhoneOpenBoxCanvas(host, m.Host.Id, assets, set, look.Art.Pictures, m.View.ResolveImage, missing),
            (host, m, art, missing) => box.Kind == OpenBoxKind.Capsule ? new Native.CapsuleCanvas(host, assets, art, m.View.ResolveImage, missing)
                : new Native.LulluCanvas(host, m.Host.Id, assets, art, m.View.ResolveImage, missing), again);
    }

    void ReplaceGachaBox() { if (GachaBoxOpen && gachaBoxMovie != null) gachaBoxMovie = gachaBoxMovie.ReplacedBy(() => NewGachaBoxView(gachaBox)); }
    void ReplaceLulluBox() { if (LulluBoxOpen && lulluBoxMovie != null) lulluBoxMovie = lulluBoxMovie.ReplacedBy(() => NewLulluBoxView(lulluBox)); }
    void ReplacePetBox()
    {
        if (!PetBoxOpen || petBoxMovie == null) return;
        FreePetBoxViews();          // the next view asks for pictures of its own size
        petBoxMovie = petBoxMovie.ReplacedBy(() => NewPetBoxView(petBox));
    }

    void ReplaceSelectBox()
    {
        if (!SelectItemBoxOpen || selectItemBoxMovie == null) return;
        selectItemBox.KeepPicks();
        selectItemBoxMovie = selectItemBoxMovie.ReplacedBy(() => NewSelectBoxView(selectItemBox));
    }
    void ReplaceMultiOpen() { if (ItemMultiOpenOpen && itemMultiOpenMovie != null) itemMultiOpenMovie = itemMultiOpenMovie.ReplacedBy(() => NewMultiOpenView(itemMultiOpen)); }
    void ReplacePreview()
    {
        if (!ItemPreviewOpen || itemPreviewMovie == null) return;
        FreeItemPreviewView();      // the next view asks for a picture of its own size
        itemPreviewMovie = itemPreviewMovie.ReplacedBy(() => NewPreviewView(itemPreview));
    }

    /// <summary>The page of a box for fingers while it is open.</summary>
    PhoneWindow PhoneBox => PhonePreview ?? PhoneSelectBox ?? PhoneMultiOpen ?? PhoneOpenBox?.Page;
    /// <summary>The page of the machine, the Lullu box or the pet box, of which one is open at a time.</summary>
    (MovieDialog Movie, PhoneWindow Page, Action Replace)? PhoneOpenBox =>
        GachaBoxOpen && PageOf(gachaBoxMovie) is { } g ? (gachaBoxMovie, g, ReplaceGachaBox) : LulluBoxOpen && PageOf(lulluBoxMovie) is { } l ? (lulluBoxMovie, l, ReplaceLulluBox)
        : PetBoxOpen && PageOf(petBoxMovie) is { } p ? (petBoxMovie, p, ReplacePetBox) : null;
    static PhoneWindow PageOf(MovieDialog m) => m?.View?.Native is Native.PhoneOpenBoxCanvas c ? c.Window : null;
    PhoneWindow PhoneSelectBox => SelectItemBoxOpen && selectItemBoxMovie?.View?.Native is Native.PhoneSelectBoxCanvas c ? c.Window : null;
    PhoneWindow PhoneMultiOpen => ItemMultiOpenOpen && itemMultiOpenMovie?.View?.Native is Native.PhoneMultiOpenCanvas c ? c.Window : null;

    PhoneWindow PhonePreview => ItemPreviewOpen && itemPreviewMovie?.View?.Native is Native.PhonePreviewCanvas c ? c.Window : null;

    void RelayoutPhoneBoxes()
    {
        if (PhonePreview != null) ReplacePreview();
        if (PhoneSelectBox != null) ReplaceSelectBox();
        if (PhoneMultiOpen != null) ReplaceMultiOpen();
        PhoneOpenBox?.Replace();
    }

    /// <summary>What the client says under the screen's top stands in the page, which covers that place.</summary>
    bool SayInPhoneBox(string text) =>
        PhonePreview is { } preview && SayInPhone(itemPreviewMovie, preview, text) || PhoneSelectBox is { } picks && SayInPhone(selectItemBoxMovie, picks, text) || PhoneMultiOpen is { } opens && SayInPhone(itemMultiOpenMovie, opens, text)
        || PhoneOpenBox is { } box && SayInPhone(box.Movie, box.Page, text);

    /// <summary>"Original windows" was switched: an open window changes at once.</summary>
    void ShowBoxWindows()
    {
        if (ItemPreviewOpen && (itemPreview.Native != null) == Settings.OriginalInventory) ReplacePreview();
        if (SelectItemBoxOpen && (selectItemBox.Native != null) == Settings.OriginalInventory) ReplaceSelectBox();
        if (ItemMultiOpenOpen && (itemMultiOpen.Native != null) == Settings.OriginalInventory) ReplaceMultiOpen();
        static bool Differs(IOpenBox box) => (box.Native != null) == Settings.OriginalInventory;
        if (GachaBoxOpen && Differs(gachaBox)) ReplaceGachaBox();
        if (LulluBoxOpen && Differs(lulluBox)) ReplaceLulluBox();
        if (PetBoxOpen && Differs(petBox)) ReplacePetBox();
    }
}
