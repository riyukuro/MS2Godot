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
        int id = GemTombOn ? World.NpcEmoticons.Live?.WornGemIdSynced(objectId, TombGems.GemType) ?? 0 : 0;
        if (id == 0) return null;
        var worn = new TombGems.Worn(id, TombGemRow(id));
        if (LiveCheck) GD.Print($"live: tomb gem {id} of {objectId} row {worn.Data != null}");
        return worn;
    }

    /// <summary>The own tomb gem's row as the character's data has the gem, for what is made ready before the field knows the own PC's
    /// gems (null without one). Whether the PC may use it is not asked.</summary>
    internal TombGems.Gem OwnTombGemWorn()
    {
        if (Me.Gems is { } gems && GemTombOn)
            foreach (var g in gems)
                if (g.GemType == TombGems.GemType) return TombGemRow(g.GemId);
        return null;
    }

    static TombGems.Gem TombGemRow(int id) => (tombGems ??= TombGems.Load(PackSet.Shared(Settings.DataDir))).Find(id);

    /// <summary>Feature 0x67 GemTombStone.</summary>
    bool GemTombOn
    {
        get
        {
            if (gemTombFeature == null)
            {
                try { gemTombFeature = LobbyFeatures.IsEnabledByName(PackSet.Shared(Settings.DataDir), FeatureTable.Names[TombGems.Feature - 1]); }
                catch (System.Exception e) { GD.Print($"live: feature table unavailable ({e.Message})"); gemTombFeature = false; }
            }
            return gemTombFeature == true;
        }
    }
}
