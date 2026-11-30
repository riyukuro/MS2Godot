using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The name and title of every npc row are what the npcName and npcTitle string tables give (FUN_1401aa6a0,
/// arcademaindata.cpp:60-73, which reads the client's string table, stringtable.cpp:1076-1106): rows the data does not offer
/// (locale, feature) or that have no text are not kept, a placeholder takes the next language's text, and an empty row of the
/// first language does not hide a later language's text. The field name tags and the level up guide read these two fields.
/// </summary>
public class NpcTableNamesTests
{
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryRowNameAndTitleIsTheStringTablesText(string env)
    {
        var dir = Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var strings = new GameStrings(packs, "en");
        var names = strings.Table("npcname", "name");
        var titles = strings.Table("npctitle", "name");
        var table = new NpcTable(packs, "en");
        var bad = new List<string>();
        int rows = 0, named = 0, titled = 0;
        foreach (var row in table.Rows)
        {
            rows++;
            string key = row.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string name = names.GetValueOrDefault(key), title = titles.GetValueOrDefault(key);
            if (name != null) named++;
            if (title != null) titled++;
            if (row.Name != name) bad.Add($"name {row.Id}: \"{row.Name}\" vs \"{name}\"");
            if (row.Title != title) bad.Add($"title {row.Id}: \"{row.Title}\" vs \"{title}\"");
        }
        TestContext.Out.WriteLine($"{env}: {rows} rows, {named} with a name, {titled} with a title, {bad.Count} differences");
        Assert.That(rows, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(10)));
    }
}
