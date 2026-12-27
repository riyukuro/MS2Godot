using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>One pet of the album; grade 0 = not caught yet.</summary>
public sealed record PetAlbumRow(uint Pet, string Icon, int Grade);

/// <summary>One group of the album.</summary>
public sealed record PetAlbumGroup(int Id, string Name, IReadOnlyList<PetAlbumRow> Pets);

/// <summary>The album: the pets there are by group, and how many the player has caught.</summary>
public sealed partial class PetSystemView
{
    public IReadOnlyList<PetAlbumGroup> Album { get; private set; } = [];
    public string AlbumTotal { get; private set; } = "";
    /// <summary>The group that is shown, by its place in <see cref="Album"/>.</summary>
    public int Group { get; private set; }
    /// <summary>The pet that is drawn beside the album, 0 = none.</summary>
    public uint AlbumPet { get; private set; }

    public void SetAlbum(IReadOnlyList<PetAlbumGroup> album, string total)
    {
        (Album, AlbumTotal) = (album, total);
        Group = Math.Clamp(Group, 0, Math.Max(0, album.Count - 1));
        Moved(PetChange.Page);
    }

    /// <summary>The page was left: nothing is picked in it any more.</summary>
    public void ClearAlbum() => (Album, AlbumTotal, Group, AlbumPet) = ([], "", 0, 0);

    /// <summary>Shows the group of that number; one the album does not have leaves the group as it is.</summary>
    public void GoToGroup(int id)
    {
        for (int i = 0; i < Album.Count; i++) if (Album[i].Id == id) { PickGroup(i); return; }
    }

    public void PickGroup(int i)
    {
        if (i == Group || (uint)i >= (uint)Album.Count) return;
        Group = i;
        Moved(PetChange.Page);
    }

    public IReadOnlyList<PetAlbumRow> GroupPets => (uint)Group < (uint)Album.Count ? Album[Group].Pets : [];
    public string GroupName => (uint)Group < (uint)Album.Count ? Album[Group].Name : "";

    public void PickPet(int i)
    {
        if (PetTip(i) == null) return;   // a pet without its item: there is nothing to say of it and nothing to draw
        AlbumPet = GroupPets[i].Pet;
        Tell("OnCollectAvatar", (double)AlbumPet);
        Moved(PetChange.Slots);
    }

    /// <summary>What there is to say of a pet of the album.</summary>
    public IDictionary<string, object> PetTip(int i) => (uint)i < (uint)GroupPets.Count ? AlbumTip(GroupPets[i].Pet) : null;
    public Func<uint, IDictionary<string, object>> AlbumTip = static _ => null;
}
