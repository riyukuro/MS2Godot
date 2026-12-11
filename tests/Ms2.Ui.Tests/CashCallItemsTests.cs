using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The field medic, black market and bank call items: CCashCallManager's check lists (cashcallmanager.cpp:155-292) in the
/// order the client reads them, each refusal's common string, and the field flags the medic and market checks read
/// (CFieldData::IsCashCallMedicAllowed @0x140375410, IsCashCallMarketAllowed @0x140375450) over every field of the data.
/// </summary>
[DataFixture]
public class CashCallItemsTests
{
    /// <summary>A player who can call: alive, idle, on foot, with a death penalty, on a field that allows both calls.</summary>
    static CashCallItemFacts Ok() => new()
    {
        HasPlayer = true, StateId = 1, PenaltyCount = 1, MedicAllowed = true, MarketAllowed = true, CanEnterCashCall = true,
    };

    static (CashCallItems.Outcome, int) Medic(CashCallItemFacts f) => (CashCallItems.Medic(f, out int n), n);
    static (CashCallItems.Outcome, int) Market(CashCallItemFacts f) => (CashCallItems.BlackMarket(f, out int n), n);
    static (CashCallItems.Outcome, int) Bank(CashCallItemFacts f) => (CashCallItems.Bank(f, out int n), n);

    [Test]
    public void AMedicCallOnAnAllowingFieldStartsTheCall()
    {
        Assert.That(Medic(Ok()), Is.EqualTo((CashCallItems.Outcome.Call, 0)));
        var riding = Ok(); riding.Riding = true;
        Assert.That(Medic(riding), Is.EqualTo((CashCallItems.Outcome.RideOff, 0)), "a rider rides off first");
    }

