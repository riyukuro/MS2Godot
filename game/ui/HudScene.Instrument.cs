using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// CInstrumentManager (client/ms2/instrumentmanager.cpp) and UIPlayInstrumentDialog (0x4eec, <see cref="PlayInstrumentDialogController"/>): the
/// item function OpenInstrument (@0x140d23c50) puts the player into the play instrument state and opens the dialog; the PlayInstrument packets
/// (every mode) go to the manager. Live only; <see cref="WatchInstrument"/> subscribes once while the HUD lives.
/// STILL-OPEN: the instrument sound (no MIDI / MML synth in the port: <see cref="IInstrumentSound"/> has no player), the player's play instrument
/// state animation, the buddy block of a remote note, the field's block and content checks (FUN_141bdb660, FUN_141bcada0) and the held item test.
/// </summary>
public partial class HudScene
{
    InstrumentManager instrumentManager;
    PlayInstrumentDialogController instrumentDialog;     // from open until the close
    MovieDialog instrumentMovie;                         // the movie, from open until the unload
    bool instrumentWatched;
    Action unwatchInstrument;

    bool InstrumentOpen => instrumentDialog != null && !instrumentDialog.IsClosed;

    void WatchInstrument()
    {
        if (instrumentWatched || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        instrumentWatched = true;
        var mgr = EnsureInstrumentManager(live);
        Action<InstrumentMessage> got = mgr.OnPacket;
        Action<int, long> entered = (_, _) => { mgr.OnMapLeft(); mgr.OnMapEntered(); };
        live.InstrumentReceived += got;
        live.FieldEntered += entered;
        unwatchInstrument = () =>
        {
            live.InstrumentReceived -= got; live.FieldEntered -= entered; instrumentWatched = false;
            if (InstrumentOpen) instrumentDialog.Close();
        };
    }

    InstrumentManager EnsureInstrumentManager(Ms2Godot.Net.LiveSession live)
    {
        if (instrumentManager != null) return instrumentManager;
        var tables = hudModel.Tables;
        var mgr = new InstrumentManager
        {
            LocalObjectId = () => live.Me.ObjectId,
            FindItem = uid => live.Items.Get(uid) is { } e ? InventoryController.ToItem(e, tables.Items) : null,
            CategoryOfInstrument = id => tables.Instruments.CategoryOfInstrument(id),
            FindCategory = tables.Instruments.FindCategory,
            Send = live.SendInstrument,
            Notice = key => SystemNoticeText(tables.Common(key) ?? ""),
            Box = key => MessageBoxQueue.Show(MessageBoxQueue.Create(0, tables.Common(key) ?? "", null, "")),
            FeatureEnabled = hudModel.IsFeatureEnabled,
            InParty = () => live.Party.IsInParty,
            ServerTime = () => live.ServerTime,
            ClientTick = () => live.ClientTick,
            ServerTick = () => live.ServerTick,
        };
        mgr.OnMapEntered();
        mgr.Closed += () => { if (InstrumentOpen) instrumentDialog.Close(); };
        instrumentManager = mgr;
        return mgr;
    }

    /// <summary>OpenInstrument's checks (@0x140d23c50): the feature, the player's state and the dialogs already open.</summary>
    bool CanOpenInstrument(InventoryController inv, Item item)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("instrument: needs the live session"); return false; }
        var mgr = EnsureInstrumentManager(live);
        if (!mgr.FeatureEnabled(10)) return false;
        if (inv.LocalPlayerDead()) { mgr.Notice("s_play_instrument_invalid_state"); return false; }
        if (InstrumentOpen) { mgr.Notice("s_play_instrument_invalid_state"); return false; }
        return true;
    }

    /// <summary>OpenInstrument after the use request: the player's state 0x2f with sub-state 0x7d (StatePlayInstrument::vfunc_4 calls
    /// SetInstrument with the item's instrument id, StatePlayInstrumentData::GetInstrumentId @0x140dde200 (stateplayinstrumentdata.cpp:200-205):
    /// the item's property param1, <see cref="ItemData.InstrumentId"/>) and the play dialog.</summary>
    void OpenInstrumentItem(Item item)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var mgr = EnsureInstrumentManager(live);
        mgr.EnterPcState();
        var c = new PlayInstrumentDialogController
        {
            Manager = mgr,
            Table = hudModel.Tables.Instruments,
            FindItem = mgr.FindItem,
            Notice = key => mgr.Notice(key),
            IsPartyLeader = () => live.Party.IsLeader(live.CharacterId),
            Tick = () => live.ClientTick,
            SavedTab = instrumentTab,
            SlotItemUid = key => inventory?.FindSlotItem(key)?.Uid ?? 0,
            InventoryClosed = () => !InventoryOpen,
            // OpenDialog(0x4e2d), then UIInventoryDialog::FUN_141999d40(tab): the bar's index, or m_194 (the bag's tab the load binds)
            OpenInventoryAtTab = tab =>
            {
                OpenInventory();
                if (inventory is { IsClosed: false } inv && !inv.ShowTab(tab)) inv.View?.SelectTab(tab);
            },
        };
        c.Unloaded += () =>
        {
            instrumentTab = c.SavedTab;
            instrumentMovie?.Host.Unload(); instrumentMovie?.QueueFree(); instrumentMovie = null;
        };
        if (instrumentMovie != null) { instrumentMovie.Host.Unload(); instrumentMovie.QueueFree(); instrumentMovie = null; }
        instrumentDialog = c;
        instrumentMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        mgr.SetInstrument(item.Data.InstrumentId, item.Uid);
        GD.Print($"instrument: open item {item.Data.Id} instrument {item.Data.InstrumentId} load={instrumentMovie.Loaded}");
        uiRoot.AddChild(instrumentMovie);
    }

    int instrumentTab;

    /// <summary>UIPlayInstrumentDialog::vfunc_72, per frame while the dialog lives.</summary>
    void InstrumentTick()
    {
        if (InstrumentOpen) instrumentDialog.Update();
    }

    // the live run's steps
    internal bool InstrumentIsOpen => InstrumentOpen;
    internal string InstrumentState => instrumentManager == null ? "none"
        : $"open={InstrumentOpen} instrument={instrumentManager.InstrumentId} pc={instrumentManager.PcState:x}/{instrumentManager.PcSub:x} mode={instrumentDialog?.Mode} loaded={instrumentMovie?.Loaded}";
    internal bool InstrumentNote(int key) => InstrumentOpen && instrumentManager.NoteOn(instrumentDialog.NoteOf(key));
    internal bool InstrumentNoteOff(int key) => InstrumentOpen && instrumentManager.NoteOff(instrumentDialog.NoteOf(key));
    internal void InstrumentCloseScripted() { if (InstrumentOpen) instrumentDialog.RequestClose(); }
}
