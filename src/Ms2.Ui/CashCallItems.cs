namespace Ms2.Ui;

/// <summary>What the cash call item checks read of the own pc, the open dialogs and the field's rules
/// (CCashCallManager::FUN_140b03590 / FUN_140b03980 / FUN_140b03d70, cashcallmanager.cpp:155-292).</summary>
public struct CashCallItemFacts
{
    /// <summary>WorldService::GetLocalPlayer != null; IsDead; IsRiding.</summary>
    public bool HasPlayer, Dead, Riding;
    /// <summary>GetCurStateId of the own pc.</summary>
    public int StateId;
    /// <summary>PC::FUN_141661aa0 (pc.cpp:2041): m_n10ec, the death penalty count RevivalConfirm sets (scenestategame.cpp:7364).</summary>
    public int PenaltyCount;
    /// <summary>CFieldData::IsCashCallMedicAllowed (@0x140375410, fielddata.cpp:805): &lt;cashCall cashCallMedicProhibit&gt; is off.</summary>
    public bool MedicAllowed;
    /// <summary>CFieldData::IsCashCallMarketAllowed (@0x140375450, fielddata.cpp:808): &lt;cashCall cashCallMarketProhibit&gt; is off.</summary>
    public bool MarketAllowed;
    /// <summary>CUIService::IsDialogOpen of the item's own dialog: the black market 0x4e97 (market call) or the store 0x4e47 (bank call).</summary>
    public bool DialogOpen;
    /// <summary>MyPC::FUN_141527160(0x2a): the own pc can enter StateCashCall.</summary>
    public bool CanEnterCashCall;
}

/// <summary>
/// The three cash call items that open a service where the player stands: the field medic (CallMedic, @0x140d24da0, kind 5),
/// the black market (CallBlackMarket, @0x140d24d30, kind 4) and the bank (OpenBank, @0x140d24cc0, kind 6). Each ends in
/// CCashCallManager's check list, which shows a common string and refuses, or starts StateCashCall (a rider rides off first).
/// The item function itself returns 1 whatever the checks said.
/// </summary>
public static class CashCallItems
{
    /// <summary>StateCashCallData m_nCallType of the three items (cashcallmanager.cpp:180, :228, :269).</summary>
    public const int KindMarket = 4, KindMedic = 5, KindBank = 6;

    /// <summary>The ui class ids of the dialogs the market and bank calls refuse beside (cashcallmanager.cpp:205, :253).</summary>
    public const int BlackMarketDialogId = 0x4e97, StoreDialogId = 0x4e47;

    /// <summary>StateTaxiCall and StateCashCall: a call already runs (cashcallmanager.cpp:165, :216, :262).</summary>
    const int StateTaxiCall = 0x25, StateCashCall = CashCall.StateId;

    /// <summary>The medic call's common strings (FUN_140d73bc0(id, 0, 0, "")): 0x94 the field prohibits it, 0x95 the player is dead
    /// or in a call, 0x96 no death penalty to clear, 0x97 the state cannot start a call.</summary>
    public const int MedicProhibitNotice = 0x94, MedicNowNotice = 0x95, MedicNoPenaltyNotice = 0x96, MedicPlaceNotice = 0x97;

    /// <summary>The black market call's: 0x99 the field prohibits it, 0x9a dead or in a call, 0x9b the state, 0x9c the market is open.</summary>
    public const int MarketProhibitNotice = 0x99, MarketNowNotice = 0x9a, MarketPlaceNotice = 0x9b, MarketOpenNotice = 0x9c;

    /// <summary>The bank call's: 0x9d dead or in a call, 0x9e the store is open, 0x9f the state. No field rule applies.</summary>
    public const int BankNowNotice = 0x9d, BankOpenNotice = 0x9e, BankPlaceNotice = 0x9f;

