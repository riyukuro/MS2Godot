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
        book.Want(MeterDialog.Party, PartyDpsOpen && partyDps.Native != null);
        book.Want(MeterDialog.Solo, IndividualDpsOpen && individualDps.Native != null);
        book.Tick();
    }
}
