using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/name_tag_channel.tscn) of the channel a server may tell for another player's name tag:
/// - a player added while a channel is known shows "{name} ({Channel} {n})" in the launcher's own words, one without shows the name alone;
/// - a channel told later puts it on, a changed one replaces it, 0 takes it off, and the title prefix stays in front;
/// - the own player's tag and an object id with no tag are never changed;
/// - a tag made again for the same object id (a replaced player) reads the channel from the book again.
/// With MS2_SHOT_DIR set and a window, saves tag_channel.png. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NameTagChannelCheck : Node3D
{
    public override async void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var known = new System.Collections.Generic.Dictionary<int, int> { [2] = 7, [3] = 12 };
        var tags = new LiveNameTags(packs) { ChannelOf = id => known.TryGetValue(id, out var c) ? c : 0 };
        AddChild(tags);
        AddChild(new Camera3D { Position = new Vector3(0, 1.5f, 6), Current = true });
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        string word = UiAssets.Shared(packs).Str("$s_ms2godot_name_channel");
        Check(word.Length > 0 && !word.StartsWith('$'), $"the channel word is '{word}'");

        Node3D Add(string name, int objectId, bool self = false)
        {
            var root = new Node3D { Name = name }; var model = new Node3D { Name = "Model" };
            AddChild(root); root.AddChild(model);
            root.Position = new Vector3(1.6f * objectId - 4, 0, 0);
            tags.AddPc(root, model, "Model", new FieldAddUser
            {
                ObjectId = objectId,
                User = new UserBlock { CharacterId = objectId * 10, Name = name, Level = 50 },
            }, self);
            return root;
        }
        var a = Add("A", 1); var b = Add("B", 2); var c = Add("C", 3); var me = Add("Me", 4, true);
        Check(tags.ShownName(a) == "A", $"no channel shows '{tags.ShownName(a)}'");
        Check(tags.ShownName(b) == $"B ({word} 7)", $"a known channel shows '{tags.ShownName(b)}'");
        Check(tags.ShownName(c) == $"C ({word} 12)", $"a known channel shows '{tags.ShownName(c)}'");

        Check(tags.SetChannel(1, 5) && tags.ShownName(a) == $"A ({word} 5)", $"a channel put on shows '{tags.ShownName(a)}'");
        Check(!tags.SetChannel(1, 5), "the same channel again reports a change");
        Check(tags.SetChannel(1, 99) && tags.ShownName(a) == $"A ({word} 99)", $"a channel changed shows '{tags.ShownName(a)}'");
        Check(tags.SetChannel(1, 0) && tags.ShownName(a) == "A", $"a channel taken off shows '{tags.ShownName(a)}'");
        Check(!tags.SetChannel(1, 0), "taking off none reports a change");

        Check(tags.SetTitle(b, 0) && tags.ShownName(b) == $"B ({word} 7)", $"a title change keeps the channel: '{tags.ShownName(b)}'");
        Check(!tags.SetChannel(4, 3) && tags.ShownName(me) == "Me", $"the own tag shows '{tags.ShownName(me)}'");
        Check(!tags.SetChannel(404, 3), "an object id with no tag changed one");

        known[4] = 9; known[1] = 2;
        tags.Remove(a); Check(tags.ShownName(a) == null, "a removed tag still shows a name");
        var a2 = Add("A", 1);
        Check(tags.ShownName(a2) == $"A ({word} 2)", $"a player added again shows '{tags.ShownName(a2)}'");
        var me2 = Add("Me2", 4, true);
        Check(tags.ShownName(me2) == "Me2", $"the own tag made with a channel known shows '{tags.ShownName(me2)}'");

        if (System.Environment.GetEnvironmentVariable("MS2_SHOT_DIR") is { Length: > 0 } dir && DisplayServer.GetName() != "headless")
        {
            tags.SetGuild(b, "Guild");
            tags.SetChannel(3, 99);
            for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var img = GetViewport().GetTexture().GetImage();
            Check(img.SavePng(System.IO.Path.Combine(dir, "tag_channel.png")) == Error.Ok, "no picture saved");
        }

        GD.Print($"name tag channel: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
