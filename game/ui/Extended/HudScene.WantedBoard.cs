using Godot;
using Ms2.Net.Extended;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The wanted board (<see cref="WantedBoardDialogController"/>) over the session's <see cref="WantedBoardBook"/>. The game server opens it, as
/// the answer to a talk to the board's npc (<see cref="ExtendedHost.Talks"/>), and closes it.
/// </summary>
public partial class HudScene
{
    WantedBoardDialogController wantedBoard;
    MovieDialog wantedBoardMovie;
    WantedBoardBook wantedBook;
    int wantedAsked;        // which opening the window is being prepared for: a later one, or a close, ends the wait of an earlier one

    bool WantedBoardOpen => wantedBoardMovie != null && wantedBoard?.IsClosed == false;

    void EnterWantedBoard()
    {
        wantedBook = ExtendedState.WantedBoard;
        wantedBook.Changed += OnWantedBoard;
    }

    void LeaveWantedBoard()
    {
        if (wantedBook == null) return;
        wantedBook.Changed -= OnWantedBoard;
        wantedBoard?.Unwatch();
        wantedBook.Clear();     // the window goes with the field; the board is asked for anew
        wantedBook = null;
    }

    void OnWantedBoard(WantedChange what)
    {
        if (what == WantedChange.Closed) wantedAsked++;
        else if (what == WantedChange.Opened && !WantedBoardOpen) OpenWantedBoard();
    }

    /// <summary>Items whose data no window has read yet are read on a worker first, as the boss rewards do.</summary>
    async void OpenWantedBoard()
    {
        CloseWantedBoardMovie();
        int asked = ++wantedAsked;
        var book = wantedBook;
        if (!ExtendedHost.Features.On(ExtendedFeature.WantedBoard) || GuideRefusesOpen(WantedBoardDialogController.Name)) { book.Leave(); return; }
        var c = new WantedBoardDialogController
        {
            Book = book, Posters = WantedBoardTable.Of(assets.Packs, assets.Language), Quests = SessionQuestTable(), Npcs = World.FieldContents.Npcs(assets.Packs),
        };
        int[] ids = c.ItemIds(hudModel).ToArray();
        if (!Array.TrueForAll(ids, hudModel.Tables.Items.HasLoaded))
        {
            await hudModel.Tables.PrefetchItems(ids);     // it throws nothing: an unreadable row is left out
            if (asked != wantedAsked || !IsInstanceValid(this) || !IsInsideTree() || !book.IsOpen) return;
        }
        c.Unloaded += CloseWantedBoardMovie;
        wantedBoard = c;
        wantedBoardMovie = NewWantedBoardView();
        uiRoot.AddChild(wantedBoardMovie);
    }

    ProgressLook wantedBoardLook;
    ProgressLook WantedBoardLook() => wantedBoardLook ??= new(Native.WantedBoardCanvas.Movie, Native.WantedBoardCanvas.Ask)
    {
        Shown = () => WantedBoardOpen ? wantedBoardMovie : null,
        IsNative = () => wantedBoard?.Native != null,
        Again = () => wantedBoardMovie = wantedBoardMovie.ReplacedBy(NewWantedBoardView),
    };

    /// <summary>The page for fingers, the window drawn here, or the movie, as every window of the player's progress.</summary>
    MovieDialog NewWantedBoardView()
    {
        var c = wantedBoard;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(WantedBoardLook(), c, PhoneWantedBoardWindow.LayoutWidth,
            () => { var h = new WantedBoardWindowHost(c); return (h, (art, image, missing) => new Native.WantedBoardCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneWantedBoardWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    void CloseWantedBoardMovie()
    {
        if (wantedBoardMovie is not { } m) return;
        wantedBoardMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    void TickWantedBoard()
    {
        if (WantedBoardOpen) wantedBoard.Tick(); else wantedBook?.Tick();
    }

    /// <summary>The offline shot's board: notices of each kind and state, as the server would send them.</summary>
    void WantedBoardShot() => offlineExtended.Handle(Ms2.Net.ProtocolProfile.Gms2Extended, WantedBoardMessage.Op, WantedBoardFixture.Body(WantedBoardTable.Of(assets.Packs, assets.Language)));
}
