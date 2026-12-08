#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's text link step (MS2_LIVE_COMBAT_STEP=link): a real left click on a $map$ link in a quest's story text
/// opens the world map on that field (UIObject::vfunc_45 "worldmap", uiobject.cpp:131-137), and a click on a $quest$ link
/// focuses the quest log on the quest (uiobject.cpp:138-148). A quest with a link in its description is started with the
/// admin quest command so the log has a record to show its description (the story field's links are only in a
/// progress/rewarded quest's text); the click is a mouse press and release over the link's chars, so the movie's
/// TooltipManager dispatches TextEvent.LINK and the base handler runs.
/// Shots: link_map_before/after, link_quest_before/after.
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> LinkStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (step != "link") return false;
        // the tutorial's guide events hold the quest log shut; finish them, as a player past the tutorial would be
        GD.Print($"live: link: guide {hud.GuideFinishRunningScripted()}");
        await frames(60);
        if (!hud.QuestLogOpenScripted()) hud.OpenQuestLogIgnoringGuide();
        await frames(10);
        string mapRows = hud.QuestLinkCandidatesScripted("worldmap");
        if (string.IsNullOrEmpty(mapRows)) mapRows = hud.QuestLinkTableCandidatesScripted("worldmap");
        string questRows = hud.QuestLinkCandidatesScripted("quest");
        if (string.IsNullOrEmpty(questRows)) questRows = hud.QuestLinkTableCandidatesScripted("quest");
        GD.Print($"live: link: quests with a world map link [{mapRows}], with a quest link [{questRows}]");
        if (string.IsNullOrEmpty(mapRows) && string.IsNullOrEmpty(questRows)) return true;

        // the admin quest command starts the quest; a fresh record lets the log show the description (QuestProgressStory)
        async Task SkipMovie()
        {
            if (Instance?.Movie.IsPlaying != true) return;
            // the movie's own exit button, not Esc: Esc would close an open HUD dialog (the quest log) instead
            bool clicked = hud.CutSceneSwfExitClickScripted();
            if (!clicked) hud.Escape();
            await until(() => hud.ShownBoxScripted() != null, 60 * 3);
            await frames(30);
            var box = hud.ShownBoxScripted();
            hud.BagBoxAnswerScripted(box, 0, box?.Extra ?? "");
            await until(() => Instance == null || !Instance.Movie.IsPlaying, 60 * 15);
            await frames(60);
        }
        async Task<bool> ShowStory(int id, string prefix)
        {
            // a record the character already has needs no start (and no start cinematic)
            if (hud.QuestHasRecordScripted(id))
            {
                if (hud.QuestStoryScripted(id) && hud.QuestStoryLinkTextScripted(prefix) != null)
                {
                    GD.Print($"live: link: quest {id}: a record already, no start");
                    await frames(20);
                    return true;
                }
            }
            GD.Print($"live: link: start quest {id}: {(hud.SubmitChatLine("/quest " + id + " -s Started") ? "sent" : "no chat window")}");
            await frames(90);
            await SkipMovie();
            if (!hud.QuestStoryScripted(id)) { GD.Print($"live: link: quest {id}: no story (log open {hud.QuestLogOpenScripted()})"); return false; }
            await frames(20);
            return true;
        }
        // a quest's start cut scene can come a few seconds after the command: keep skipping one until a window is quiet
        async Task Settle()
        {
            for (int i = 0; i < 12; i++)
            {
                if (Instance?.Movie.IsPlaying == true) await SkipMovie();
                await frames(25);
            }
            if (Instance?.Movie.IsPlaying == true) await SkipMovie();
            // the quest's start also opens the npc's talk window; end it as Esc does
            if (player != null && GodotObject.IsInstanceValid(player) &&
                player.GetTree().GetFirstNodeInGroup(Ms2Godot.World.FieldContents.Group) is Ms2Godot.World.FieldContents tfc && tfc.Talk.Open)
            {
                GD.Print("live: link: ending the quest's talk ui");
                tfc.Talk.End();
                await until(() => !tfc.Talk.Open, 60 * 5);
                await frames(30);
            }
            // or the Cinematic packet's pane (uicutscenecinematic): Esc asks its skip box, answer yes
            if (hud.CinematicShownScripted())
            {
                GD.Print("live: link: skipping the cinematic pane");
                hud.Escape();
                await until(() => hud.ShownBoxScripted() != null, 60 * 3);
                await frames(30);
                var skip = hud.ShownBoxScripted();
                hud.BagBoxAnswerScripted(skip, 0, skip?.Extra ?? "");
                await until(() => !hud.CinematicShownScripted(), 60 * 5);
                await frames(30);
            }
        }

        // ---- a $map$ link ----
        bool clickedMap = false, mapOpen = false, mapOnField = false;
        string mapLink = null;
        int mapQuest = 0, mapField = 0;
        foreach (string row in mapRows.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(row, out int id) || !await ShowStory(id, "worldmap,")) continue;
            mapQuest = id;
            mapLink = hud.QuestStoryLinkTextScripted("worldmap,");
            if (mapLink != null)
            {
                clickedMap = true;
                await Settle();
                hud.QuestStoryScripted(id);
                await frames(10);
                shot("link_map_before.png");
                // the quest started above is a tutorial-guide event that holds WorldMapDialog shut; a player past it opens the
                // map, so the harness opens it with the guide out of the way (the click itself is real)
                var guide = Ms2.Ui.Guide.GuideManager.Current;
                Ms2.Ui.Guide.GuideManager.Current = null;
                hud.QuestStoryLinkScripted("worldmap,");     // the click
                Ms2.Ui.Guide.GuideManager.Current = guide;
                break;
            }
            GD.Print($"live: link map: quest {id}: no world map link in the story");
        }
        if (clickedMap)
        {
            mapField = int.Parse(mapLink[9..]);
            await frames(20);
            shot("link_map_after.png");
            mapOpen = hud.WorldMapOpenScripted();
            int selected = hud.WorldMapFieldScripted();
            GD.Print($"live: link map: clicked {mapLink} in quest {mapQuest}, world map open {mapOpen}, field {selected}");
            mapOnField = mapOpen && selected == mapField;
            if (mapOpen) hud.CloseWorldMapScripted();
            await frames(20);
        }
        check("link map: a quest story has a $map$ link", clickedMap);
        check("link map: the world map opened", mapOpen);
        check($"link map: the world map shows the link's field {mapField}", mapOnField);

        // ---- a $quest$ link whose target is available (the handler shows the unknown quest notice for the others) ----
        bool focused = false;
        string found = null;
        foreach (string row in questRows.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (focused) break;
            if (!int.TryParse(row, out int id) || !await ShowStory(id, "quest,")) continue;
            await Settle();
            hud.QuestStoryScripted(id);
            await frames(10);
            shot("link_quest_before.png");
            string[] links = hud.QuestStoryLinksScripted("quest,").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int k = 0; k < links.Length && !focused; k++)
            {
                int target = int.Parse(links[k][6..]);
                if (!hud.QuestLinkAvailableScripted(target))
                {
                    GD.Print($"live: link quest: start the link's target {target}: {(hud.SubmitChatLine("/quest " + target + " -s Started") ? "sent" : "no chat window")}");
                    await frames(90);
                    await SkipMovie();
                    // the target's start may refresh the log; show the story again before the click
                    hud.QuestStoryScripted(id);
                    await frames(20);
                }
                int before = hud.QuestLogFocusScripted();
                string clicked = hud.QuestStoryLinkScripted("quest,", k);
                if (clicked == null) break;
                await frames(20);
                int focus = hud.QuestLogFocusScripted();
                bool available = hud.QuestLinkAvailableScripted(target);
                GD.Print($"live: link quest: clicked {clicked} in quest {id}, available {available}, focus {before} -> {focus}");
                if (available && focus == target && before != target) { focused = true; found = clicked; }
            }
        }
        shot("link_quest_after.png");
        check($"link quest: a clicked quest link focused the log ({found ?? "none"})", focused);
        return true;
    }
}
#endif
