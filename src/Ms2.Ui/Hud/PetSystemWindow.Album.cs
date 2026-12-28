namespace Ms2.Ui.Hud;

/// <summary>The album: the groups of pets, the pets of the group in rows and the picked one beside them.</summary>
public sealed partial class PetSystemWindow
{
    public const double GroupX = 301, GroupY = 101, GroupWidth = 123, GroupHigh = 31, GroupHeight = 17 * GroupHigh;
    public const double KindX = 497, KindY = 239, KindStep = 72, KindSize = 60, KindHeight = 5 * KindStep - 12, KindBarX = 853.35;
    public const int KindsInRow = 5;

    public RowList Groups => Lists[0];
    public RowList Kinds => Lists[1];

    void AlbumLists()
    {
        PlaceList(0, GroupX, GroupY, GroupWidth, GroupHeight, GroupX + GroupWidth, GroupY, GroupHeight);
        PlaceList(1, KindX, KindY, KindsInRow * KindStep, KindHeight, KindBarX, KindY, KindHeight);
    }

    int group = -1;
    void MovedAlbum(bool turned)
    {
        Fill(Groups, View.Album.Count, GroupHigh);
        Fill(Kinds, (View.GroupPets.Count + KindsInRow - 1) / KindsInRow, KindStep, KindSize);
        if (turned || group != View.Group) Kinds.Bar.MoveTo(0);
        if (group != View.Group) Groups.Show(View.Group, GroupHigh);
        group = View.Group;
    }

    void LayAlbum(PlaceList into)
    {
        Put(into, PetSpot.Pet, 0, PetX, PetY, PetWidth, PetHeight);
        into.Begin(0);
        for (int i = 0; i < View.Album.Count; i++)
        {
            into.In(i);
            Put(into, PetSpot.Group, i, GroupX, Groups.YOf(i), GroupWidth, GroupHigh, View.Album[i].Id + 1);
        }
        into.Begin(1);
        for (int i = 0; i < View.GroupPets.Count; i++)
        {
            into.In(i / KindsInRow);
            Put(into, PetSpot.Kind, i, KindX + i % KindsInRow * KindStep, Kinds.YOf(i / KindsInRow), KindSize, KindSize, View.GroupPets[i].Pet);
        }
    }

    void ClickAlbum(PlaceHit hit)
    {
        switch ((PetSpot)hit.Part)
        {
            case PetSpot.Group: View.PickGroup(hit.Index); break;
            case PetSpot.Kind: View.PickPet(hit.Index); break;
        }
    }
}
