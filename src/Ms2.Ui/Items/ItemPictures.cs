using Ms2.Formats.Pack;

namespace Ms2.Ui.Items;

/// <summary>
/// The picture of an item whose own file the game's files lack. Some 600 rows of the KMS data and 750 of the global one name a file
/// that no archive holds; most are items a player never gets, but mounts, furniture and gear are among them. In this order:
/// the file the row names (also in the folder of the data's region, "item/icon/na/", as the client's read finds it); the file of the
/// item's own number (the row 70300080 names "0", its picture is 70300080.png); the plain hexagon an item without data gets
/// (<see cref="ItemData.StandInIcon"/>). A file of the same name in another folder is another thing's picture and is not taken: the skin rows 1,
/// 2 and 10100001 name "customize/50600001", and item/icon/50600001.png is a mount; the tombstones 70500016 and 70500020 have a
/// wide preview in item/icon/etcpreview, the same for both; and a skill can have a potion's number (20000571).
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
            string plain = $"{Folder}{ItemData.StandInIcon}.png";
            return Has(plain) ? Root + plain : path;
        }
        // an image archive that is missing or does not read: the path as the client has it
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { return path; }
    }

    bool Has(string entry) =>
        TablePath.ResolveEntry(e => packs.Exists(Archive, e), entry, region ??= TablePath.Region(e => packs.Exists("Xml", e))) != null;
}
