using System.Xml.Linq;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui;

/// <summary>
/// CUserConditionEventData (commonfiles/userconditioneventdata.cpp): Table/userConditionEvent.xml (GetXmlPath, the locale folder
/// first), &lt;ms2&gt;&lt;event id gameEventID&gt;, each with an optional &lt;condition&gt;, &lt;notify&gt; and &lt;mail&gt;. The rows go into a map by
/// id (SetAt: a later row with the same id wins). Public fields: the table is kept in the tables cache.
/// STILL-OPEN: CConditionCommonData::Validate (conditionutil.cpp, @0x14029edc0) also refuses a user_find (287) condition whose target is
/// not a dict of the allowed keys; that parser is not ported (as in the achievements), and no row of either data set uses user_find.
/// </summary>
public sealed class UserConditionEventTable
{
    /// <summary>Unk_UceAttachment (@0x1408d3470): job 0, item 0, rank 1, count 0 until read.</summary>
    public sealed class Attachment
    {
        public int Job;
        public uint ItemId;
        public int Rank = 1;
        public uint Count;
    }

    /// <summary>Unk_UceNotify (@0x1408d35b0): the system mail popup's preview, flag, description key and argument, rewards.</summary>
    public sealed class Notify
    {
        public int UseNotify;
        public int Preview;
        public string DescKey = "";
        public string DescArg = "";
        public List<Attachment> Attachments = new();
    }

    /// <summary>Unk_UceMail (@0x1408d3550): the system mail's flag, context, meso, merat and attachments.</summary>
    public sealed class Mail
    {
        public int UseMail;
        public int Context;
        public long Meso;
        public long Merat;
        public List<Attachment> Attachments = new();
    }

    /// <summary>One CUserConditionEventData row.</summary>
    public sealed class Row
    {
        public int Id;
        public int GameEventId;
        public Notify Notify = new();
        public Mail Mail = new();

        /// <summary>UISystemMailNotifyDialog::ShowMail (@0x1412a5570): the notify attachments for job 0 or the player's job group, in order.</summary>
        public List<Attachment> RewardsForJob(int jobGroup)
        {
            var list = new List<Attachment>();
            foreach (var a in Notify.Attachments)
                if (a.Job == 0 || a.Job == jobGroup) list.Add(a);
            return list;
        }
    }

    /// <summary>s_events, by id.</summary>
    public Dictionary<int, Row> Rows = new();

    /// <summary>GetEvent (@0x1408d3090): null for id 0 or an id without a row.</summary>
    public Row Get(int id) => id != 0 && Rows.TryGetValue(id, out var r) ? r : null;

    /// <summary>CUserConditionEventData::Load (@0x1408d2640, userconditioneventdata.cpp:100): no document or no &lt;ms2&gt; leaves the map
    /// empty; a row whose &lt;condition&gt; fails CConditionCommonData::Load (conditionutil.cpp:322, an unknown type) is skipped. Every
    /// attachment is kept (CItemOptionTable::FUN_1405f5e90 returns 1).</summary>
    public static UserConditionEventTable Read(XDocument doc)
    {
        var t = new UserConditionEventTable();
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return t;
        foreach (var e in root.Elements("event"))
        {
            var row = new Row();
            ItemData.Int(e, "id", ref row.Id);
            ItemData.Int(e, "gameEventID", ref row.GameEventId);
            if (e.Element("condition") is { } cond && ConditionTypes.FromName((string)cond.Attribute("type") ?? "") == 0) continue;
            if (e.Element("notify") is { } n)
            {
                ItemData.Int(n, "preview", ref row.Notify.Preview);
                ItemData.Int(n, "useNotify", ref row.Notify.UseNotify);
                row.Notify.DescKey = (string)n.Attribute("descKey") ?? "";
                row.Notify.DescArg = (string)n.Attribute("descArg") ?? "";
                ReadAttachments(n, row.Notify.Attachments);
            }
            if (e.Element("mail") is { } m)
            {
                ItemData.Int(m, "context", ref row.Mail.Context);
                ItemData.Int(m, "useMail", ref row.Mail.UseMail);
                Long(m, "meso", ref row.Mail.Meso);
                Long(m, "merat", ref row.Mail.Merat);
                ReadAttachments(m, row.Mail.Attachments);
            }
            t.Rows[row.Id] = row;
        }
        return t;
    }

    static void ReadAttachments(XElement parent, List<Attachment> into)
    {
        foreach (var a in parent.Elements("attachment"))
        {
            var at = new Attachment();
            ItemData.Int(a, "job", ref at.Job);
            if (ItemData.Unsigned(a, "itemID", out uint item)) at.ItemId = item;
            ItemData.Int(a, "itemRank", ref at.Rank);              // Unk_ReadRank (@0x14015f500): set only when read
            if (ItemData.Unsigned(a, "itemCount", out uint count)) at.Count = count;
            into.Add(at);
        }
    }

    // XmlGetAttr(__int64&) (@0x1408732e0): a missing or unreadable attribute leaves the value
    static void Long(XElement e, string name, ref long v)
    {
        if ((string)e.Attribute(name) is { } s && ItemData.TryScanInt(s, out long n)) v = n;
    }
}
