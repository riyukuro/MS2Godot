using System.Text;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.ServerWindows;

/// <summary>Descriptions as a server sends them, for the offline shots and the scene checks.</summary>
public static class ServerWindowFixture
{
    public const string Menu = """{"entries":[{"id":"board","title":"Event board"},{"id":"stall","title":"Festival stall"}]}""";

    public const string Board = """
    { "title": "Event board", "tabs": [
      { "id": "today", "title": "Today", "parts": [
        { "part": "text", "text": "Every goal has one reward a day. The board stays open while you play." },
        { "part": "countdown", "id": "end", "text": "New goals in", "seconds": 30600 },
        { "part": "list", "id": "goals", "empty": "No goals today.", "rows": [
          { "id": "hunt", "picture": { "sign": "quest" }, "title": "Defeat 30 monsters", "text": "Anywhere in the world.", "value": 12, "of": 30,
            "items": [ { "item": 20000027, "count": 5 } ], "button": { "id": "claim", "text": "Claim", "on": false, "why": "Not done yet" } },
          { "id": "dungeon", "picture": { "sign": "done" }, "title": "Finish a dungeon", "value": 1, "of": 1, "mark": true,
            "items": [ { "item": 20000028 } ], "button": { "id": "claim", "text": "Claim" } },
          { "id": "fish", "picture": { "sign": "gift" }, "title": "Catch 5 fish", "value": 5, "of": 5,
            "items": [ { "item": 20000027, "count": 2 } ], "button": { "id": "claim", "text": "Claim", "on": false, "why": "The reward was taken" } },
          { "id": "long", "picture": { "sign": "clock" }, "title": "A goal whose name goes on and on", "text": "Its words are long too, so that they need more than the one line the others have in this window.", "value": 0, "of": 3,
            "items": [ { "item": 20000027 }, { "item": 20000028, "count": 99 } ], "button": { "id": "claim", "text": "Claim", "on": false, "why": "Not done yet" } } ] } ] },
      { "id": "top", "title": "Ranking", "parts": [
        { "part": "table", "id": "best", "empty": "Nobody yet.",
          "columns": [ { "title": "Rank", "side": "right" }, { "title": "Name", "wide": 3 }, { "title": "Points", "side": "right", "wide": 2 } ],
          "rows": [ { "id": "1", "cells": [ "1", { "player": "Anna" }, { "number": 18250 } ] }, { "id": "2", "cells": [ "2", { "player": "Ben" }, { "number": 9120 } ], "mark": true } ] } ] } ],
      "foot": [ { "id": "help", "text": "How it works" } ] }
    """;

    public const string Stall = """
    { "title": "Festival stall", "parts": [
      { "part": "picture", "picture": { "sign": "gift" }, "text": "Everything here is paid with festival coins." },
      { "part": "text", "id": "purse", "text": "You have 340 festival coins." },
      { "part": "choice", "id": "colour", "text": "Colour", "value": "red", "options": [ { "id": "red", "text": "Red" }, { "id": "blue", "text": "Blue" }, { "id": "green", "text": "Green" } ] },
      { "part": "number", "id": "amount", "text": "Amount", "min": 1, "max": 99, "value": 1 },
      { "part": "list", "id": "goods", "rows": [
        { "id": "g1", "picture": { "item": 20000027 }, "title": { "item": 20000027 }, "text": "20 coins each, 80 left today",
          "button": { "id": "buy", "text": "Buy", "cost": { "item": 30000611, "count": 20, "times": "amount" } } },
        { "id": "g2", "picture": { "item": 20000028 }, "title": { "item": 20000028 }, "text": "Sold out",
          "button": { "id": "buy", "text": "Buy", "on": false, "why": "Sold out" } } ] } ] }
    """;

    /// <summary>A server that offers the menu is connected.</summary>
    public static void Connect(ServerWindowState state)
    {
        state.Connected(ExtensionSet.Of(ServerExtension.ServerWindows));
        state.Take(new ServerWindowMessage.Offer(ServerWindowMessage.Format, Encoding.UTF8.GetBytes(Menu)));
    }

    /// <summary>The server opens a window: by itself, or in answer to the player's own <paramref name="act"/>.</summary>
    public static void Open(ServerWindowState state, uint window, string json, uint act = 0) =>
        state.Take(new ServerWindowMessage.Open(window, 1, act != 0 ? ServerWindowCause.Act : ServerWindowCause.None, act, Encoding.UTF8.GetBytes(json)));

    public static void Change(ServerWindowState state, uint window, uint revision, string json) =>
        state.Take(new ServerWindowMessage.Change(window, revision, Encoding.UTF8.GetBytes(json)));

    public static void Answer(ServerWindowState state, uint window, uint act, bool done, string json) =>
        state.Take(new ServerWindowMessage.Answer(window, act, done, Encoding.UTF8.GetBytes(json)));
}
