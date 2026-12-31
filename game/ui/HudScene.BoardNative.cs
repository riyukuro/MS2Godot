using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the limit break and the transfer window (<see cref="Native.BoardCanvas"/>) and when their movies open
/// instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    /// <summary>The pictures of one drawn window.</summary>
    class DrawnLook(string movie, Action<Native.NativePictures> ask)
    {
        public readonly string Movie = movie;
        public readonly Action<Native.NativePictures> Ask = ask;
        public Native.NativeWindowArt Art;
        public Task<Native.NativeWindowArt> Started;
        public bool Broken, PhoneBroken;
        /// <summary>The window whose pictures this one draws with, null for its own: they are made and kept once.</summary>
        public DrawnLook PicturesOf;
        /// <summary>A window of ours that borrows the movie only for its pictures: there is no original one to show instead.</summary>
        public bool NoMovie;
    }
    sealed class BoardLook(BoardKind kind) : DrawnLook(Native.BoardCanvas.MovieOf(kind),
        kind == BoardKind.LimitBreak ? Native.BoardCanvas.AskLimitBreak : Native.BoardCanvas.AskTransfer)
    {
        public readonly BoardKind Kind = kind;
    }
    readonly BoardLook limitBreakLook = new(BoardKind.LimitBreak), transferLook = new(BoardKind.Transfer);

    /// <summary>The pictures are flattened on a worker, so the first open only draws.</summary>
    void PrepareBoardArts()
    {
        if (assets == null) return;
        if (Settings.OriginalInventory)
        {
            // a window of ours is drawn all the same: there is no original one
            foreach (var look in ProgressLooks) if (look.NoMovie && !PagesFor(look)) Prepare(look);
            return;
        }
        Prepare(limitBreakLook);
        Prepare(transferLook);
        Prepare(socketLook);
        Prepare(lapenshardLook);
        Prepare(dismantleLook);
        Prepare(donationLook);
        Prepare(mergeLook);
        foreach (var look in scrollLooks) Prepare(look);
        foreach (var look in BoxLooks) Prepare(look);
        foreach (var look in MeterLooks) Prepare(look);
        foreach (var look in BarLooks) Prepare(look);
        PrepareProgressArts(Prepare);
        void Prepare(DrawnLook look)
        {
            if (look.PicturesOf != null) return;
            if (!look.Broken && look.Art == null && look.Started == null) look.Started = Native.NativeWindowArt.Start(assets, look.Movie, look.Ask);
        }
    }

    Native.NativeWindowArt BoardArt(DrawnLook look)
    {
        look = look.PicturesOf ?? look;
        if ((Settings.OriginalInventory && !look.NoMovie) || look.Broken) return null;
        try { look.Art ??= Native.NativeWindowArt.Finish(look.Started, assets, look.Movie, look.Ask); }
        catch (Exception e) { RefuseBoardArt(look, e.Message); }
        look.Started = null;
        if (look.Art?.Pictures.Broken is { } what) RefuseBoardArt(look, what);
        return look.Art;
    }

    /// <summary>For what comes up by itself, in the middle of play: its pictures are made and read by workers from the first ask on; whether
    /// <see cref="BoardArt"/> would wait for none now.</summary>
    bool BoardArtRead(DrawnLook look)
    {
        if (look.Broken) return true;
        if (look.Art != null) return look.Art.PagesRead();
        look.Started ??= Native.NativeWindowArt.Start(assets, look.Movie, look.Ask);
        return Native.NativeWindowArt.AtlasesRead(look.Started, assets);
    }

    static void RefuseBoardArt(DrawnLook look, string what)
    {
        look = look.PicturesOf ?? look;
        GD.PushWarning($"{look.Movie}: the original window opens, the UI packs lack a part of the new one ({what})");
        look.Art?.EndReads();
        look.Art = null;
        look.Broken = true;
    }

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewBoardView<T>(T c, BoardLook look, Action again) where T : UiController, IBoardController
    {
        c.Native = null;
        var art = BoardArt(look);
        var set = art != null && !look.PhoneBroken ? PhoneEnchantSet() : null;
        BoardWindowHost native = null;
        PhoneBoardHost phone = null;
        if (set != null) phone = new PhoneBoardHost(c, new PhoneBoardWindow(set.Kit(), look.Kind));
        else if (art != null) native = new BoardWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: (INativeWindowHost)phone ?? native);
        if (phone != null)
            m.View.ShowNative(new Native.PhoneBoardCanvas(phone, assets, set, art.Pictures, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"{look.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
                look.PhoneBroken = true;
                if (IsInsideTree()) again();
            }));
        else if (native != null)
            m.View.ShowNative(new Native.BoardCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(look, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    PhoneBoardWindow PhoneLimitBreak => unlimitedEnchant is { IsClosed: false } && unlimitedEnchantMovie?.View?.Native is Native.PhoneBoardCanvas c ? c.Window : null;
    PhoneBoardWindow PhoneTransfer => enchantTransform is { IsClosed: false } && enchantTransformMovie?.View?.Native is Native.PhoneBoardCanvas c ? c.Window : null;
    /// <summary>The one of the two windows for fingers that is open.</summary>
    PhoneBoardWindow PhoneBoard => PhoneLimitBreak ?? PhoneTransfer;

    void RelayoutPhoneBoards()
    {
        if (PhoneLimitBreak != null) reopenUnlimitedEnchant?.Invoke();
        if (PhoneTransfer != null) reopenEnchantTransform?.Invoke();
        if (PhoneSocket != null) reopenItemSocketSystem?.Invoke();
        if (PhoneLapenshard != null) reopenLapenshard?.Invoke();
        if (PhoneBreak != null) reopenItemBreak?.Invoke();
        if (PhoneMerge != null) reopenItemMerge?.Invoke();
        RelayoutPhoneScrolls();
        RelayoutPhoneBoxes();
        if (systemMailMovie?.View?.Native is Native.MailNoteCanvas { OnPhone: true }) ShowSystemMailAnew();
    }

    /// <summary>"Original windows" was switched: an open window changes at once.</summary>
    void ShowBoardWindows()
    {
        if (UnlimitedEnchantOpen && (unlimitedEnchant.Native != null) == Settings.OriginalInventory) reopenUnlimitedEnchant?.Invoke();
        if (EnchantTransformOpen && (enchantTransform.Native != null) == Settings.OriginalInventory) reopenEnchantTransform?.Invoke();
        if (ItemSocketSystemOpen && (itemSocketSystem.Native != null) == Settings.OriginalInventory) reopenItemSocketSystem?.Invoke();
        if (LapenshardOpen && (lapenshard.Native != null) == Settings.OriginalInventory) reopenLapenshard?.Invoke();
        ShowBreakWindow();
        ShowMergeWindow();
        ShowScrollWindows();
        ShowBoxWindows();
        ShowProgressWindows();
        ShowSystemMailAsChosen();
    }
}
