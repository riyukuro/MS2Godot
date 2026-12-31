using Ms2.Net.Extended;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The damage meters on an extended server: the client's two meter windows show the count that server sends.</summary>
public partial class HudScene
{
    int meterField = -1;

    MeterCount PartyCount() => NewCount(MeterDialog.Party);
    MeterCount SoloCount() => NewCount(MeterDialog.Solo);

    /// <summary>The server's count for a meter that opens; null on every other server.</summary>
    SnapshotMeterFeed NewCount(MeterDialog dialog)
    {
        if (!ExtendedHost.CountsFights || ExtendedState is not { } state) return null;
        return new(state.SnapshotMeter, ExtendedHost.MeterChoices, dialog, partyBook, key => menuModel.Tables.Common(key))
        {
            Self = MeterSelf,
            Open = id => OpenDamageCount(dialog, id),
        };
    }

    static long MeterSelf() => Net.LiveSession.Instance?.CharacterId ?? PartyFixture.SelfCharacterId;

    void EnterSnapshotMeter()
    {
        meterField = FieldMoves;
        if (ExtendedHost.CountsFights) ExtendedState?.SnapshotMeter.NewField();
    }

    /// <summary>Each frame: the server is told which of the two meters are there, and asked again when it falls silent.</summary>
    void TickSnapshotMeter()
    {
        if (!ExtendedHost.CountsFights || ExtendedState?.SnapshotMeter is not { } book) return;
        if (meterField != FieldMoves)
        {
            meterField = FieldMoves;
            book.NewField();
        }
        // the server counts a meter as open also while only its breakdown shows
        book.Want(MeterDialog.Party, PartyDpsOpen && partyDps.Native != null || DamageCountOpen && damageCount.Dialog == MeterDialog.Party);
        book.Want(MeterDialog.Solo, IndividualDpsOpen && individualDps.Native != null || DamageCountOpen && damageCount.Dialog == MeterDialog.Solo);
        if (DamageCountOpen) damageCount.Tick();
        book.Tick();
    }

    // ---- the window beside them: a member's breakdown and the columns

    DamageCountDialogController damageCount;
    MovieDialog damageCountMovie;
    bool DamageCountOpen => damageCountMovie != null && damageCount?.IsClosed == false;

    /// <summary>At a member's breakdown, or with 0 as it was.</summary>
    void OpenDamageCount(MeterDialog dialog, long member)
    {
        if (DamageCountOpen) { damageCount.Show(dialog, member); return; }
        CloseDamageCountMovie();
        if (!ExtendedHost.CountsFights || ExtendedState is not { } state || !DamageCountDrawn || GuideRefusesOpen(DamageCountDialogController.Name)) return;
        var c = new DamageCountDialogController { Book = state.SnapshotMeter, Choices = ExtendedHost.MeterChoices, Party = partyBook, Self = MeterSelf };
        c.Show(dialog, member);
        c.Unloaded += CloseDamageCountMovie;
        damageCount = c;
        damageCountMovie = NewDamageCountView();
        uiRoot.AddChild(damageCountMovie);
    }

    ProgressLook damageCountLook;
    ProgressLook DamageCountLook() => damageCountLook ??= new(Native.DamageCountCanvas.Movie, Native.DamageCountCanvas.Ask)
    {
        Shown = () => DamageCountOpen ? damageCountMovie : null,
        IsNative = () => damageCount?.Native != null,
        Again = () => { if (DamageCountDrawn) damageCountMovie = damageCountMovie.ReplacedBy(NewDamageCountView); else CloseDamageCountMovie(); },
    };

    /// <summary>It can be drawn: there is no movie to take its place.</summary>
    bool DamageCountDrawn => PagesFor(DamageCountLook()) || BoardArt(DamageCountLook()) != null;

    MovieDialog NewDamageCountView()
    {
        var c = damageCount;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(DamageCountLook(), c, PhoneDamageCountWindow.LayoutWidth,
            () => { var h = new DamageCountWindowHost(c); return (h, (art, image, missing) => new Native.DamageCountCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneDamageCountWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    void CloseDamageCountMovie()
    {
        if (damageCountMovie is not { } m) return;
        damageCountMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    void DamageCountShot()
    {
        long self = MeterSelf();
        offlineExtended.Handle(Ms2.Net.ProtocolProfile.Gms2Extended, MeterSnapshot.Op, SnapshotMeterFixture.Snapshot(MeterDialog.Solo, [self]));
        OpenDamageCount(MeterDialog.Solo, self);
    }
}
