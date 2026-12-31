using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Emoticons drawn without their movie show, stand and go as the movie's clips do under the same calls, and take a change of the way
/// they are drawn while they are up.</summary>
[DataFixture]
public class EmoticonSignTests
{
    sealed class Sign : IEmoticonSign
    {
        public bool Visible, Away, Freed;
        public string Name = "";
        public int Opened;
        public float X, Y;
        public void SetVisible(bool visible) => Visible = visible;
        public void Open(string name) { Name = name; Opened++; }
        public void SetAway(bool away) => Away = away;
        public void Place(float x, float y) => (X, Y) = (x, y);
        public void Free() => Freed = true;
    }

    static EmoticonController Load(out UiHost host)
    {
        var c = new EmoticonController { TickMs = () => 10_000 };
        var packs = TestData.Packs(DataSets.Dir());
        var (_, player) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        player.StageW = 1280;
        player.StageH = 720;
        host = new UiHost(player, c, new UiModel(GameTables.Shared(packs, "en")));
        Assert.That(host.Load(), Is.True);
        for (int i = 0; i < 5; i++) player.Tick();
        return c;
    }

    static EmoticonController.Actor Npc(int id, string icon = "", int kind = 0) => new()
        { ObjectId = id, IsNpc = true, ActorAdded = true, NpcKind = kind, NpcId = 11000004, Friendly = 2, Distance = 100, Icon = icon, HasQuests = true };

    static readonly NpcQuestMarks.Mark None = NpcQuestMarks.Mark.None;

    [Test, GameData]
    public void TheyDoWhatTheMoviesClipsDo()
    {
        var movie = Load(out var host);
        var made = new List<Sign>();
        var own = new EmoticonController { TickMs = () => 10_000 };
        own.Make = () => { var s = new Sign(); made.Add(s); return s; };
        var both = new[] { movie, own };
        var at = new Dictionary<int, (float, float, float)?>();
        var actors = new Dictionary<(EmoticonController, int), EmoticonController.Actor>();
        int seen = 0, hidden = 0, away = 0;
        void Do(string what, Action<EmoticonController, Func<int, EmoticonController.Actor>> work)
        {
            foreach (var c in both)
            {
                work(c, id => actors[(c, id)]);
                c.Process(a => at.GetValueOrDefault(a.ObjectId));
            }
            host.Player.Tick();
            Assert.That(own.Entities.Keys, Is.EquivalentTo(movie.Entities.Keys), what);
            foreach (var (id, theirs) in movie.Entities)
            {
                var ours = own.Entities[id];
                var sign = (Sign)ours.Sign;
                var clip = (AsDisplayObject)theirs.Clip;
                Assert.That(ours.Clip, Is.Null, what);
                Assert.That(sign.Freed, Is.False, what);
                Assert.That(sign.Visible, Is.EqualTo(clip.visible), $"{what}: {id} shows");
                Assert.That(ours.Opened, Is.EqualTo(theirs.Opened), $"{what}: {id}'s emoticon");
                if (!clip.visible) { hidden++; continue; }
                seen++;
                if (clip.OffStage) away++;
                Assert.That(sign.Name, Is.EqualTo(theirs.Opened), $"{what}: {id}'s name");
                Assert.That(sign.Away, Is.EqualTo(clip.OffStage), $"{what}: {id} is out of the view");
                Assert.That((sign.X, sign.Y), Is.EqualTo(((float)clip.x, (float)clip.y)), $"{what}: {id}'s place");
            }
        }
        void Spawn(EmoticonController c, EmoticonController.Actor a, NpcQuestMarks.Mark mark) { actors[(c, a.ObjectId)] = a; c.SpawnNpc(a, () => mark); }

        at[1] = (500, 400, 0); at[2] = (700.5f, 300.25f, 12); at[3] = (300, 300, 0); at[4] = (200, 500, -4);
        Do("a shop, a mark, one with neither", (c, _) =>
        {
            Spawn(c, Npc(1, "emoticon_movie_npc_equip"), None);
            Spawn(c, Npc(2), None with { QuestId = 10000000, State = 1 });
            Spawn(c, Npc(3), None);
        });
        Do("a player's card", (c, _) => c.ShowKind(actors[(c, 4)] = new() { ObjectId = 4, IsPc = true, ActorAdded = true, Distance = 10 }, 3, MicroGameRpsState.MovieOf(1)));
        Do("the mark is done", (c, of) => { of(2).QuestDirty = true; c.NpcTick(of(2), () => None with { QuestId = 10000000, State = 2 }); });
        at[1] = (3000, 400, 0);
        Do("the shop beside the view", (_, _) => { });
        at[1] = null;
        Do("the shop behind the camera", (_, _) => { });
        at[1] = (510, 410, 0);
        Do("the shop is back", (_, _) => { });
        Do("a scene hides them", (c, _) => c.SceneHidesEmoticons = () => true);
        Do("the scene is over", (c, _) => c.SceneHidesEmoticons = () => false);
        Do("the card goes", (c, of) => c.StopActor(of(4)));
        Do("no mark any more", (c, of) => { of(2).QuestDirty = true; c.NpcTick(of(2), () => None); });
        Do("a feeling in a talk", (c, of) => c.SetNpcNameTag(of(3), "Emo_angry.swf"));
        Do("another one", (c, of) => c.SetNpcNameTag(of(3), "Emo_question.swf"));
        Do("the talk goes on", (c, of) => c.TalkPageShown(of(3), 0));
        Do("the shop leaves", (c, _) => c.Release(1));
        int before = made.Count;
        at[5] = (640, 360, 0);
        Do("another takes its emoticon", (c, _) => Spawn(c, Npc(5, "emoticon_movie_npc_doctor"), None));
        Assert.That(made, Has.Count.EqualTo(before), "the one of an actor that left is used again");
        Assert.That((seen > 12, hidden > 5, away), Is.EqualTo((true, true, 1)), "the calls bring every case");
        Assert.That(host.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AnotherWayOfDrawingTakesThemOver()
    {
        var c = Load(out var host);
        (float, float, float)? At(EmoticonController.Actor a) => (300 + a.ObjectId * 50, 400, 0);
        c.SpawnNpc(Npc(1, "emoticon_movie_npc_equip"), () => None);
        c.SpawnNpc(Npc(2), () => None);
        c.SpawnNpc(Npc(3, "emoticon_movie_npc_doctor"), () => None);
        c.Release(3);
        c.Process(At);
        var made = new List<Sign>();
        c.Make = () => { var s = new Sign(); made.Add(s); return s; };
        c.Redraw();
        c.Process(At);
        Assert.That(made.Select(s => s.Visible), Is.EqualTo(new[] { true, false }), "only what stood is drawn, and what was put away is not kept");
        Assert.That((made[0].Name, made[0].X, made[0].Y), Is.EqualTo(("emoticon_movie_npc_equip", 350f, 370f)));
        Assert.That(c.Entities.Values.Select(e => e.Clip), Is.All.Null);
        c.Make = null;
        c.Redraw();
        c.Process(At);
        Assert.That(made.Select(s => s.Freed), Is.All.True);
        var clip = (AsDisplayObject)c.Entities[1].Clip;
        Assert.That((clip.visible, clip.x, clip.y, c.Entities[1].Opened), Is.EqualTo((true, 350.0, 370.0, "emoticon_movie_npc_equip")));
        Assert.That(((AsDisplayObject)c.Entities[2].Clip).visible, Is.False);
        Assert.That(host.RT.Errors, Is.Empty);
    }
}
