using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// One row of <c>table/serverList.xml</c> (CServerListTable::ServerInfo, serverlisttable.h).
/// </summary>
public sealed record ServerListRow(int Id, string Name, string Icon);

/// <summary>
/// CServerListTable (client/ms2/serverlisttable.cpp:54-79): loads <c>table/serverlist.xml</c> (&lt;server id name icon/&gt;),
/// resolving <c>name</c> through <c>GetStringCommonByKey</c> (empty string when missing).
/// </summary>
public sealed class ServerListTable
{
    public static readonly ServerListTable Empty = new(Array.Empty<ServerListRow>());

    readonly List<ServerListRow> rows;
    readonly Dictionary<int, ServerListRow> byId = new();

    public ServerListTable(IEnumerable<ServerListRow> items)
    {
        rows = items != null ? new List<ServerListRow>(items) : new List<ServerListRow>();
        foreach (var r in rows)
            if (r != null) byId[r.Id] = r;
    }

    public int Count => rows.Count;
    public IReadOnlyList<ServerListRow> Rows => rows;

    /// <summary>CServerListTable::GetServer (@0x140d9b500, serverlisttable.cpp): lookup by server id, null when absent.</summary>
    public ServerListRow GetServer(int id) => byId.TryGetValue(id, out var row) ? row : null;

    /// <summary>CServerListTable::GetFirstServer (@0x140d9b570, serverlisttable.cpp): first entry in table order, null when empty.</summary>
    public ServerListRow GetFirstServer() => rows.Count > 0 ? rows[0] : null;

    /// <summary>UIServerListDialog::BuildServerList (uiserverlistdialog.cpp:475-477): GetServer(id), falling back to GetFirstServer().</summary>
    public ServerListRow GetOrFirst(int id) => GetServer(id) ?? GetFirstServer();

    /// <summary>CServerListTable::Load (@0x140d9b000, serverlisttable.cpp:54-79).</summary>
    public static ServerListTable Parse(XDocument doc, Func<string, string> commonByKey)
    {
        if (doc?.Root == null) return Empty;
        var list = new List<ServerListRow>();
        foreach (var el in doc.Root.Elements("server"))
        {
            if (!int.TryParse((string)el.Attribute("id"), out int id)) continue;
            string nameKey = (string)el.Attribute("name") ?? "";
            string name = nameKey.Length > 0 ? (commonByKey?.Invoke(nameKey) ?? "") : "";
            string icon = (string)el.Attribute("icon") ?? "";
            list.Add(new ServerListRow(id, name, icon));
        }
        return list.Count == 0 ? Empty : new ServerListTable(list);
    }

    public static ServerListTable Load(PackSet packs, Func<string, string> commonByKey) =>
        packs == null || !packs.Exists("Xml", "table/serverlist.xml")
            ? Empty
            : Parse(GameStrings.Parse(packs.Read("Xml", "table/serverlist.xml")), commonByKey);
}
