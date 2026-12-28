using System.Text;
using Ms2.Formats.Cache;

namespace Ms2.Formats.World;

/// <summary>
/// The talk scripts of all npcs (or quests) by their id, packed: a field asks for those of the few npcs in it, and all of them open
/// were 7 MB in small objects. A talk that is asked for is opened, some microseconds, and is the same object for as long as somebody
/// holds a part of it; the last <see cref="Recent"/> stay open, so what an npc says again and again is opened once. Any thread.
/// </summary>
sealed class PackedScripts
{
    /// <summary>About the npcs of a town.</summary>
    const int Recent = 64;

    readonly int[] ids;         // in order
    readonly int[] starts;      // ids.Length + 1 places in the bytes
    readonly BlockBytes bytes;
    readonly Dictionary<int, WeakReference<NpcScriptTable.Npc>> open = new();   // locked
    readonly NpcScriptTable.Npc[] recent = new NpcScriptTable.Npc[Recent];
    int next;

    public PackedScripts(IEnumerable<NpcScriptTable.Npc> all)
    {
        var npcs = all.OrderBy(n => n.Id).ToArray();
        ids = Array.ConvertAll(npcs, n => n.Id);
        starts = new int[npcs.Length + 1];
        using var to = new MemoryStream();
        using (var w = new BinaryWriter(to, Encoding.UTF8, true))
            for (int i = 0; i < npcs.Length; i++)
            {
                Write(w, npcs[i]);
                starts[i + 1] = (int)to.Position;
            }
        bytes = BlockBytes.Of(to.GetBuffer().AsSpan(0, (int)to.Length));
    }

    public int Count => ids.Length;
    public IReadOnlyList<int> Ids => ids;
    /// <summary>The place of an id among the <see cref="Ids"/>, negative without one.</summary>
    public int IndexOf(int id) => Array.BinarySearch(ids, id);
    /// <summary>The bytes held for the scripts, and those of the scripts (tests).</summary>
    internal (long Held, long Whole) Size => (bytes.Held, bytes.Length);

    public NpcScriptTable.Npc Get(int id)
    {
        int i = IndexOf(id);
        if (i < 0) return null;
        lock (open)
        {
            foreach (var n in recent) if (n != null && n.Id == id) return n;
            var npc = Opened(i);
            recent[next] = npc;
            next = (next + 1) % Recent;
            return npc;
        }
    }

    /// <summary>Every one, opened as it is reached and not kept.</summary>
    public IEnumerable<NpcScriptTable.Npc> All()
    {
        for (int i = 0; i < ids.Length; i++)
        {
            NpcScriptTable.Npc npc;
            lock (open) npc = Opened(i);
            yield return npc;
        }
    }

    // under the lock
    NpcScriptTable.Npc Opened(int i)
    {
        if (open.TryGetValue(ids[i], out var there) && there.TryGetTarget(out var npc)) return npc;
        var part = new byte[starts[i + 1] - starts[i]];
        bytes.Read(starts[i], part);
        using var r = new BinaryReader(new MemoryStream(part), Encoding.UTF8);
        npc = Read(r, ids[i]);
        if (there != null) there.SetTarget(npc); else open[ids[i]] = new(npc);
        return npc;
    }

    // ---- the form

    static void Text(BinaryWriter w, string s) { w.Write(s != null); if (s != null) w.Write(s); }
    static string Text(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;

    static void Numbers(BinaryWriter w, int[] a) { w.Write7BitEncodedInt(a.Length); foreach (int v in a) w.Write7BitEncodedInt(v); }
    static int[] Numbers(BinaryReader r)
    {
        int n = r.Read7BitEncodedInt();
        if (n == 0) return [];
        var a = new int[n];
        for (int i = 0; i < n; i++) a[i] = r.Read7BitEncodedInt();
        return a;
    }

    static void Write(BinaryWriter w, NpcScriptTable.Npc npc)
    {
        w.Write7BitEncodedInt(npc.MonologuesFrom);
        w.Write7BitEncodedInt(npc.Scripts.Count);
        foreach (var s in npc.Scripts)
        {
            Text(w, s.Kind); w.Write7BitEncodedInt(s.Id); w.Write(s.RandomPick); Text(w, s.Tag); w.Write7BitEncodedInt(s.QuestId);
            w.Write7BitEncodedInt(s.PopupState); w.Write7BitEncodedInt(s.PopupProp); Numbers(w, s.GotoConditionTalkIds);
            w.Write7BitEncodedInt(s.Contents.Count);
            foreach (var c in s.Contents)
            {
                Text(w, c.Text); Text(w, c.VoiceId); Text(w, c.Illust); w.Write(c.HadDistractors); w.Write(c.OpenTalkReward);
                w.Write7BitEncodedInt(c.ButtonSet); w.Write7BitEncodedInt(c.FunctionId); w.Write7BitEncodedInt(c.OtherNpcTalk);
                w.Write7BitEncodedInt(c.SpeakerNpc); w.Write7BitEncodedInt(c.Redirect); w.Write7BitEncodedInt(c.MyTalk);
                Text(w, c.LeftIllust); Text(w, c.RightIllust); Text(w, c.SpeakerIllust); Text(w, c.ImagePlate); Text(w, c.Movie);
                Text(w, c.ScreenEffectMovie); Text(w, c.ScreenEffectAction); w.Write7BitEncodedInt(c.ScreenEffectValue); w.Write7BitEncodedInt(c.QuestId);
                w.Write7BitEncodedInt(c.Distractors.Count);
                foreach (var (text, go) in c.Distractors) { Text(w, text); Numbers(w, go); }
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
                Kind = Text(r), Id = r.Read7BitEncodedInt(), RandomPick = r.ReadBoolean(), Tag = Text(r), QuestId = r.Read7BitEncodedInt(),
                PopupState = r.Read7BitEncodedInt(), PopupProp = r.Read7BitEncodedInt(), GotoConditionTalkIds = Numbers(r), Of = npc,
            };
            int contents = r.Read7BitEncodedInt();
            s.Contents = new(contents);
            while (contents-- > 0)
            {
                var c = new NpcScriptTable.Content
                {
                    Text = Text(r), VoiceId = Text(r), Illust = Text(r), HadDistractors = r.ReadBoolean(), OpenTalkReward = r.ReadBoolean(),
                    ButtonSet = r.Read7BitEncodedInt(), FunctionId = r.Read7BitEncodedInt(), OtherNpcTalk = r.Read7BitEncodedInt(),
                    SpeakerNpc = r.Read7BitEncodedInt(), Redirect = r.Read7BitEncodedInt(), MyTalk = r.Read7BitEncodedInt(),
                    LeftIllust = Text(r), RightIllust = Text(r), SpeakerIllust = Text(r), ImagePlate = Text(r), Movie = Text(r),
                    ScreenEffectMovie = Text(r), ScreenEffectAction = Text(r), ScreenEffectValue = r.Read7BitEncodedInt(), QuestId = r.Read7BitEncodedInt(),
                };
                int choices = r.Read7BitEncodedInt();
                if (choices > 0) c.Distractors = new(choices);
                while (choices-- > 0) c.Distractors.Add((Text(r), Numbers(r)));
                s.Contents.Add(c);
            }
            npc.Scripts.Add(s);
        }
        return npc;
    }
}
