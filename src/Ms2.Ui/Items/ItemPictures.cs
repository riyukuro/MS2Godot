using Ms2.Formats.Pack;

namespace Ms2.Ui.Items;

/// <summary>
/// The picture of an item whose own file the game's files lack. Some 600 rows of the KMS data and 750 of the global one name a file
/// that no archive holds; most are items a player never gets, but mounts, furniture and gear are among them. In this order:
/// the file the row names (also in the folder of the data's region, "item/icon/na/", as the client's read finds it); the file of the
/// item's own number (the row 70300080 names "0", its picture is 70300080.png); the same file name in another folder of the item
/// icons; the plain hexagon an item without data gets (<see cref="ItemData.StandInIcon"/>). A file of that name outside
/// item/icon is another thing's picture (the potion 20000571 and the skill 20000571) and is not taken.
/// </summary>
sealed class ItemPictures(PackSet packs)
{
    const string Archive = "Resource/Image", Root = "./Data/Resource/Image/", Folder = "item/icon/";
    string region;

    /// <summary>The path to show for the item; <paramref name="path"/> itself when its file is there.</summary>
    public string PathFor(int id, string path)
    {
        try
        {
            string entry = ChatEmoticons.ChatEmoticonTable.ResourceImageEntry(path);
            if (Has(entry)) return path;
            string own = $"{Folder}{id}.png";
            if (Has(own)) return Root + own;
            // the archive's first file of that name: a later one is not looked for
            string named = packs.FindByFileName(Archive, entry[(entry.LastIndexOf('/') + 1)..])?.Replace('\\', '/');
            if (named != null && named.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) return Root + named;
            string plain = $"{Folder}{ItemData.StandInIcon}.png";
            return Has(plain) ? Root + plain : path;
        }
        // an image archive that is missing or does not read: the path as the client has it
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { return path; }
    }

    bool Has(string entry) =>
        TablePath.ResolveEntry(e => packs.Exists(Archive, e), entry, region ??= TablePath.Region(e => packs.Exists("Xml", e))) != null;
}