    [Test]
    public void TheMedicCallReadsItsChecksInTheClientsOrder()
    {
        var f = Ok(); f.MedicAllowed = false;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x94)), "the field prohibits the medic");
        f.PenaltyCount = 0;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x96)), "no death penalty shows before the field rule");
        f.Dead = true;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x95)), "dead shows before both");
        f = Ok(); f.StateId = 0x25;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x95)), "a taxi call runs");
        f.StateId = CashCall.StateId;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x95)), "a cash call runs");
        f = Ok(); f.CanEnterCashCall = false;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x97)), "the state cannot start a call");
        f.Riding = true;
        Assert.That(Medic(f), Is.EqualTo((CashCallItems.Outcome.RideOff, 0)), "a rider is not asked for the state");
        Assert.That(Medic(default), Is.EqualTo((CashCallItems.Outcome.Refused, 0)), "no player: refused, nothing shown");
    }

    [Test]
    public void TheMarketCallRefusesTheProhibitingFieldAndAnOpenMarket()
    {
        var f = Ok(); f.MarketAllowed = false;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x99)));
        f.Dead = true;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9a)), "dead shows before the field rule");
        f.DialogOpen = true;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9c)), "the open market shows before everything");
        f = Ok();
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Call, 0)));
        f.PenaltyCount = 0; f.MedicAllowed = false;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Call, 0)), "the medic's rules do not apply");
        f.CanEnterCashCall = false;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9b)));
        f.Riding = true;
        Assert.That(Market(f), Is.EqualTo((CashCallItems.Outcome.RideOff, 0)));
    }

    [Test]
    public void TheBankCallReadsNoFieldRule()
    {
        var f = Ok(); f.MedicAllowed = false; f.MarketAllowed = false; f.PenaltyCount = 0;
        Assert.That(Bank(f), Is.EqualTo((CashCallItems.Outcome.Call, 0)));
        f.DialogOpen = true;
        Assert.That(Bank(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9e)));
        f.Dead = true;
        Assert.That(Bank(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9e)), "the open store shows before dead");
        f.DialogOpen = false;
        Assert.That(Bank(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9d)));
        f = Ok(); f.CanEnterCashCall = false;
        Assert.That(Bank(f), Is.EqualTo((CashCallItems.Outcome.Refused, 0x9f)));
    }

    [Test]
    public void CheckPicksTheItemFunction()
    {
        var f = Ok(); f.MedicAllowed = false; f.MarketAllowed = false;
        Assert.That(CashCallItems.Check("CallMedic", f, out var o, out int n), Is.True);
        Assert.That((o, n), Is.EqualTo((CashCallItems.Outcome.Refused, 0x94)));
        Assert.That(CashCallItems.Check("CallBlackMarket", f, out o, out n), Is.True);
        Assert.That((o, n), Is.EqualTo((CashCallItems.Outcome.Refused, 0x99)));
        Assert.That(CashCallItems.Check("OpenBank", f, out o, out n), Is.True);
        Assert.That((o, n), Is.EqualTo((CashCallItems.Outcome.Call, 0)));
        Assert.That(CashCallItems.Check("RecallGuild", f, out _, out _), Is.False);
        Assert.That(CashCallItems.IsCallItem("CallMedic") && !CashCallItems.IsCallItem("CallAirTaxi"), Is.True);
    }

    /// <summary>
    /// Every field of the data decides the two calls by its own flags: the medic and the market are refused with their field
    /// strings exactly on the fields whose cashCall prohibits them, and the bank, whatever the field says, is not.
    /// </summary>
    [Test, GameData]
    public void EveryFieldOfTheDataDecidesTheCallsByItsFlags()
    {
        using var packs = new PackSet(DataSets.Dir());
        int fields = 0, taxiDep = 0, taxiDest = 0;
        var wrong = new List<string>();
        var medicIds = new List<int>(); var marketIds = new List<int>();
        foreach (var fd in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var f = FieldData.FromEntry(packs, fd);
            if (f == null) continue;
            fields++;
            var facts = Ok();
            facts.MedicAllowed = !f.CashCallMedicProhibit;
            facts.MarketAllowed = !f.CashCallMarketProhibit;
            var (mo, mn) = Medic(facts);
            var (ko, kn) = Market(facts);
            var (bo, bn) = Bank(facts);
            if (f.CashCallMedicProhibit) { medicIds.Add(f.Id); if ((mo, mn) != (CashCallItems.Outcome.Refused, 0x94)) wrong.Add($"{f.Id} medic {mo} {mn}"); }
            else if (mo != CashCallItems.Outcome.Call) wrong.Add($"{f.Id} medic {mo} {mn} on an allowing field");
            if (f.CashCallMarketProhibit) { marketIds.Add(f.Id); if ((ko, kn) != (CashCallItems.Outcome.Refused, 0x99)) wrong.Add($"{f.Id} market {ko} {kn}"); }
            else if (ko != CashCallItems.Outcome.Call) wrong.Add($"{f.Id} market {ko} {kn} on an allowing field");
            if ((bo, bn) != (CashCallItems.Outcome.Call, 0)) wrong.Add($"{f.Id} bank {bo} {bn}");
            if (f.CashTaxiNotDeparture) taxiDep++;
            if (f.CashTaxiNotDestination) taxiDest++;
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {fields} fields; medic prohibited {medicIds.Count}, market prohibited {marketIds.Count}, taxi not departure {taxiDep}, not destination {taxiDest}");
        TestContext.Out.WriteLine("medic prohibited: " + string.Join(" ", medicIds));
        TestContext.Out.WriteLine("market prohibited: " + string.Join(" ", marketIds));
        foreach (var w in wrong) TestContext.Out.WriteLine(w);
        Assert.That(fields, Is.GreaterThan(1000));
        Assert.That(wrong, Is.Empty);
    }
    /// <summary>
    /// Every item of the data whose function is CallMedic, CallBlackMarket or OpenBank starts the call its kind names (4 market, 5 medic,
    /// 6 bank) with the price argument 0, and everything each kind reads is in the data: the common strings the refusals, the cast and
    /// the medic's leave notice show (0x94-0xa0, 0x64c, 0x65a), the vehicle effect keys of the market and the medic, and the
    /// constants the durations come from.
    /// </summary>
    [Test, GameData]
    public void EveryCallItemAndEveryRowTheCallsReadAreInTheData()
    {
        using var packs = new PackSet(DataSets.Dir());
        var items = new Ms2.Ui.Items.ItemDataTable(packs);
        var found = new SortedDictionary<string, List<int>> { ["CallMedic"] = new(), ["CallBlackMarket"] = new(), ["OpenBank"] = new() };
        var wrong = new List<string>();
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            if (items.Get(id) is not { } d || !CashCallItems.IsCallItem(d.FunctionName)) continue;
            found[d.FunctionName].Add(id);
            if (!CashCallItems.Check(d.FunctionName, Ok(), out var outcome, out _) || outcome != CashCallItems.Outcome.Call)
                wrong.Add($"{id} {d.FunctionName}: {outcome}");
        }
        foreach (var (name, ids) in found) TestContext.Out.WriteLine($"{DataSets.Var}: {name}: {ids.Count} items {string.Join(" ", ids)}");
        Assert.That(wrong, Is.Empty);
        Assert.That(found.Values.Sum(l => l.Count), Is.GreaterThan(0), "the data has call items");

        var tables = GameTables.Shared(packs, "en");
        var missing = new List<string>();
        foreach (int id in Enumerable.Range(0x94, 0xa0 - 0x94 + 1).Concat(new[] { CashCallState.CastTextId, CashCallState.BankCastTextId }))
            if (string.IsNullOrEmpty(tables.Common(id))) missing.Add($"common string 0x{id:x}");
        foreach (int kind in new[] { CashCallItems.KindMarket, CashCallItems.KindMedic })
        {
            string key = CashCallState.StationEffectKey(kind);
            string effect = tables.CommonResource(key);
            TestContext.Out.WriteLine($"{DataSets.Var}: kind {kind} {key} = {effect}");
            if (string.IsNullOrEmpty(effect)) missing.Add(key);
        }
        var c = FeatureElements.Constants(packs);
        int Const(string n, int def) => c.Int(n, def);
        foreach (int kind in new[] { CashCallItems.KindMarket, CashCallItems.KindMedic, CashCallItems.KindBank })
        {
            int ms = CashCallState.Duration(kind, Const, true);
            TestContext.Out.WriteLine($"{DataSets.Var}: kind {kind} cast {ms} ms, animation {CashCallState.AnimationName(kind)}");
            if (ms <= 0) missing.Add($"kind {kind} duration {ms}");
        }
        float leave = c.Float("CashCallMedicLeaveDelay", 0f);
        TestContext.Out.WriteLine($"{DataSets.Var}: CashCallMedicLeaveDelay {leave} s, {c.String("CashCallMedicLeaveDelay") ?? "(default)"}");
        Assert.That(leave, Is.GreaterThanOrEqualTo(0f));
        Assert.That(missing, Is.Empty);
    }
}
