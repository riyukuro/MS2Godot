using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The field rewards window (<see cref="RewardDashboardDialogController"/>) over the session's <see cref="FieldRewardBook"/>, toggled by the
/// game menu entry an extended server's data has. Data without its movie has no entry, nor has any data on a server that is not an extended
/// one (<see cref="FieldRewardsOffered"/>); a toggle there does nothing.
/// </summary>
public partial class HudScene
{
    RewardDashboardDialogController fieldRewards;
    MovieDialog fieldRewardsMovie;
    static readonly FieldRewardBook offlineFieldRewards = new();

    bool FieldRewardsOpen => fieldRewardsMovie != null && fieldRewards?.IsClosed == false;

    /// <summary>The entry's lock on the server: offline, or on an extended server's game connection.</summary>
    internal static bool FieldRewardsOffered() => RewardDashboardDialogController.Offered(Ms2Godot.Net.LiveSession.Instance?.ExtendedServer);

    /// <summary>Whether the data has the window's movie, whose pictures the own window shows too.</summary>
    bool FieldRewardsThere => Native.FieldRewardsCanvas.In(assets);

    PlainLook<RewardDashboardDialogController, FieldRewardsModel> fieldRewardsLook;
    PlainLook<RewardDashboardDialogController, FieldRewardsModel> FieldRewardsLook() => fieldRewardsLook ??= Row(new PlainLook<RewardDashboardDialogController, FieldRewardsModel>(Native.FieldRewardsCanvas.Movie, Native.FieldRewardsCanvas.Ask)
    {
        Model = () => hudModel,
        Desktop = static (c, _) => new FieldRewardsWindowHost(c),
        Pages = static kit => new PhoneFieldRewardsWindow(kit),
        Draws = (host, art, image, missing) => new Native.FieldRewardsCanvas((FieldRewardsWindowHost)host, assets, art, image, missing),
    }, () => (fieldRewards, fieldRewardsMovie), m => fieldRewardsMovie = m);

    /// <summary>The time left goes on in the own window; the movie counts by itself.</summary>
    void TickFieldRewards()
    {
        if (FieldRewardsOpen) fieldRewards.Tick();
    }

    void ToggleFieldRewards()
    {
        if (FieldRewardsOpen) fieldRewards.Close();
        else if (FieldRewardsOffered()) OpenFieldRewards();
    }

    void OpenFieldRewards()
    {
        if (!FieldRewardsThere) return;
        if (fieldRewards == null)
        {
            fieldRewards = new RewardDashboardDialogController { MapLevel = map => WindowTables.WorldMap(assets.Packs, assets.Language)?.FindField((uint)map)?.MapLevel ?? 0 };
            fieldRewards.Unloaded += CloseFieldRewardsMovie;
        }
        fieldRewards.Book = Ms2Godot.Net.LiveSession.Instance?.FieldRewards ?? offlineFieldRewards;
        CloseFieldRewardsMovie();
        fieldRewardsMovie = NewPlainView(FieldRewardsLook(), fieldRewards);
        uiRoot.AddChild(fieldRewardsMovie);
    }

    /// <summary>The offline shot's rewards: up to two maps of each level band of the data, each with the fixture bag's items.</summary>
    void FieldRewardsShot()
    {
        var m = new Ms2.Net.Packets.FieldRewardMessage { Kind = Ms2.Net.Packets.FieldRewardMessage.Snapshot, Rotation = 1, SecondsLeft = 5400, NextRefillSeconds = 1500, Refills = 4, Refilled = 2 };
        var items = Ms2.Ui.UiFixture.InventoryItems();
        var world = WindowTables.WorldMap(assets.Packs, assets.Language);
        foreach (var band in world.Search.Keys.Where(k => world.FindField(k)?.MapLevel > 0).GroupBy(k => RewardDashboardDialogController.Band(world.FindField(k).MapLevel)))
            foreach (uint map in band.Take(2))
            {
                var f = new Ms2.Net.Packets.FieldRewardField { MapId = (int)map, DropsLeft = 40 };
                for (int i = 0; i < items.Count && i < 7; i++) f.Items.Add(new(items[i].Id, items[i].Rarity, 3 + 7 * i, 0));
                m.Fields.Add(f);
            }
        offlineFieldRewards.Apply(m);
        ToggleFieldRewards();
    }

    void CloseFieldRewardsMovie()
    {
        if (fieldRewardsMovie is not { } m) return;
        fieldRewardsMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }
}
