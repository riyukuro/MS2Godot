using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// basic@property (m_54, a bit set: special 0, hidebeginablelist 1, availablecompletionticket 2, HideWorldMap 3; ParseProperty,
/// questdata.cpp:2801, set in :1296-1306) and basic@account (m_2c, :1289, read back by GetKind: the learning quest table's kind
/// and the quest data table's dependency check). The client tests bit 1 in the quest dialog's beginable list (uiquestdialog.cpp:1675,
/// :1701) and bit 3 in the world map's npc quest lines (uiworldmapdialog.cpp:1210, :1232); no client code tests bits 0 and 2.
/// </summary>
[DataFixture]
public class QuestPropertyAccountDataTests
{
    static QuestData One(string basic)
    {
        var t = new QuestTable("NA", _ => true);
        t.AddQuests(XDocument.Parse($@"<ms2><quest id=""7""><basic {basic}/></quest></ms2>"));
        return t.Quest(7);
    }

    [Test]
    public void EachPropertyNameIsItsOwnBit()
    {
        var q = One(@"property=""special, HideBeginableList ,availablecompletionticket,HIDEWORLDMAP,nothing""");
        Assert.That((q.Special, q.HideBeginableList, q.AvailableCompletionTicket, q.HideWorldMap), Is.EqualTo((true, true, true, true)));
        Assert.That(q.Properties, Is.EqualTo(0b1111));
        var one = One(@"property=""HideWorldMap""");
        Assert.That((one.Special, one.HideBeginableList, one.AvailableCompletionTicket, one.HideWorldMap), Is.EqualTo((false, false, false, true)));
        var none = One("");
        Assert.That((none.Special, none.HideBeginableList, none.AvailableCompletionTicket, none.HideWorldMap), Is.EqualTo((false, false, false, false)));
    }

    [Test]
    [GameData]
    public void EveryPropertyAndAccountRowOfTheDataIsRead()
    {
        var packs = new PackSet(DataSets.Dir());
        var (table, rows) = QuestSweep.Load(packs);
        var names = new[] { "special", "hidebeginablelist", "availablecompletionticket", "hideworldmap" };
        var perBit = new int[4];
        int withProperty = 0, accounts = 0, withAccount = 0;
        var bad = new List<string>();
        foreach (var (id, row) in rows)
        {
            if (table.Quest(id) is not { } q) continue;
            var basic = row.Element("basic");
            string prop = (string)basic?.Attribute("property");
            int want = 0;
            foreach (var token in (prop ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int bit = Array.IndexOf(names, token.Trim().ToLowerInvariant());
                if (bit >= 0) want |= 1 << bit;
            }
            if (q.Properties != want) bad.Add($"{id} property {q.Properties} != {want}");
            if (prop != null) withProperty++;
            for (int b = 0; b < 4; b++) if ((want & (1 << b)) != 0) perBit[b]++;
            string acct = (string)basic?.Attribute("account");
            bool wantAccount = acct != null && (int.TryParse(acct, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
                ? n != 0 : acct.ToLowerInvariant() is "true" or "yes");
            if (q.Account != wantAccount) bad.Add($"{id} account {q.Account} != {wantAccount}");
            if (acct != null) withAccount++;
            if (q.Account) accounts++;
        }
        TestContext.WriteLine($"{DataSets.Name}: {rows.Count} rows, {withProperty} with property (special {perBit[0]}, hidebeginablelist {perBit[1]}, "
            + $"availablecompletionticket {perBit[2]}, HideWorldMap {perBit[3]}), {withAccount} with account, {accounts} account quests");
        Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(8)));
        Assert.That(withProperty, Is.GreaterThan(0));
        Assert.That(accounts, Is.GreaterThan(0));
    }
}