    /// <summary>What a call item start does.</summary>
    public enum Outcome
    {
        /// <summary>A check refused: <c>notice</c> is shown when not 0 (no player: nothing shown).</summary>
        Refused,
        /// <summary>vfunc_59(0x2a, StateCashCallData(kind, item, 0)).</summary>
        Call,
        /// <summary>Riding: SendRequestRideMode1(RideOffActionCashCall with the kind and item); the answer starts the state.</summary>
        RideOff,
    }

    /// <summary>The medic call (FUN_140b03590, cashcallmanager.cpp:155-201): dead or in a call 0x95; no death penalty 0x96; the
    /// field's medic prohibit 0x94; then a rider rides off, anyone else needs FUN_141527160(0x2a) (else 0x97).</summary>
    public static Outcome Medic(in CashCallItemFacts f, out int notice)
    {
        notice = 0;
        if (!f.HasPlayer) return Outcome.Refused;
        if (f.Dead || InCall(f)) { notice = MedicNowNotice; return Outcome.Refused; }
        if (f.PenaltyCount <= 0) { notice = MedicNoPenaltyNotice; return Outcome.Refused; }
        if (!f.MedicAllowed) { notice = MedicProhibitNotice; return Outcome.Refused; }
        return Enter(f, MedicPlaceNotice, out notice);
    }

    /// <summary>The black market call (FUN_140b03980, cashcallmanager.cpp:203-249): the black market dialog open 0x9c; dead or in a
    /// call 0x9a; the field's market prohibit 0x99; then the ride off, or FUN_141527160(0x2a) (else 0x9b).</summary>
    public static Outcome BlackMarket(in CashCallItemFacts f, out int notice)
    {
        notice = 0;
        if (f.DialogOpen) { notice = MarketOpenNotice; return Outcome.Refused; }
        if (!f.HasPlayer) return Outcome.Refused;
        if (f.Dead || InCall(f)) { notice = MarketNowNotice; return Outcome.Refused; }
        if (!f.MarketAllowed) { notice = MarketProhibitNotice; return Outcome.Refused; }
        return Enter(f, MarketPlaceNotice, out notice);
    }

    /// <summary>The bank call (FUN_140b03d70, cashcallmanager.cpp:251-292): the store dialog open 0x9e; dead or in a call 0x9d;
    /// then the ride off, or FUN_141527160(0x2a) (else 0x9f). The field's rules are not read.</summary>
    public static Outcome Bank(in CashCallItemFacts f, out int notice)
    {
        notice = 0;
        if (f.DialogOpen) { notice = BankOpenNotice; return Outcome.Refused; }
        if (!f.HasPlayer) return Outcome.Refused;
        if (f.Dead || InCall(f)) { notice = BankNowNotice; return Outcome.Refused; }
        return Enter(f, BankPlaceNotice, out notice);
    }

    /// <summary>The item function's check for <paramref name="function"/> (CallMedic, CallBlackMarket, OpenBank); false for any other.</summary>
    public static bool Check(string function, in CashCallItemFacts f, out Outcome outcome, out int notice)
    {
        notice = 0;
        outcome = Outcome.Refused;
        switch (function)
        {
            case "CallMedic": outcome = Medic(f, out notice); return true;
            case "CallBlackMarket": outcome = BlackMarket(f, out notice); return true;
            case "OpenBank": outcome = Bank(f, out notice); return true;
            default: return false;
        }
    }

    /// <summary>Whether <paramref name="function"/> is one of the three call items.</summary>
    public static bool IsCallItem(string function) => function is "CallMedic" or "CallBlackMarket" or "OpenBank";

    static bool InCall(in CashCallItemFacts f) => f.StateId == StateTaxiCall || f.StateId == StateCashCall;

    static Outcome Enter(in CashCallItemFacts f, int placeNotice, out int notice)
    {
        notice = 0;
        if (f.Riding) return Outcome.RideOff;
        if (!f.CanEnterCashCall) { notice = placeNotice; return Outcome.Refused; }
        return Outcome.Call;
    }
}
