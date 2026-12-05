using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;

namespace Ms2Godot.Net;

// The tomb gem a dead PC's tomb takes its skin from (PC::FUN_14165cac0, pc.cpp:4058-4078).
public partial class LiveSession
{
    static TombGems tombGems;
    bool? gemTombFeature;

    /// <summary>
    /// The tomb build's gem read (pc.cpp:4058-4078) for a PC of the field: feature 0x67 GemTombStone on, the gem equipment's
    /// usable gem of type 5 (FUN_141270740, CanUseItem) and its row of table/itemgemproperty_tomb.xml (CGemTombStone::GetData,
    /// null when the table has none); null without such a gem.
    /// </summary>
    internal TombGems.Worn TombGemOf(int objectId)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        if (gemTombFeature == null)
        {
            try { gemTombFeature = LobbyFeatures.IsEnabledByName(packs, FeatureTable.Names[TombGems.Feature - 1]); }
            catch (System.Exception e) { GD.Print($"live: feature table unavailable ({e.Message})"); gemTombFeature = false; }
        }
        if (gemTombFeature != true) return null;
        int id = World.NpcEmoticons.Live?.WornGemIdSynced(objectId, TombGems.GemType) ?? 0;
        if (id == 0) return null;
        tombGems ??= TombGems.Load(packs);
        var worn = new TombGems.Worn(id, tombGems.Find(id));
        if (LiveCheck) GD.Print($"live: tomb gem {id} of {objectId} row {worn.Data != null}");
        return worn;
    }
}
