using Ms2.Formats.Cache;

namespace Ms2.Formats.World;

/// <summary>
/// The form in which the talk scripts of all npcs (or quests) are held packed (<see cref="PackedRecords{T}"/>): open they were 7 MB in
/// small objects. Who holds a part of a talk holds all of the npc's (<see cref="NpcScriptTable.Script.Of"/>), so it stays the same object.
/// </summary>
static class PackedScripts
{
    public static PackedRecords<NpcScriptTable.Npc> Of(IEnumerable<NpcScriptTable.Npc> all) => new(all.Select(n => (n.Id, n)), Write, Read);

    static void Write(BinaryWriter w, NpcScriptTable.Npc npc)
    {
        w.Write7BitEncodedInt(npc.MonologuesFrom);
        w.Write7BitEncodedInt(npc.Scripts.Count);
        foreach (var s in npc.Scripts)
        {
            w.Text(s.Kind); w.Write7BitEncodedInt(s.Id); w.Write(s.RandomPick); w.Text(s.Tag); w.Write7BitEncodedInt(s.QuestId);
            w.Write7BitEncodedInt(s.PopupState); w.Write7BitEncodedInt(s.PopupProp); w.Numbers(s.GotoConditionTalkIds);
            w.Write7BitEncodedInt(s.Contents.Count);
            foreach (var c in s.Contents)
            {
                w.Text(c.Text); w.Text(c.VoiceId); w.Text(c.Illust); w.Write(c.HadDistractors); w.Write(c.OpenTalkReward);
                w.Write7BitEncodedInt(c.ButtonSet); w.Write7BitEncodedInt(c.FunctionId); w.Write7BitEncodedInt(c.OtherNpcTalk);
                w.Write7BitEncodedInt(c.SpeakerNpc); w.Write7BitEncodedInt(c.Redirect); w.Write7BitEncodedInt(c.MyTalk);
                w.Text(c.LeftIllust); w.Text(c.RightIllust); w.Text(c.SpeakerIllust); w.Text(c.ImagePlate); w.Text(c.Movie);
                w.Text(c.ScreenEffectMovie); w.Text(c.ScreenEffectAction); w.Write7BitEncodedInt(c.ScreenEffectValue); w.Write7BitEncodedInt(c.QuestId);
                w.Write7BitEncodedInt(c.Distractors.Count);
                foreach (var (text, go) in c.Distractors) { w.Text(text); w.Numbers(go); }
            }
        }
    }

    static NpcScriptTable.Npc Read(BinaryReader r, int id)
    {
        int from = r.Read7BitEncodedInt(), scripts = r.Read7BitEncodedInt();
        var npc = new NpcScriptTable.Npc { Id = id, MonologuesFrom = from, Scripts = new(scripts) };
        while (scripts-- > 0)
        {
            var s = new NpcScriptTable.Script
            {
                Kind = r.Text(), Id = r.Read7BitEncodedInt(), RandomPick = r.ReadBoolean(), Tag = r.Text(), QuestId = r.Read7BitEncodedInt(),
                PopupState = r.Read7BitEncodedInt(), PopupProp = r.Read7BitEncodedInt(), GotoConditionTalkIds = r.Numbers(), Of = npc,
            };
            int contents = r.Read7BitEncodedInt();
            s.Contents = new(contents);
            while (contents-- > 0)
            {
                var c = new NpcScriptTable.Content
                {
                    Text = r.Text(), VoiceId = r.Text(), Illust = r.Text(), HadDistractors = r.ReadBoolean(), OpenTalkReward = r.ReadBoolean(),
                    ButtonSet = r.Read7BitEncodedInt(), FunctionId = r.Read7BitEncodedInt(), OtherNpcTalk = r.Read7BitEncodedInt(),
                    SpeakerNpc = r.Read7BitEncodedInt(), Redirect = r.Read7BitEncodedInt(), MyTalk = r.Read7BitEncodedInt(),
                    LeftIllust = r.Text(), RightIllust = r.Text(), SpeakerIllust = r.Text(), ImagePlate = r.Text(), Movie = r.Text(),
                    ScreenEffectMovie = r.Text(), ScreenEffectAction = r.Text(), ScreenEffectValue = r.Read7BitEncodedInt(), QuestId = r.Read7BitEncodedInt(),
                };
                int choices = r.Read7BitEncodedInt();
                if (choices > 0) c.Distractors = new(choices);
                while (choices-- > 0) c.Distractors.Add((r.Text(), r.Numbers()));
                s.Contents.Add(c);
            }
            npc.Scripts.Add(s);
        }
        return npc;
    }
}
