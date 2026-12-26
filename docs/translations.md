# Translating MS2Godot's own text

Almost all text the client shows comes from the game data's string tables, so it already follows the language picked
under Options > Language. A few features are ours and not the original client's: their text has no row in any data set.
This page describes the file that translates that text and how a patch package carries it.

## The file

One file per string folder: `Xml/string/<folder>/ms2godot.xml` in the data. The folder is the language's string folder:

| Language   | Folder |
|------------|--------|
| Korean     | `kr`   |
| Japanese   | `jp`   |
| English    | `en`   |
| Chinese    | `cn`   |
| French     | `fr`   |
| German     | `de`   |
| Portuguese | `pt`   |
| Spanish    | `es`   |

The rows use the same format as the data's `korflash.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ms2>
  <key id="$s_ms2godot_language_next_scene" value="Die neue Sprache gilt ab dem nächsten Wechsel zur Charakterauswahl."/>
  <key id="$s_unlimited_enchant_dialog_retry" value="Erneut versuchen"/>
</ms2>
```

- `id` is the key, `value` the text. The file is UTF-8.
- `\n` in a value is a line break. Values may hold the same `<FONT ...>` markup the data's rows use (escaped as `&lt;`
  and `&gt;` inside the attribute, like `korflash.xml`).
- A row may carry `locale="..."`: it is then read only for that locale. A row without one is read for every locale.
- A row with no value, an empty value, or the key itself as its value is skipped, so the next text in the order below
  shows instead of the key.
- Later rows with the same key replace earlier ones.

## Which text wins

For each key the client takes the first of:

1. the folder's own string tables (`korflash.xml`, `usmsubtitletext.xml`, `stringmovie.xml`) from the data;
2. this folder's `ms2godot.xml`, then our own texts in the folder's language (for `kr` only when its tables are in Korean). Every
   key below has one in every language: one file per language in `src/Ms2.Formats/World/` (`OwnGermanText.cs`,
   `OwnFrenchText.cs`, `OwnSpanishText.cs`, `OwnPortugueseText.cs`, `OwnJapaneseText.cs`, `OwnChineseText.cs`, `OwnKoreanText.cs`), and
   `OwnPhoneText.cs` for the phone pages, the gamepad and the first start in all of them but Korean.
   These are machine written: corrections are welcome;
3. the `en` folder's tables, so a text of the game a language lacks shows in English and never as its key;
4. outside the `kr` folder, that folder's tables without their rows in Korean;
5. the built-in English text below.

So the data's own text always wins: the file only fills keys the data lacks or has only a placeholder for. A data set that carries a row for one of
these keys (the KMS data has the Limit Break rows, for example) keeps its own text.

The limit break's item name, price and refusals are common strings (`stringcommon.xml`), which the file does not reach. Where the
data has no text for them in the player's language they come from `src/Ms2.Formats/World/OwnCommonWords.cs`, in English from
`GameStrings.OwnCommonText`. These too are machine written.

## The keys

| Key | English |
|-----|---------|
| `$s_inventory_unlimited_enchant` | Limit Break (bag button) |
| `$s_inventory_unlimited_enchant_tooltip` | Limit Break bag button tooltip |
| `$s_inventory_unlimited_enchant_disable_tooltip` | Limit Break bag button tooltip, button off |
| `$s_unlimited_enchant_dialog_title` | Limit Break dialog title |
| `$s_unlimited_enchant_dialog_notice` | Limit Break dialog notice line |
| `$s_unlimited_enchant_dialog_desc` | Limit Break dialog description |
| `$s_unlimited_enchant_dialog_enchant` | Limit Break dialog button |
| `$s_unlimited_enchant_dialog_retry` | Limit Break dialog retry button |
| `$s_ms2godot_language_next_scene` | Notice after a language change in the field: the new language applies from the next visit to character select |
| `$s_ms2godot_setup_checking` | Start screen, status line: the UI code of this install is checked |
| `$s_ms2godot_setup_ui` | Start screen, status line: first launch with these files, before the first step is known |
| `$s_ms2godot_setup_movies` | Start screen, status line: the UI movies are read |
| `$s_ms2godot_setup_translating` | Start screen, status line: their code is translated |
| `$s_ms2godot_setup_compiling` | Start screen, status line: that code is compiled |
| `$s_ms2godot_setup_machine` | Start screen, status line: it is compiled for this processor |
| `$s_ms2godot_setup_layouts` | Start screen, status line: the UI layouts are read |
| `$s_ms2godot_setup_images` | Start screen, status line: the UI images are read |
| `$s_ms2godot_setup_players` | Start screen, status line: the character animations are prepared |
| `$s_ms2godot_setup_lamps` | Start screen, status line: the street lamps' lights are read |
| `$s_ms2godot_setup_done` | Start screen, status line: the UI code is ready |
| `$s_ms2godot_setup_graphics` | Cover over the first field after an install, first line: the graphics are prepared (the seconds so far follow it) |
| `$s_ms2godot_setup_opening` | The same cover, second line at first: the game's windows are opened |
| `$s_ms2godot_setup_field` | The same cover, second line after that: the field loads |
| `$s_ms2godot_setup_frames` | The same cover, second line after that: `{0}` = the frames drawn while the graphics compile |
| `$s_ms2godot_language_preparing` | Line at the top of the window while the texts of a language chosen at login or character select are prepared |
| `$s_ms2godot_option_in_game` | The options on a phone, at login: why a page that is off cannot be opened |
| `$s_ms2godot_option_go_there` | The options on a phone: the button of the text size row on the page of the touch controls; it opens the page the setting is on |
| `$s_ms2godot_option_keep` | The options on a phone: the answer that leaves a row as it is |
| `$s_ms2godot_option_reset_row` | The options on a phone, after a finger was held on a row: the question before it goes back to its default |
| `$s_ms2godot_options_next_map` | Notice on OK / Apply in the options when a changed setting takes effect on the next map |
| `$s_ms2godot_options_not_saved` | Notice on OK / Apply in the options when the file with the settings could not be written (read-only, or the disk is full) |
| `$s_ms2godot_option_results` | The search of the options: the head of the list of matches before anything is typed |
| `$s_ms2godot_option_no_match` | The search of the options: nothing matches |
| `$s_ms2godot_option_one_match` | The search of the options: one row matches |
| `$s_ms2godot_option_matches` | The search of the options: how many rows match; `{0}` is the number |
| `$s_ms2godot_option_first_match` | The search of the options: the hover text of the button that goes to the first match |
| `$s_ms2godot_option_filter_keys` | The key list of the options: what stands in the empty filter field |
| `$s_ms2godot_option_filter_clear` | The key list of the options: the hover text of the button that empties the filter field |
| `$s_ms2godot_option_unbind` | The key list of the options: takes the keys off an action |
| `$s_ms2godot_pad_ok` | Windows used with a gamepad: "OK", confirm on a button or tab |
| `$s_ms2godot_pad_restock` | Windows used with a gamepad: "Get new products now?", the question of the shop's restock button |
| `$s_ms2godot_pad_no` | Windows used with a gamepad: "No", the answer of a question that changes nothing |
| `$s_ms2godot_pad_close` | Windows used with a gamepad: "Close", closes the window |
| `$s_ms2godot_pad_back` | Windows used with a gamepad: "Back", puts an item back, closes a list or a question |
| `$s_ms2godot_pad_take` | Windows used with a gamepad: "Take out", confirm on an item of the bank or a storage |
| `$s_ms2godot_pad_track` | Windows used with a gamepad: "Track", shows a quest in the tracker |
| `$s_ms2godot_pad_untrack` | Windows used with a gamepad: "Stop tracking", takes a quest out of the tracker |
| `$s_ms2godot_pad_boss` | Windows used with a gamepad: "Boss rewards", what the boss of a field on the world map leaves |
| `$s_ms2godot_pad_portal` | Windows used with a gamepad: "Go through the portal", the way through the portal of a field on the world map |
| `$s_ms2godot_pad_change` | Windows used with a gamepad: "Change", left and right on a number |
| `$s_ms2godot_pad_type` | Windows used with a gamepad: "Type", confirm on a text field |
| `$s_ms2godot_pad_choose` | Windows used with a gamepad: "Choose", confirm on a line of a list |
| `$s_ms2godot_pad_more` | Windows used with a gamepad: "More", opens the list of what can be done with an item |
| `$s_ms2godot_pad_move` | Windows used with a gamepad: "Pick up", picks an item up to put it on another slot |
| `$s_ms2godot_pad_put` | Windows used with a gamepad: "Put here", puts the picked up item on the slot |
| `$s_ms2godot_pad_tabs` | Windows used with a gamepad: "Tabs", the shoulder buttons go through the tabs |
| `$s_ms2godot_pad_categories` | Windows used with a gamepad: "Categories", the triggers go through the categories |
| `$s_ms2godot_pad_window` | Windows used with a gamepad: "Next window", the right stick's press goes to the next open window |
| `$s_ms2godot_pad_mark` | Windows used with a gamepad: "Mark", marks a letter of the mailbox, or all of its page |
| `$s_ms2godot_pad_unmark` | Windows used with a gamepad: "Remove the mark", takes that mark off |
| `$s_ms2godot_guide_tap_menu` | The arrow of a guide at the folded menu's icon, on a phone: tap the menu (the client's own says click) |
| `$s_ms2godot_touch_main` | The menu after a finger was held on an item in a window: does what a double click does |
| `$s_ms2godot_touch_other` | The same menu: does what the right mouse button does |
| `$s_ms2godot_touch_help_page` | The help shown once with the controls of a phone: a flick along the skills turns their page |
| `$s_ms2godot_touch_help_potion` | The same help: the potion button held down gives the second item |
| `$s_ms2godot_touch_help_menu` | The same help: everything else is behind the menu icon |
| `$s_ms2godot_scale_set` | The line at the top on the first start on a large screen: {0} is the size in percent, {1} and {2} are the game's own names of the options and of their interface page |
| `$s_ms2godot_scale_keep` | Button of that line: keep the size |
| `$s_ms2godot_scale_classic` | Button of that line: go back to the size of 100 percent |
| `$s_ms2godot_community_more` | Friends page for touch: the button that opens the chosen player's menu |
| `$s_ms2godot_community_choose` | Friends page for touch: in the place of the player's buttons while nobody is chosen |
| `$s_ms2godot_quest_track` | The button beside a quest in the quest journal for touch: track the quest |
| `$s_ms2godot_quest_tracked` | The same button of a quest that is tracked |
| `$s_ms2godot_quest_always_tracked` | Why that button cannot be pressed for a quest of a kind the tracker always shows |
| `$s_ms2godot_quest_tracked_quests` | Before the number of tracked quests in the title bar of the quest journal for touch |
| `$s_ms2godot_quest_of` | A number of how many: tracked quests (`3 of 40`), a goal's count |
| `$s_ms2godot_quest_chapter` | How many of a chapter's quests are done |
| `$s_ms2godot_quest_ready` | Under a quest whose goals are all met |
| `$s_ms2godot_map_show` | World map for touch: the button that chooses what the map shows, before the name of the choice |
| `$s_ms2godot_map_locate` | World map for touch: the button that brings the own place into view |
| `$s_ms2godot_map_finds` | World map for touch: over what a search found |
| `$s_ms2godot_map_taxi` | World map for touch: the button that asks for the taxi to a field; its price stands under it |
| `$s_ms2godot_map_air_taxi` | World map for touch: the button that asks for the air taxi, with the number of tickets left |
| `$s_ms2godot_map_boss` | World map for touch: the button that shows a boss's rewards |
| `$s_ms2godot_map_portal` | World map for touch: the button that asks for the way through a field's portal |
| `$s_ms2godot_settings_not_ours` | Import settings: the picked file or folder was not made with Export settings |
| `$s_wedding_affinity_title` | Affection |
| `$s_wedding_affinity_info_tab` | Raising affection |
| `$s_wedding_affinity_info_title` | How affection grows |
| `$s_wedding_affinity_info_history` | Affection record |
| `$s_wedding_affinity_info_desc1` | Affection grows a little each day. These things add to it: |
| `$s_wedding_affinity_info_desc2` | Days together Each day of your marriage adds some.  Both online Adds some when the two of you log in.  Couple message Adds some when one of you writes a new message. |
| `$s_wedding_affinity_info_desc3` | * A day on which one of you does not log in lowers affection. |
| `$s_wedding_billboard_title` | Wedding Board |
| `$s_wedding_billboard_sub_desc` | See which weddings are open to guests and join one. |
| `$s_wedding_billboard_couple` | The couple |
| `$s_wedding_billboard_date` | When |
| `$s_wedding_billboard_hall` | Where |
| `$s_wedding_billboard_attend` | Join |
| `$s_wedding_billboard_refresh` | Reload |
| `$s_wedding_billboard_empty` | No wedding is open to guests right now. |
| `$s_wedding_dialog_title` | Marriage |
| `$s_wedding_dialog_info_tooltip` | Click to see where your affection came from. |
| `$s_wedding_dialog_my_message` | From me |
| `$s_wedding_dialog_partner_message` | From my partner |
| `$s_wedding_dialog_default_message` | Write something here |
| `$s_wedding_dialog_message_save` | Save |
| `$s_wedding_dialog_message_cancel` | Cancel |
| `$s_wedding_dialog_picture_change` | New picture |
| `$s_wedding_dialog_skill_receive` | Get |
| `$s_wedding_dialog_divorce` | Divorce |
| `$s_wedding_dialog_divorce_request_` | A divorce has been requested. |
| `$s_wedding_guest_title` | Add guests |
| `$s_wedding_guest_add` | Add |
| `$s_wedding_guest_tab_select_all` | Select all |
| `$s_wedding_guest_tab_stranger` | Type the name of a character to invite. |
| `$s_wedding_guest_tab_stranger_find` | Search |
| `$s_wedding_invitation_title` | Wedding Invitations |
| `$s_wedding_invitation_date` | When |
| `$s_wedding_invitation_hall` | Where |
| `$s_wedding_invitation_add` | Add |
| `$s_wedding_invitation_send` | Send |
| `$s_wedding_hall_list_title` | Weddings |
| `$s_wedding_hall_list_desc` | Pick the wedding you want to go to. |
| `$s_wedding_hall_list_open` | Starting soon |
| `$s_wedding_hall_list_progress` | Under way |
| `$s_wedding_hall_list_enter` | Enter |
| `$s_weddinghall_enter_message_type1` | Your wedding is about to begin. Step into the hall. |
| `$s_weddinghall_enter_button_type1` | Go in |
| `$s_weddinghall_enter_message_type2` | A wedding you can go to is about to begin. Open the list to pick one. |
| `$s_weddinghall_enter_button_type2` | Show the list |
| `$s_weddinghall_reservation_title` | Book a Wedding Hall |
| `$s_weddinghall_grade_1` | Cozy |
| `$s_weddinghall_grade_2` | Festive |
| `$s_weddinghall_grade_3` | Grand |
| `$s_weddinghall_reservation_item` | Included gifts |
| `$s_weddinghall_reservation_price` | Cost |
| `$s_weddinghall_reservation_publicable` | Who can come |
| `$s_weddinghall_reservation_public` | Anyone: the wedding is shown on the Wedding Board |
| `$s_weddinghall_reservation_private` | Only guests you invite |
| `$s_weddinghall_reservation_schedule_am` | AM |
| `$s_weddinghall_reservation_schedule_pm` | PM |
| `$s_weddinghall_reservation_schedule_tooltip` | A hall can be booked only for the first days after the engagement. |
| `$s_weddinghall_reservation_confirm_hall` | Hall |
| `$s_weddinghall_reservation_confirm_date` | Date and time |
| `$s_weddinghall_reservation_confirm_price` | Cost |
| `$s_weddinghall_reservation_confirm_publicable` | Who can come |
| `$s_weddinghall_reservation_confirm_public` | Public |
| `$s_weddinghall_reservation_confirm_private` | Only guests you invite |
| `$s_weddinghall_reservation_confirm_tooltip` | * Only the one who booked the hall can change or cancel the booking, and not in the last hours before the wedding. * Your partner has to agree before a booking is cancelled. |
| `$s_weddinghall_time_0` | 12:00 |
| `$s_weddinghall_time_1` | 1:00 |
| `$s_weddinghall_time_2` | 2:00 |
| `$s_weddinghall_time_3` | 3:00 |
| `$s_weddinghall_time_4` | 4:00 |
| `$s_weddinghall_time_5` | 5:00 |
| `$s_weddinghall_time_6` | 6:00 |
| `$s_weddinghall_time_7` | 7:00 |
| `$s_weddinghall_time_8` | 8:00 |
| `$s_weddinghall_time_9` | 9:00 |
| `$s_weddinghall_time_10` | 10:00 |
| `$s_weddinghall_time_11` | 11:00 |
| `$s_ugc_image_title_wedding_profile` | Couple Picture |
| `$s_tooltip_ugcupload_wedding_profile_apply` | Couple picture upload: tooltip of the button that uses the picture |
| `$s_mentoring_title` | Mentoring |
| `$s_mentoring_shop` | Shop |
| `$s_mentoring_online` | Online |
| `$s_mentoring_offline` | Offline |
| `$s_mentoring_party_request` | Ask to party |
| `$s_mentoring_find_mentee_notify` | Look for a mentee! |
| `$s_mentoring_mentee_mymentor` | Your mentor |
| `$s_mentoring_mentee_search_mentor` | Choose (the button beside "Your mentor") |
| `$s_mentoring_mentee_recommend_mentor` | Team up with a mentor and see Maple World together! |
| `$s_mentoring_mentee_coin_desc` | Mentee points today |
| `$s_mentoring_mentee_party_reward` | * Log in each day to earn mentee points. * Clear dungeons and raids for more. Harder ones give more points. |
| `$s_mentoring_mentor_mymentor` | Your mentees |
| `$s_mentoring_mentor_search_mentor` | Search (the button beside "Your mentees") |
| `$s_mentoring_mentor_coin_desc` | Mentor points today |
| `$s_mentoring_mentor_party_reward` | * Clear dungeons and raids together with your mentee to earn mentor points. * Other returning players in your party give a small part of that. |
| `$s_mentoring_register_button` | Sign up |
| `$s_mentoring_register_mentee_user` | Each account can sign up one returning character. Sign up this one? |
| `$s_mentoring_register_mentor_user` | Each account can sign up one mentor. Sign up this character? |
| `$s_mentoring_buff_name` | Welcome Back |
| `$s_mentoring_buff_desc` | The buff works while a returning character is in your party, on your channel and on your map. |
| `$s_mentoring_reward_title` | Rewards |
| `$s_mentoring_reward_coin` | Points |
| `$s_mentoring_reward_button` | Collect |
| `$s_mentoring_mission_reset` | For seven days, a new mentee mission opens at midnight. |
| `$s_mentoring_mission_day1` | Day 1 |
| `$s_mentoring_mission_day2` | Day 2 |
| `$s_mentoring_mission_day3` | Day 3 |
| `$s_mentoring_mission_day4` | Day 4 |
| `$s_mentoring_mission_day5` | Day 5 |
| `$s_mentoring_mission_day6` | Day 6 |
| `$s_mentoring_mission_day7` | Day 7 |
| `$s_mentoring_invite_mentee_page_title` | Invitations |
| `$s_mentoring_invite_mentee_desc` | Mentors who would like you as their mentee are listed here. |
| `$s_mentoring_invite_mentee_candidate_mento` | Mentors who invited you |
| `$s_mentoring_invite_mentee_renderer_accept` | Accept |
| `$s_mentoring_invite_mentee_renderer_reject` | Refuse |
| `$s_mentoring_invite_mentor_page_title` | Look for a Mentee |
| `$s_mentoring_invite_mentor_recommend_mentee` | Suggested mentees |
| `$s_mentoring_invite_mentor_invite_custom` | Invite someone by name |
| `$s_mentoring_invite_mentor_invite_button` | Invite |
| `$s_mentoring_invite_mentor_renderer_invite` | Invite |
| `$s_mentoring_invite_renderer_whisper` | Whisper |
| `$s_collect_item_group_event_dialog_title` | Badge Upgrade |
| `$s_collect_item_group_event_dialog_desc1` | * Collect every core to claim the reward. |
| `$s_collect_item_group_event_dialog_desc2` | * You keep the cores when you claim it. |
| `$s_collect_item_group_event_dialog_guide` | Get cores from monsters, fishing and music. Spend them on your badge to raise its bonus stats. |
| `$s_ms2godot_bag_trade` | Bag on a phone: "Trade", the main button of a chosen item |
| `$s_ms2godot_bag_sell` | Bag on a phone: "Sell", the main button of a chosen item |
| `$s_ms2godot_bag_equip` | Bag on a phone: "Equip", the main button of a chosen item |
| `$s_ms2godot_bag_use` | Bag on a phone: "Use", the main button of a chosen item |
| `$s_ms2godot_bag_store` | Bag on a phone: "Store", the main button of a chosen item |
| `$s_ms2godot_bag_dress` | Bag on a phone: "Put on", the main button of a chosen item |
| `$s_ms2godot_bag_add` | Bag on a phone: "Add", the main button of a chosen item |
| `$s_ms2godot_bag_register` | Bag on a phone: "Register", the main button of a chosen item |
| `$s_ms2godot_bag_name` | Bag on a phone: "Name it", the main button of a chosen pet |
| `$s_ms2godot_bag_open` | Bag on a phone: "Open", the main button of a chosen item |
| `$s_ms2godot_bag_read` | Bag on a phone: "Read", the main button of a chosen item |
| `$s_ms2godot_bag_learn` | Bag on a phone: "Learn", the main button of a chosen item |
| `$s_ms2godot_bag_no_trade` | Bag on a phone: "This item cannot be traded.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_sell` | Bag on a phone: "This item cannot be sold.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_store` | Bag on a phone: "This item cannot be stored.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_dress` | Bag on a phone: "The mannequin cannot wear this item.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_donate` | Bag on a phone: "This item cannot be donated.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_dismantle` | Bag on a phone: "This item cannot be dismantled.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_lock` | Bag on a phone: "This item cannot be locked.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_register` | Bag on a phone: "This item cannot be registered.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_no_play` | Bag on a phone: "This item cannot be played here.", said on the main button when it cannot be used |
| `$s_ms2godot_bag_merets` | Bag on a phone: "Merets", the list behind the meret amount |
| `$s_ms2godot_bag_more` | Bag on a phone: "More", button or menu row of a chosen item; guild page: the button that opens a player's menu |
| `$s_ms2godot_bag_character` | Bag on a phone: "Character", button under the character |
| `$s_ms2godot_bag_wardrobe` | Bag on a phone: "Wardrobe", button under the character |
| `$s_ms2godot_bag_choose` | Bag on a phone: "Choose an item", shown while no item is chosen |
| `$s_ms2godot_bag_this_one` | Bag on a phone: "This one", the two sides of the comparison with the worn item |
| `$s_ms2godot_bag_equipped` | Bag on a phone: "Equipped", the two sides of the comparison with the worn item |
| `$s_ms2godot_bag_take_off` | Bag on a phone: "Take off", button or menu row of a chosen item |
| `$s_ms2godot_bag_only_equipped` | Bag on a phone: "Only on the equipped one", heading in the comparison with the worn item |
| `$s_ms2godot_bag_quick_slot` | Bag on a phone: "Quick slot", button or menu row of a chosen item |
| `$s_ms2godot_bag_preview` | Bag on a phone: "Preview", button or menu row of a chosen item |
| `$s_ms2godot_bag_link` | Bag on a phone: "Link in chat", button or menu row of a chosen item |
| `$s_ms2godot_bag_move` | Bag on a phone: "Move", button or menu row of a chosen item |
| `$s_ms2godot_bag_drop` | Bag on a phone: "Drop", button or menu row of a chosen item |
| `$s_ms2godot_bag_keep` | Bag on a phone: "Keep", the answer that does not drop the item, where the game has no word for "No" |
| `$s_ms2godot_bag_place` | Bag on a phone: "Tap a place", said while an item waits for the place it goes to |
| `$s_ms2godot_bag_not_now` | Bag on a phone: "Not possible now", said on a button that cannot be used now |
| `$s_ms2godot_bag_no_points` | Bag on a phone: "No attribute points left", the character's attribute points |
| `$s_ms2godot_bag_reset` | Bag on a phone: "Reset", the character's attribute points |
| `$s_ms2godot_bag_no_reset` | Bag on a phone: "No attribute points to reset", the character's attribute points |
| `$s_ms2godot_bag_title` | Bag on a phone: "Title", the menu behind Character |
| `$s_ms2godot_bag_motto` | Bag on a phone: "Motto", the menu behind Character |
| `$s_ms2godot_bag_insignia` | Bag on a phone: "Insignia", the menu behind Character |
| `$s_ms2godot_bag_news` | Bag on a phone: "News", the menu behind Character |
| `$s_ms2godot_bag_wedding` | Bag on a phone: "Wedding", the menu behind Character |
| `$s_ms2godot_bag_guide` | Bag on a phone: "Guide", the menu behind Character |
| `$s_ms2godot_skill_put` | Skills on a phone: "Put in a slot", button of a chosen skill: the next tap says which quick slot |
| `$s_ms2godot_skill_move` | Skills on a phone: "Move to another slot", button of a chosen skill that is in a quick slot already |
| `$s_ms2godot_skill_take_out` | Skills on a phone: "Remove from slot", button of a tapped quick slot |
| `$s_ms2godot_skill_tap_place` | Skills on a phone: "Tap a slot", said while a skill waits for its quick slot |
| `$s_ms2godot_skill_swap` | Skills on a phone: "Tap another slot to swap", said while a skill of a quick slot waits for another one |
| `$s_ms2godot_skill_page` | Skills on a phone: "Page {0}", tab over the quick slots; {0} is the page's number |
| `$s_ms2godot_skill_same_places` | Skills on a phone: "Sizes and arrangement as in play.", under the quick slots, which look as the touch controls have them |
| `$s_ms2godot_skill_empty_place` | Skills on a phone: "This slot is empty. Choose a skill, then 'Put in a slot'.", said at a tap on an empty quick slot |
| `$s_ms2godot_skill_fixed_place` | Skills on a phone: "This slot cannot be changed now.", said on a button that cannot be used now |
| `$s_ms2godot_skill_passive` | Skills on a phone: "A passive skill always works. It needs no slot.", said on 'Put in a slot' of a passive skill |
| `$s_ms2godot_skill_learn_first` | Skills on a phone: "Learn this skill first.", said on 'Put in a slot' of a skill without a level |
| `$s_ms2godot_skill_save_first` | Skills on a phone: "Save the skills first.", said on 'Put in a slot' of a skill whose first level is not saved |
| `$s_ms2godot_skill_not_now` | Skills on a phone: "Not possible now.", said on a button that cannot be used now |
| `$s_ms2godot_skill_not_learnt` | Skills on a phone: "Not learned yet", under the name of a skill without a level |
| `$s_ms2godot_skill_level` | Skills on a phone: "Skill level", over the buttons that take a level off a skill or add one |
| `$s_ms2godot_skill_no_lower` | Skills on a phone: "This level cannot be taken back.", said on '-1' |
| `$s_ms2godot_skill_no_raise` | Skills on a phone: "This is the highest level.", said on '+1' |
| `$s_ms2godot_skill_no_points` | Skills on a phone: "No skill points left.", said on '+1' and on the presets' button |
| `$s_ms2godot_skill_no_reset` | Skills on a phone: "No skill points to take back.", said on the reset button |
| `$s_ms2godot_skill_no_save` | Skills on a phone: "Nothing to save.", said on the save button |
| `$s_ms2godot_skill_add_build` | Skills on a phone: "Add a build", button that adds one more tab of skills |
| `$s_ms2godot_skill_choose` | Skills on a phone: "Choose a skill", in the empty details |
| `$s_ms2godot_shop_not_now` | Shop on a phone: "Not possible now.", why a button is grey when the game gives no reason of its own |
| `$s_ms2godot_shop_locked` | Shop on a phone: "This item is locked.", why a locked item cannot be sold |
| `$s_ms2godot_shop_wait` | Shop on a phone: "One moment, please.", why the buttons are grey while the server's answer is awaited |
| `$s_ms2godot_shop_price_changed` | Shop on a phone: "The price has changed. Please look again.", said instead of buying when the price is another one than the one shown |
| `$s_ms2godot_shop_price` | Shop on a phone: "Price", word left of the price of a chosen product |
| `$s_ms2godot_shop_total` | Shop on a phone: "Total", the same, when more than one can be bought at once |
| `$s_ms2godot_shop_you_get` | Shop on a phone: "You get", word left of what the shop pays for the chosen item |
| `$s_ms2godot_shop_your_money` | Shop on a phone: "You have", heading of the list of the player's currencies |
| `$s_ms2godot_shop_take` | Shop on a phone: "OK", button that takes the number typed for the amount |
| `$s_ms2godot_shop_try_on` | Shop on a phone: "Try on", button that shows the product on the character |
| `$s_ms2godot_shop_recipe` | Shop on a phone: "Recipe", button that opens the recipe list of a maid's product |
| `$s_ms2godot_shop_empty` | Shop on a phone: "Nothing here.", an empty list |
| `$s_ms2godot_shop_none_found` | Shop on a phone: "Nothing found.", an empty list after a search |
| `$s_ms2godot_shop_restocks` | Shop on a phone: "New goods soon", below the goods, when the time to the restock is over |
| `$s_ms2godot_shop_time_days` | Shop on a phone: "New goods: {0} d {1} h", time to the restock: days and hours |
| `$s_ms2godot_shop_time_hours` | Shop on a phone: "New goods: {0} h {1} min", time to the restock: hours and minutes |
| `$s_ms2godot_shop_time_minutes` | Shop on a phone: "New goods: {0} min", time to the restock: minutes |
| `$s_ms2godot_market_own` | Black market on a phone: "My listings", tab of what the player has on sale, beside the bag |
| `$s_ms2godot_market_not_taken` | Black market on a phone: "This item cannot be sold on the Black Market.", after a tap on an item of the bag that cannot be |
| `$s_ms2godot_enchant_transfer` | Enchant transfer on a phone: "Enchant Transfer", the name of the page |
| `$s_ms2godot_server_connect` | The big button of the server page before the login: connect to the chosen server |
| `$s_ms2godot_server_single` | Its button to play alone, without a server |
| `$s_ms2godot_server_add` | Button: add a server to the list; also the button of the dialog that adds it |
| `$s_ms2godot_server_add_title` | Title of the dialog that adds a server |
| `$s_ms2godot_server_edit_title` | Title of the dialog that changes a saved server |
| `$s_ms2godot_server_address` | Column head and field label: the internet address of a server |
| `$s_ms2godot_server_address_hint` | What the empty address field shows: the form of an address, a host name, a colon and the port number |
| `$s_ms2godot_server_game` | Column head: which game version a server runs, Korean or global |
| `$s_ms2godot_server_signal` | Column head: how well a server can be reached |
| `$s_ms2godot_server_korean` | A server of the Korean version |
| `$s_ms2godot_server_global` | A server of the global version |
| `$s_ms2godot_server_chinese` | Name of the Chinese game files; no server runs that version here |
| `$s_ms2godot_server_files_chinese` | Under the list, while Chinese game files are used: which servers they work with |
| `$s_ms2godot_server_checking` | State of a server that has not answered yet |
| `$s_ms2godot_server_up` | State of a server that answers |
| `$s_ms2godot_server_down` | State of a server that does not answer |
| `$s_ms2godot_server_ms` | The time a server took to answer, {0} is the number of milliseconds |
| `$s_ms2godot_server_last` | Mark of the server that was used last |
| `$s_ms2godot_server_empty` | In the middle of the empty server list |
| `$s_ms2godot_server_empty_hint` | Under it: what to do |
| `$s_ms2godot_server_ask_remove` | Question before a server is removed, {0} is its name |
| `$s_ms2godot_server_ask_quit` | Question before the program ends |
| `$s_ms2godot_server_ask_down` | Question before connecting to a server that did not answer, {0} is its name |
| `$s_ms2godot_server_streamer` | Why a server cannot be edited: its address would show on the stream |
| `$s_ms2godot_server_no_name` | Error in the dialog: the name is empty |
| `$s_ms2godot_server_no_address` | Error in the dialog: the address is empty |
| `$s_ms2godot_server_one_colon` | Error in the dialog |
| `$s_ms2godot_server_no_host` | Error in the dialog |
| `$s_ms2godot_server_host_spaces` | Error in the dialog |
| `$s_ms2godot_server_bad_port` | Error in the dialog |
| `$s_ms2godot_server_gone` | Error in the dialog |
| `$s_ms2godot_server_not_saved` | Under the list, after a change |
| `$s_ms2godot_server_not_read` | Under the list, after a change |
| `$s_ms2godot_server_choose` | Under the list: a button needs a chosen server |
| `$s_ms2godot_server_files` | Field label in the dialog of a server: which folder of game files it is played with |
| `$s_ms2godot_server_files_default` | The value there for the folder all servers use, and the button back to it |
| `$s_ms2godot_server_files_pick` | The button there that opens the choice of a folder |
| `$s_ms2godot_server_files_own` | In the list while streaming, instead of the folder: the server has its own game files |
| `$s_ms2godot_server_files_hint` | In the dialog after a folder was chosen |
| `$s_ms2godot_server_files_checking` | Under the list and in the dialog, while a folder is read |
| `$s_ms2godot_server_files_of` | Under the list, {0} is one of the next six texts: why the folder of a server cannot be used |
| `$s_ms2godot_server_files_none` | Why a folder of game files cannot be used; the setup screen says it too |
| `$s_ms2godot_server_files_gone` | The same |
| `$s_ms2godot_server_files_no_xml` | The same |
| `$s_ms2godot_server_files_no_model` | The same |
| `$s_ms2godot_server_files_unread` | The same |
| `$s_ms2godot_server_files_part` | The same: an archive that is split into parts lacks one |
| `$s_ms2godot_server_ask_global` | Question before connecting with game files of the other version, {0} is the server's name |
| `$s_ms2godot_server_ask_korean` | The same |
| `$s_ms2godot_server_ask_chinese` | The same: Chinese files on a global server |
| `$s_ms2godot_server_restarting` | Under the list, while the game starts itself again, {0} is the server's name |
| `$s_ms2godot_server_ask_close` | Question where the game cannot start itself again, {0} is the server's name |
| `$s_ms2godot_server_not_started` | Under the list |
| `$s_ms2godot_guild_choose` | Phone guild page: beside a list with nothing chosen in it |
| `$s_ms2godot_guild_none` | Phone guild page: in place of an empty list |
| `$s_ms2godot_guild_no_right` | Phone guild page: a button the player's rank may not use |
| `$s_ms2godot_guild_memo` | Phone guild page: the button that writes the player's own note in the member list |
| `$s_ms2godot_mail_wait` | Phone mail, party and guild pages: a second button while the server has not answered the first |
| `$s_ms2godot_mail_tick_first` | Phone mail page: collect or delete with no letter ticked |
| `$s_ms2godot_mail_no_ticks` | Phone mail page: "all" on a page whose letters cannot be ticked |
| `$s_ms2godot_mail_first_page` | Phone mail, party and guild pages: the page button at the first page |
| `$s_ms2godot_mail_last_page` | Phone mail, party and guild pages: the page button at the last page |
| `$s_ms2godot_mail_no_answer` | Phone mail page: reply to a letter of the game |
| `$s_ms2godot_mail_nothing_inside` | Phone mail page: collect on a letter with nothing in it |
| `$s_ms2godot_mail_offer_runs` | Phone mail page: delete on an offer that still runs |
| `$s_ms2godot_trade_open` | Phone trade page: the ground at my name while my side is not locked |
| `$s_ms2godot_trade_changed` | Phone trade page: the same at the partner's name after a change behind my lock |
| `$s_ms2godot_trade_they_changed` | Phone trade page: a note when the partner changes something behind my lock; mine may still be on |
| `$s_ms2godot_trade_mine_locked` | Phone trade page: why nothing can be moved, and the lock button, while my side is locked |
| `$s_ms2godot_trade_both_first` | Phone trade page: the last button before both sides are locked |
| `$s_ms2godot_trade_mesos` | Phone trade page: the title over the number pad |
| `$s_ms2godot_trade_put_in` | Phone trade page: the button of an item of the bag |
| `$s_ms2godot_trade_take_back` | Phone trade page: the button of an item on my side |
| `$s_ms2godot_trade_is_in` | Phone trade page: why an item of the bag cannot be put in |
| `$s_ms2godot_trade_open_bag` | Phone trade page: the button in the bag's place when the bag was closed |
| `$s_ms2godot_party_listed` | Phone party search: why the listing that stands cannot be changed |
| `$s_ms2godot_house_tools` | Phone page of the house: the tab with the building modes, the blueprints and the camera |
| `$s_ms2godot_house_home` | Phone page of the house: the tab with the owner's words, the bank and the doctor; also the name of the closed card without words |
| `$s_ms2godot_house_points` | Phone page of the house: the tab with the housing points and the house's size |
| `$s_ms2godot_house_piece` | Phone, build mode: the name of the button that opens the settings of the furnishing in front (key C) |

The full English text of each key is in `src/Ms2.Formats/World/GameStrings.cs` (`OwnFlashText`) and `OwnDialogText.cs` beside it. Tests check that every
key there is listed in this table and has a text in every language: a new key needs all of them.

### Sentences of the option pages, notices and small windows

The English stands in `OwnWordsText.cs`; here it is what the row says.

| Key | English |
|---|---|
| `$s_ms2godot_opt_camera` | Camera |
| `$s_ms2godot_opt_quick_see_through_props` | Quick see-through props |
| `$s_ms2godot_opt_trees_and_props_between_you_and_the` | Trees and props between you and the camera fade out sooner. |
| `$s_ms2godot_opt_default_on_off_the_originals_fade` | Default: On. Off = the original's fade timing. |
| `$s_ms2godot_opt_smooth_scene_camera_switches` | Smooth scene camera switches |
| `$s_ms2godot_opt_removes_the_edge_flicker_when_a_scene` | Removes the edge flicker when a scene camera starts, and blends into boss framing. |
| `$s_ms2godot_opt_default_on_off_the_originals_hard_cut` | Default: On. Off = the original's hard cut. |
| `$s_ms2godot_opt_ease_out_of_scene_cameras` | Ease out of scene cameras |
| `$s_ms2godot_opt_after_a_scene_camera_ends_the_camera` | After a scene camera ends, the camera glides back behind you in 0.3 s. |
| `$s_ms2godot_opt_default_off_off_the_originals_instant` | Default: Off. Off = the original's instant jump back. |
| `$s_ms2godot_opt_mount_and_glide_framing` | Mount and glide framing |
| `$s_ms2godot_opt_pulls_the_camera_back_on_tall_mounts` | Pulls the camera back on tall mounts and while gliding so you see more. |
| `$s_ms2godot_opt_default_off_off_the_originals_framing` | Default: Off. Off = the original's framing. |
| `$s_ms2godot_opt_void_fall_fade` | Void fall fade |
| `$s_ms2godot_opt_fades_the_screen_out_when_you_fall` | Fades the screen out when you fall off the map. |
| `$s_ms2godot_opt_default_off_off_the_original_no_fade` | Default: Off. Off = the original, no fade. |
| `$s_ms2godot_opt_smooth_wall_collision` | Smooth wall collision |
| `$s_ms2godot_opt_at_walls_the_camera_slides_in_and` | At walls the camera slides in and back out, and keeps your zoom level. |
| `$s_ms2godot_opt_default_off_off_the_originals_snap_in` | Default: Off. Off = the original's snap in at walls. |
| `$s_ms2godot_opt_smooth_follow` | Smooth follow |
| `$s_ms2godot_opt_the_camera_follows_at_an_even_pace` | The camera follows at an even pace without small jumps. |
| `$s_ms2godot_opt_default_off_off_the_originals_follow` | Default: Off. Off = the original's follow. |
| `$s_ms2godot_opt_zoom_out_in_one_go` | Zoom out in one go |
| `$s_ms2godot_opt_zooms_out_to_the_far_limit_in_one_go` | Zooms out to the far limit in one go, without the stop before the last step. |
| `$s_ms2godot_opt_default_off_off_the_originals_stop` | Default: Off. Off = the original's stop. |
| `$s_ms2godot_opt_invert_mouse_y` | Invert mouse Y |
| `$s_ms2godot_opt_swaps_up_and_down_for_mouse_look_in` | Swaps up and down for mouse look in the free and photo cameras. |
| `$s_ms2godot_opt_default_off` | Default: Off. |
| `$s_ms2godot_opt_field_of_view` | Field of view |
| `$s_ms2godot_opt_widens_or_narrows_the_field_cameras` | Widens or narrows the field camera's view angle. |
| `$s_ms2godot_opt_default_0_the_originals_angle_range` | Default: 0 (the original's angle). Range -15 to +45. |
| `$s_ms2godot_opt_max_zoom_out` | Max zoom-out |
| `$s_ms2godot_opt_lets_the_follow_camera_zoom_out` | Lets the follow camera zoom out further than the original limit. |
| `$s_ms2godot_opt_default_100_the_originals_range` | Default: 100% (the original's range). |
| `$s_ms2godot_opt_mouse_camera_speed` | Mouse camera speed |
| `$s_ms2godot_opt_speed_of_mouse_wheel_zoom_and_free` | Speed of mouse wheel zoom and free camera look. |
| `$s_ms2godot_opt_default_100_the_originals_speed` | Default: 100% (the original's speed). |
| `$s_ms2godot_opt_display` | Display |
| `$s_ms2godot_opt_sharp_ui_at_screen_resolution` | Sharp UI at screen resolution |
| `$s_ms2godot_opt_draws_the_interface_at_your_screens` | Draws the interface at your screen's resolution, so text and icons stay crisp in a large window. |
| `$s_ms2godot_opt_default_on_off_the_original_drawn_at` | Default: On. Off = the original, drawn at 1280x720 and stretched. |
| `$s_ms2godot_opt_classic_system_banners` | Classic system banners |
| `$s_ms2godot_opt_system_banners_use_the_originals` | System banners use the original's timers and repeats. |
| `$s_ms2godot_opt_default_off_off_shorter_banners` | Default: Off. Off = shorter banners without repeats. |
| `$s_ms2godot_opt_show_button_labels` | Show button labels |
| `$s_ms2godot_opt_shows_a_caption_under_each_menu` | Shows a caption under each menu button. |
| `$s_ms2godot_opt_default_on_the_original_had_no` | Default: On. The original had no captions. |
| `$s_ms2godot_opt_original_reward_toasts` | Original reward toasts |
| `$s_ms2godot_opt_reward_pop_ups_show_for_their_full` | Reward pop-ups show for their full time, one per reward. |
| `$s_ms2godot_opt_default_off_on_the_original_off` | Default: Off. On = the original. Off = repeats are counted in one pop-up. |
| `$s_ms2godot_opt_original_windows` | Original windows |
| `$s_ms2godot_opt_draws_the_bag_the_character_window` | Draws the bag, the character window, the skill book, the shop, the storage, the quest journal, the npc talk, the chat, the item tooltips, the minimap, your own buffs and the target bar as the original's own windows, which takes longer. |
| `$s_ms2godot_opt_default_off_on_the_original_chat` | Default: Off. On = the original. Chat, minimap, buffs and the target bar change at once, the rest the next time you open it. |
| `$s_ms2godot_opt_system_cursor` | System cursor |
| `$s_ms2godot_opt_your_system_draws_the_game_cursor_so` | Your system draws the game cursor, so it never lags behind the mouse. |
| `$s_ms2godot_opt_default_off_off_the_game_draws_it_as` | Default: Off. Off = the game draws it, as the original. |
| `$s_ms2godot_opt_hud_aspect_limit` | HUD aspect limit |
| `$s_ms2godot_opt_on_ultrawide_screens_keeps_the_hud_in` | On ultrawide screens, keeps the HUD in a centred 21:9 or 16:9 area. |
| `$s_ms2godot_opt_default_full_the_hud_uses_the_whole` | Default: Full (the HUD uses the whole width). |
| `$s_ms2godot_opt_full_default` | Full (Default) |
| `$s_ms2godot_opt_cursor_size` | Cursor size |
| `$s_ms2godot_opt_size_of_the_game_and_system_cursor` | Size of the game and system cursor. |
| `$s_ms2godot_opt_default_1x` | Default: 1x. |
| `$s_ms2godot_opt_1x_default` | 1x (Default) |
| `$s_ms2godot_opt_ui_scale` | UI scale |
| `$s_ms2godot_opt_scales_the_whole_interface_the_ui_is` | Scales the whole interface. The UI is vector art, so it stays sharp. |
| `$s_ms2godot_opt_default_100_range_100_to_200` | Default: 100%. Range 100 to 200%. |
| `$s_ms2godot_opt_damage_text` | Damage text |
| `$s_ms2godot_opt_spread_rapid_damage_numbers` | Spread rapid damage numbers |
| `$s_ms2godot_opt_fast_hits_alternate_left_and_right_so` | Fast hits alternate left and right so damage numbers do not stack. |
| `$s_ms2godot_opt_default_off_off_the_original` | Default: Off. Off = the original. |
| `$s_ms2godot_opt_add_up_meso_pickups` | Add up meso pickups |
| `$s_ms2godot_opt_mesos_picked_up_close_together_show` | Mesos picked up close together show as one sum. |
| `$s_ms2godot_opt_default_off_off_the_original_one` | Default: Off. Off = the original, one number per pickup. |
| `$s_ms2godot_opt_damage_number_format` | Damage number format |
| `$s_ms2godot_opt_groups_the_digits_of_damage_numbers` | Groups the digits of damage numbers, or shortens them to K, M and B. |
| `$s_ms2godot_opt_default_original` | Default: Original. |
| `$s_ms2godot_opt_original` | Original |
| `$s_ms2godot_opt_grouped_spaced` | Grouped (spaced) |
| `$s_ms2godot_opt_compact_k_m_b` | Compact (K/M/B) |
| `$s_ms2godot_opt_damage_text_size` | Damage text size |
| `$s_ms2godot_opt_size_of_damage_numbers_up_to_200` | Size of damage numbers, up to 200%. |
| `$s_ms2godot_opt_default_follows_damage_size_on_the` | Default: follows Damage Size on the Interface page. |
| `$s_ms2godot_opt_default_interface` | Default (Interface) |
| `$s_ms2godot_opt_trade` | Trade |
| `$s_ms2godot_opt_trade_summary_before_confirm` | Trade summary before confirm |
| `$s_ms2godot_opt_before_you_confirm_a_trade_shows_what` | Before you confirm a trade, shows what you give and what you get. |
| `$s_ms2godot_opt_default_on_the_original_had_no_2` | Default: On. The original had no summary. |
| `$s_ms2godot_opt_frame_rate` | Frame rate |
| `$s_ms2godot_opt_show_packet_loss_on_the_frame_rate` | Show packet loss on the frame rate meter |
| `$s_ms2godot_opt_adds_packet_loss_to_the_frame_rate` | Adds packet loss to the frame rate meter: the share of sent data that had to be resent. |
| `$s_ms2godot_opt_default_on_needs_display_fps` | Default: On. Needs Display FPS. |
| `$s_ms2godot_opt_display_monitor` | Display monitor |
| `$s_ms2godot_opt_the_monitor_the_game_uses_in_full` | The monitor the game uses in full screen and in a window. |
| `$s_ms2godot_opt_default_your_main_monitor` | Default: your main monitor. |
| `$s_ms2godot_opt_export_settings` | Export settings... |
| `$s_ms2godot_opt_saves_your_key_binds_window_layout` | Saves your key binds, window layout and options to one backup file. |
| `$s_ms2godot_opt_import_settings` | Import settings... |
| `$s_ms2godot_opt_loads_a_backup_file_your_current` | Loads a backup file. Your current files are copied aside first. |
| `$s_ms2godot_opt_settings_profiles` | Settings profiles... |
| `$s_ms2godot_opt_saves_loads_and_removes_named_sets_of` | Saves, loads and removes named sets of settings. |
| `$s_ms2godot_opt_keys_are_part_of_a_set_only_if_you` | Keys are part of a set only if you tick them. |
| `$s_ms2godot_opt_copy_info_for_a_bug_report` | Copy info for a bug report |
| `$s_ms2godot_opt_copies_the_client_version_system_and` | Copies the client version, system and display details for a bug report. |
| `$s_ms2godot_opt_holds_no_names_or_folder_paths` | Holds no names or folder paths. |
| `$s_ms2godot_opt_open_screenshot_folder` | Open screenshot folder |
| `$s_ms2godot_opt_opens_the_folder_your_screenshots_are` | Opens the folder your screenshots are saved to. |
| `$s_ms2godot_opt_open_log_folder` | Open log folder |
| `$s_ms2godot_opt_opens_the_folder_with_the_games_log` | Opens the folder with the game's log files. |
| `$s_ms2godot_opt_quick_setup` | Quick setup |
| `$s_ms2godot_opt_three_short_pages_display_controls` | Three short pages: display, controls and text size. |
| `$s_ms2godot_opt_whats_new` | What's new |
| `$s_ms2godot_opt_the_notes_of_the_last_versions` | The notes of the last versions. |
| `$s_ms2godot_opt_after_an_update_they_open_once_by` | After an update they open once by themselves. |
| `$s_ms2godot_opt_background_audio` | Background audio |
| `$s_ms2godot_opt_background_volume` | Background volume |
| `$s_ms2godot_opt_volume_while_the_game_is_in_the` | Volume while the game is in the background. |
| `$s_ms2godot_opt_default_100_needs_play_sounds_in` | Default: 100%. Needs Play Sounds in Background. |
| `$s_ms2godot_opt_volume_mix` | Volume mix |
| `$s_ms2godot_opt_night_mode` | Night mode |
| `$s_ms2godot_opt_softens_loud_hits_so_voices_stay` | Softens loud hits so voices stay clear at low volume. |
| `$s_ms2godot_opt_loud_sound_limiter` | Loud sound limiter |
| `$s_ms2godot_opt_softer_low_volume_steps` | Softer low volume steps |
| `$s_ms2godot_opt_combat_volume` | Combat volume |
| `$s_ms2godot_opt_volume_of_skills_hits_and_monsters` | Volume of skills, hits and monsters. |
| `$s_ms2godot_opt_default_100` | Default: 100%. |
| `$s_ms2godot_opt_other_players_volume` | Other players' volume |
| `$s_ms2godot_opt_volume_of_other_players_skills_hits` | Volume of other players' skills, hits, voices and instruments. |
| `$s_ms2godot_opt_music` | Music |
| `$s_ms2godot_opt_shorter_pause_between_songs` | Shorter pause between songs |
| `$s_ms2godot_opt_starts_a_maps_song_again_after_a_few` | Starts a map's song again after a few seconds, not after about 35. |
| `$s_ms2godot_opt_default_off_off_the_originals_pause` | Default: Off. Off = the original's pause. |
| `$s_ms2godot_opt_gamepad` | Gamepad |
| `$s_ms2godot_opt_invert_pad_y` | Invert pad Y |
| `$s_ms2godot_opt_swaps_up_and_down_on_the_right_stick` | Swaps up and down on the right stick. |
| `$s_ms2godot_opt_per_axis_stick_dead_zone` | Per-axis stick dead zone |
| `$s_ms2godot_opt_uses_the_original_square_dead_zone` | Uses the original square dead zone, checked per axis, instead of a round one. |
| `$s_ms2godot_opt_default_off_on_the_original` | Default: Off. On = the original. |
| `$s_ms2godot_opt_pad_radial_menu` | Pad radial menu |
| `$s_ms2godot_opt_hold_the_left_stick_button_for_a` | Hold the left stick button for a wheel of quick slots, emotes and calls. |
| `$s_ms2godot_opt_default_on_the_original_had_no_wheel` | Default: On. The original had no wheel. |
| `$s_ms2godot_opt_game_pad_button_prompts` | Game pad button prompts |
| `$s_ms2godot_opt_which_button_art_the_game_pad_prompts` | Which button art the game pad prompts use. |
| `$s_ms2godot_opt_default_original_the_games_own_art` | Default: Original (the game's own art for your pad). |
| `$s_ms2godot_opt_auto_your_pad` | Auto (your pad) |
| `$s_ms2godot_opt_generic` | Generic |
| `$s_ms2godot_opt_pad_camera_speed` | Pad camera speed |
| `$s_ms2godot_opt_speed_of_right_stick_camera_zoom` | Speed of right stick camera zoom. |
| `$s_ms2godot_opt_stick_dead_zone` | Stick dead zone |
| `$s_ms2godot_opt_how_far_the_stick_must_move_before` | How far the stick must move before the game reads it. |
| `$s_ms2godot_opt_default_20_raise_it_if_your_character` | Default: 20%. Raise it if your character drifts. |
| `$s_ms2godot_opt_rumble_strength` | Rumble strength |
| `$s_ms2godot_opt_game_pad_vibration_strength_0_turns` | Game pad vibration strength. 0% turns rumble off. |
| `$s_ms2godot_opt_pad_buttons` | Pad buttons... |
| `$s_ms2godot_opt_opens_the_game_pad_button_settings` | Opens the game pad button settings. |
| `$s_ms2godot_opt_text` | Text |
| `$s_ms2godot_opt_readable_ui_font` | Readable UI font |
| `$s_ms2godot_opt_uses_a_plain_easy_to_read_font_for` | Uses a plain, easy to read font for interface text. |
| `$s_ms2godot_opt_default_off_off_the_originals_font` | Default: Off. Off = the original's font. |
| `$s_ms2godot_opt_ui_text_size` | UI text size |
| `$s_ms2godot_opt_scales_reading_text_in_windows_the` | Scales reading text in windows. The fixed HUD keeps its size. |
| `$s_ms2godot_opt_text_to_speech` | Text-to-Speech |
| `$s_ms2godot_opt_text_to_speech_2` | Text-to-speech |
| `$s_ms2godot_opt_reads_npc_talk_pages_aloud` | Reads NPC talk pages aloud. |
| `$s_ms2godot_opt_default_off_uses_your_systems_speech` | Default: Off. Uses your system's speech voices. |
| `$s_ms2godot_opt_read_system_notices` | Read system notices |
| `$s_ms2godot_opt_reads_system_notices_aloud` | Reads system notices aloud. |
| `$s_ms2godot_opt_default_off_needs_text_to_speech` | Default: Off. Needs Text-to-speech. |
| `$s_ms2godot_opt_read_whispers_and_party_chat` | Read whispers and party chat |
| `$s_ms2godot_opt_reads_whispers_and_party_chat_aloud` | Reads whispers and party chat aloud. |
| `$s_ms2godot_opt_screen_reader` | Screen reader |
| `$s_ms2godot_opt_reads_menus_aloud_as_tab_moves_the` | Reads menus aloud as Tab moves the focus. |
| `$s_ms2godot_opt_speech_voice` | Speech voice |
| `$s_ms2godot_opt_the_voice_for_text_to_speech` | The voice for text-to-speech. |
| `$s_ms2godot_opt_default_your_systems_voice` | Default: your system's voice. |
| `$s_ms2godot_opt_speech_rate` | Speech rate |
| `$s_ms2godot_opt_how_fast_text_to_speech_talks` | How fast text-to-speech talks. |
| `$s_ms2godot_opt_default_1_0` | Default: 1.0. |
| `$s_ms2godot_opt_vision_and_motion` | Vision and Motion |
| `$s_ms2godot_opt_reduce_flashing` | Reduce flashing |
| `$s_ms2godot_opt_caps_bright_full_screen_flashes` | Caps bright full-screen flashes. |
| `$s_ms2godot_opt_reduce_ui_motion` | Reduce UI motion |
| `$s_ms2godot_opt_windows_and_pop_ups_skip_their_slides` | Windows and pop-ups skip their slides and fades. |
| `$s_ms2godot_opt_colour_blind_mode` | Colour-blind mode |
| `$s_ms2godot_opt_changes_the_colours_of_damage_numbers` | Changes the colours of damage numbers and enemy area warnings. |
| `$s_ms2godot_opt_off` | Off |
| `$s_ms2godot_opt_protanopia` | Protanopia |
| `$s_ms2godot_opt_deuteranopia` | Deuteranopia |
| `$s_ms2godot_opt_tritanopia` | Tritanopia |
| `$s_ms2godot_opt_high_contrast` | High contrast |
| `$s_ms2godot_opt_output` | Output |
| `$s_ms2godot_opt_mono_audio` | Mono audio |
| `$s_ms2godot_opt_plays_both_stereo_channels_in_each` | Plays both stereo channels in each ear. |
| `$s_ms2godot_opt_output_device` | Output device |
| `$s_ms2godot_opt_speakers_or_headphones_the_game_plays` | Speakers or headphones the game plays on. |
| `$s_ms2godot_opt_default_your_systems_output` | Default: your system's output. |
| `$s_ms2godot_opt_headphones` | Headphones |
| `$s_ms2godot_opt_headphone_spatial_audio` | Headphone spatial audio |
| `$s_ms2godot_opt_3d_sound_for_headphones_you_hear` | 3D sound for headphones: you hear where sounds come from. |
| `$s_ms2godot_opt_default_off_use_it_with_headphones` | Default: Off. Use it with headphones only. |
| `$s_ms2godot_opt_movement` | Movement |
| `$s_ms2godot_opt_stick_to_stairs_and_slopes` | Stick to stairs and slopes |
| `$s_ms2godot_opt_your_feet_stay_on_stairs_and_slopes` | Your feet stay on stairs and slopes when you run down them, instead of hopping. |
| `$s_ms2godot_opt_default_on_off_the_originals_hops` | Default: On. Off = the original's hops. |
| `$s_ms2godot_opt_bounce_off_low_ceilings` | Bounce off low ceilings |
| `$s_ms2godot_opt_a_jump_that_hits_a_low_ceiling_starts` | A jump that hits a low ceiling starts falling at once. |
| `$s_ms2godot_opt_default_off_off_the_original_which` | Default: Off. Off = the original, which slides along the ceiling. |
| `$s_ms2godot_opt_smooth_stair_steps` | Smooth stair steps |
| `$s_ms2godot_opt_your_character_and_the_camera_glide` | Your character and the camera glide over stair steps instead of popping up. |
| `$s_ms2godot_opt_default_on_off_the_originals_step` | Default: On. Off = the original's step pops. |
| `$s_ms2godot_opt_opposite_keys_last_pressed_wins` | Opposite keys: last pressed wins |
| `$s_ms2godot_opt_when_you_hold_left_and_right_or_up` | When you hold left and right (or up and down), the key pressed last moves you. |
| `$s_ms2godot_opt_default_off_off_the_original_where` | Default: Off. Off = the original, where the keys cancel out. |
| `$s_ms2godot_opt_crisp_diagonal_release` | Crisp diagonal release |
| `$s_ms2godot_opt_skips_the_short_diagonal_hold_when` | Skips the short diagonal hold when you let go of two direction keys. |
| `$s_ms2godot_opt_default_off_off_the_originals_50_ms` | Default: Off. Off = the original's 50 ms hold. |
| `$s_ms2godot_opt_responsive_rope` | Responsive rope |
| `$s_ms2godot_opt_on_ropes_and_ladders_you_turn_at_once` | On ropes and ladders you turn at once, and holding Up grabs a rope. |
| `$s_ms2godot_opt_default_off_off_the_originals_rope` | Default: Off. Off = the original's rope handling. |
| `$s_ms2godot_opt_combat` | Combat |
| `$s_ms2godot_opt_original_enemy_hit_shake` | Original enemy hit-shake |
| `$s_ms2godot_opt_enemies_shake_every_frame_when_hit_as` | Enemies shake every frame when hit, as in the original. |
| `$s_ms2godot_opt_default_off_off_a_smoother_shake` | Default: Off. Off = a smoother shake. |
| `$s_ms2godot_opt_instant_hit_feedback` | Instant hit feedback |
| `$s_ms2godot_opt_shows_a_hit_spark_and_flash_at_once` | Shows a hit spark and flash at once, before the server answers. |
| `$s_ms2godot_opt_default_off_looks_only_damage_still` | Default: Off. Looks only; damage still comes from the server. |
| `$s_ms2godot_opt_expiring_buff_debuff_pulse` | Expiring buff/debuff pulse |
| `$s_ms2godot_opt_buff_and_debuff_icons_pulse_gently_in` | Buff and debuff icons pulse gently in their last 3 seconds. |
| `$s_ms2godot_opt_projected_enemy_aoe_telegraphs` | Projected enemy AoE telegraphs |
| `$s_ms2godot_opt_enemy_area_warnings_are_drawn_onto` | Enemy area warnings are drawn onto the ground's shape, also on slopes and stairs. |
| `$s_ms2godot_opt_default_off_off_the_originals_flat` | Default: Off. Off = the original's flat decals. |
| `$s_ms2godot_opt_distinct_unusable_quickslot_cues` | Distinct unusable quickslot cues |
| `$s_ms2godot_opt_quick_slots_you_cannot_use_are_tinted` | Quick slots you cannot use are tinted by reason: no spirit, out of range and so on. |
| `$s_ms2godot_opt_default_off_off_the_originals_one` | Default: Off. Off = the original's one grey. |
| `$s_ms2godot_opt_off_bar_cooldown_tracker` | Off-bar cooldown tracker |
| `$s_ms2godot_opt_shows_cooldowns_of_skills_on_the` | Shows cooldowns of skills on the other quick slot pages. |
| `$s_ms2godot_opt_low_hp_urgency` | Low-HP urgency |
| `$s_ms2godot_opt_a_red_screen_pulse_that_grows_below` | A red screen pulse that grows below 15% HP. |
| `$s_ms2godot_opt_pulse` | Pulse |
| `$s_ms2godot_opt_pulse_audio` | Pulse + audio |
| `$s_ms2godot_opt_boss_debuff_filter` | Boss debuff filter |
| `$s_ms2godot_opt_which_debuffs_show_on_a_bosss_hp_bar` | Which debuffs show on a boss's HP bar. |
| `$s_ms2godot_opt_default_same_as_status_text` | Default: same as Status Text. |
| `$s_ms2godot_opt_default_status` | Default (Status) |
| `$s_ms2godot_opt_all` | All |
| `$s_ms2godot_opt_mine_only` | Mine only |
| `$s_ms2godot_opt_mine_raid` | Mine + raid |
| `$s_ms2godot_opt_boss_hp_format` | Boss HP format |
| `$s_ms2godot_opt_how_the_boss_hp_bar_shows_numbers` | How the boss HP bar shows numbers: units, percent or the raw value. |
| `$s_ms2godot_opt_default_compact_raw_the_original` | Default: Compact + %. Raw = the original. |
| `$s_ms2godot_opt_compact` | Compact + % |
| `$s_ms2godot_opt_commas` | Commas + % |
| `$s_ms2godot_opt_raw_original` | Raw (Original) |
| `$s_ms2godot_opt_cooldown_ready_alert` | Cooldown-ready alert |
| `$s_ms2godot_opt_a_chime_and_an_icon_flash_when_a` | A chime and an icon flash when a skill comes off cooldown. |
| `$s_ms2godot_opt_5s` | 5s+ |
| `$s_ms2godot_opt_8s` | 8s+ |
| `$s_ms2godot_opt_15s` | 15s+ |
| `$s_ms2godot_opt_30s` | 30s+ |
| `$s_ms2godot_opt_skill_effects` | Skill Effects |
| `$s_ms2godot_opt_party_effect_opacity` | Party effect opacity |
| `$s_ms2godot_opt_dims_your_partys_skill_effects_0` | Dims your party's skill effects. 0% hides them. |
| `$s_ms2godot_opt_default_100_lower_values_also_save` | Default: 100%. Lower values also save GPU time in big fights. |
| `$s_ms2godot_opt_100_default` | 100% (Default) |
| `$s_ms2godot_opt_0_hide` | 0% (Hide) |
| `$s_ms2godot_opt_other_player_effect_opacity` | Other player effect opacity |
| `$s_ms2godot_opt_dims_skill_effects_of_players_outside` | Dims skill effects of players outside your party. 0% hides them. |
| `$s_ms2godot_opt_default_100_lower_values_also_save_2` | Default: 100%. Lower values also save GPU time in towns. |
| `$s_ms2godot_opt_party_heal_buff_zones` | Party heal & buff zones |
| `$s_ms2godot_opt_keeps_party_heal_and_buff_zones` | Keeps party heal and buff zones bright when party effects are dimmed. |
| `$s_ms2godot_opt_default_full_opacity` | Default: Full opacity. |
| `$s_ms2godot_opt_full_opacity_default` | Full opacity (Default) |
| `$s_ms2godot_opt_match_party_opacity` | Match party opacity |
| `$s_ms2godot_opt_windows` | Windows |
| `$s_ms2godot_opt_remember_utility_panel_state` | Remember utility panel state |
| `$s_ms2godot_opt_keeps_the_dps_meter_quest_guide_and` | Keeps the DPS meter, quest guide and minimap open or closed as you left them. |
| `$s_ms2godot_opt_default_off_off_the_original_which_2` | Default: Off. Off = the original, which resets them. |
| `$s_ms2godot_opt_toggle_large_minimap_with_tab` | Toggle large minimap with Tab |
| `$s_ms2godot_opt_tab_opens_and_closes_the_large` | Tab opens and closes the large minimap. Esc also closes it. |
| `$s_ms2godot_opt_default_off_off_the_original_key` | Default: Off. Off = the original key. |
| `$s_ms2godot_opt_mouse_wheel_zooms_minimap` | Mouse wheel zooms minimap |
| `$s_ms2godot_opt_the_mouse_wheel_zooms_the_minimap` | The mouse wheel zooms the minimap. Shift+wheel resizes it. |
| `$s_ms2godot_opt_window_edge_snapping` | Window edge snapping |
| `$s_ms2godot_opt_windows_snap_to_screen_edges_and_to` | Windows snap to screen edges and to each other. Hold Alt to drag freely. |
| `$s_ms2godot_opt_world_map_zoom_animation` | World map zoom animation |
| `$s_ms2godot_opt_the_world_map_glides_between_zoom` | The world map glides between zoom levels. |
| `$s_ms2godot_opt_default_on_off_the_originals_jump` | Default: On. Off = the original's jump. |
| `$s_ms2godot_opt_message_box_close_fade` | Message box close fade |
| `$s_ms2godot_opt_message_boxes_fade_out_when_they` | Message boxes fade out when they close. |
| `$s_ms2godot_opt_default_on_off_the_original_which` | Default: On. Off = the original, which closes at once. |
| `$s_ms2godot_opt_message_box_key_hints` | Message box key hints |
| `$s_ms2godot_opt_message_box_buttons_show_their_key` | Message box buttons show their key, such as [Enter] or [Esc]. |
| `$s_ms2godot_opt_tooltip_delay` | Tooltip delay |
| `$s_ms2godot_opt_how_long_a_tooltip_waits_before_it` | How long a tooltip waits before it shows. |
| `$s_ms2godot_opt_default_classic_the_originals_delay` | Default: Classic (the original's delay). |
| `$s_ms2godot_opt_classic` | Classic |
| `$s_ms2godot_opt_instant` | Instant |
| `$s_ms2godot_opt_smooth` | Smooth |
| `$s_ms2godot_opt_window_animation` | Window animation |
| `$s_ms2godot_opt_speed_of_the_open_and_close_motion_of` | Speed of the open and close motion of windows. |
| `$s_ms2godot_opt_default_classic_240_ms_the_original` | Default: Classic (240 ms, the original). |
| `$s_ms2godot_opt_classic_240_ms` | Classic (240 ms) |
| `$s_ms2godot_opt_snappy_120_ms` | Snappy (120 ms) |
| `$s_ms2godot_opt_instant_0_ms` | Instant (0 ms) |
| `$s_ms2godot_opt_ui_scroll_speed` | UI scroll speed |
| `$s_ms2godot_opt_how_far_lists_and_text_move_per_mouse` | How far lists and text move per mouse wheel notch. |
| `$s_ms2godot_opt_default_classic_1_line_the_original` | Default: Classic (1 line, the original). |
| `$s_ms2godot_opt_classic_1_line` | Classic (1 line) |
| `$s_ms2godot_opt_n0_lines` | {0} lines |
| `$s_ms2godot_opt_map_pins` | Map pins... |
| `$s_ms2godot_opt_sets_names_and_removes_your_own_marks` | Sets, names and removes your own marks on this map's minimap. |
| `$s_ms2godot_opt_shift_click_on_the_minimap_sets_one` | Shift+click on the minimap sets one there. |
| `$s_ms2godot_opt_npc_talk` | NPC Talk |
| `$s_ms2godot_opt_single_click_talk_choices` | Single-click talk choices |
| `$s_ms2godot_opt_one_click_picks_an_npc_talk_choice` | One click picks an NPC talk choice. |
| `$s_ms2godot_opt_default_off_off_the_originals_select` | Default: Off. Off = the original's select, then confirm. |
| `$s_ms2godot_opt_fast_npc_talk` | Fast NPC talk |
| `$s_ms2godot_opt_npc_talk_text_shows_faster_hold_the` | NPC talk text shows faster. Hold the key to go through pages. |
| `$s_ms2godot_opt_chat` | Chat |
| `$s_ms2godot_opt_chat_timestamps` | Chat timestamps |
| `$s_ms2godot_opt_shows_your_local_time_hh_mm_in_front` | Shows your local time [HH:MM] in front of each chat line. |
| `$s_ms2godot_opt_chat_timestamps_with_seconds` | Chat timestamps with seconds |
| `$s_ms2godot_opt_adds_seconds_to_chat_timestamps` | Adds seconds to chat timestamps. |
| `$s_ms2godot_opt_default_off_needs_chat_timestamps` | Default: Off. Needs Chat timestamps. |
| `$s_ms2godot_opt_copy_chat_lines` | Copy chat lines |
| `$s_ms2godot_opt_right_click_a_chat_line_or_a_name_to` | Right-click a chat line or a name to copy it. |
| `$s_ms2godot_opt_save_chat_log_to_file` | Save chat log to file |
| `$s_ms2godot_opt_writes_your_chat_to_a_text_file_on` | Writes your chat to a text file on disk. |
| `$s_ms2godot_opt_clickable_web_links` | Clickable web links |
| `$s_ms2godot_opt_web_addresses_in_chat_can_be_clicked` | Web addresses in chat can be clicked. A box shows the address and asks before your browser opens. |
| `$s_ms2godot_opt_default_on` | Default: On. |
| `$s_ms2godot_opt_own_name_in_chat` | Own name in chat |
| `$s_ms2godot_opt_shows_your_name_or_the_whole_line_in` | Shows your name, or the whole line, in orange when another player writes your name in chat. |
| `$s_ms2godot_opt_default_name_the_original_had_no_mark` | Default: Name. The original had no mark. |
| `$s_ms2godot_opt_name` | Name |
| `$s_ms2godot_opt_whole_line` | Whole line |
| `$s_ms2godot_opt_notifications` | Notifications |
| `$s_ms2godot_opt_flash_taskbar_when_tabbed_out` | Flash taskbar when tabbed out |
| `$s_ms2godot_opt_flashes_the_taskbar_when_something` | Flashes the taskbar when something needs you while the game is in the background. |
| `$s_ms2godot_opt_desktop_notification_when_tabbed_out` | Desktop notification when tabbed out |
| `$s_ms2godot_opt_shows_a_desktop_notification_when` | Shows a desktop notification when something needs you while the game is in the background. |
| `$s_ms2godot_opt_alert_on` | Alert On |
| `$s_ms2godot_opt_alert_on_whisper` | Alert on whisper |
| `$s_ms2godot_opt_alerts_on_whispers` | Alerts on whispers. |
| `$s_ms2godot_opt_default_on_needs_a_taskbar_or_desktop` | Default: On. Needs a taskbar or desktop alert. |
| `$s_ms2godot_opt_alert_on_party_invite` | Alert on party invite |
| `$s_ms2godot_opt_alerts_on_party_invites` | Alerts on party invites. |
| `$s_ms2godot_opt_alert_on_trade_request` | Alert on trade request |
| `$s_ms2godot_opt_alerts_on_trade_requests` | Alerts on trade requests. |
| `$s_ms2godot_opt_alert_on_ready_check` | Alert on ready check |
| `$s_ms2godot_opt_alerts_on_party_and_dungeon_ready` | Alerts on party and dungeon ready checks. |
| `$s_ms2godot_opt_alert_on_guild_invite` | Alert on guild invite |
| `$s_ms2godot_opt_alerts_on_guild_invites` | Alerts on guild invites. |
| `$s_ms2godot_opt_alert_on_own_death` | Alert on own death |
| `$s_ms2godot_opt_alerts_when_your_character_dies` | Alerts when your character dies. |
| `$s_ms2godot_opt_alert_on_own_name_in_chat` | Alert on own name in chat |
| `$s_ms2godot_opt_flashes_the_taskbar_when_another` | Flashes the taskbar when another player writes your name in chat while the game is in the background. |
| `$s_ms2godot_opt_privacy` | Privacy |
| `$s_ms2godot_opt_streamer_mode` | Streamer mode |
| `$s_ms2godot_opt_hides_names_whispers_your_guild_and` | Hides names, whispers, your guild and the server name on screen. |
| `$s_ms2godot_opt_discord_rich_presence` | Discord Rich Presence |
| `$s_ms2godot_opt_shows_your_status_level_and_job_in` | Shows your status, level and job in Discord. |
| `$s_ms2godot_opt_default_off_needs_the_discord_app` | Default: Off. Needs the Discord app running. |
| `$s_ms2godot_opt_hide_map_name_in_discord` | Hide map name in Discord |
| `$s_ms2godot_opt_leaves_map_and_dungeon_names_out_of` | Leaves map and dungeon names out of Discord. |
| `$s_ms2godot_opt_screenshots` | Screenshots |
| `$s_ms2godot_opt_lossless_png_screenshots` | Lossless PNG screenshots |
| `$s_ms2godot_opt_saves_screenshots_as_lossless_png` | Saves screenshots as lossless PNG files instead of JPEG. |
| `$s_ms2godot_opt_default_off_png_files_are_larger` | Default: Off. PNG files are larger. |
| `$s_ms2godot_opt_map_and_channel_in_screenshots` | Map and channel in screenshots |
| `$s_ms2godot_opt_writes_the_map_channel_and_time_into` | Writes the map, channel and time into the screenshot file. |
| `$s_ms2godot_opt_map_name_in_screenshot_file_names` | Map name in screenshot file names |
| `$s_ms2godot_opt_adds_the_map_name_to_screenshot_file` | Adds the map name to screenshot file names. |
| `$s_ms2godot_opt_shift_screenshot_key_hides_ui` | Shift+screenshot key hides UI |
| `$s_ms2godot_opt_shift_with_the_screenshot_key_takes` | Shift with the screenshot key takes the shot without the interface. |
| `$s_ms2godot_opt_default_on_with_path_tracing_on_these` | Default: On. With path tracing on, these shots are noisier. |
| `$s_ms2godot_opt_housing` | Housing |
| `$s_ms2godot_opt_export_house_layout` | Export house layout... |
| `$s_ms2godot_opt_saves_the_cubes_of_the_house_you_are` | Saves the cubes of the house you are in to a file. |
| `$s_ms2godot_opt_only_inside_a_house` | Only inside a house. |
| `$s_ms2godot_opt_import_house_layout` | Import house layout... |
| `$s_ms2godot_opt_shows_a_saved_layout_as_a_plan_of` | Shows a saved layout as a plan of guide cubes in your house. |
| `$s_ms2godot_opt_only_inside_your_house_nothing_is` | Only inside your house. Nothing is placed for you. |
| `$s_ms2godot_opt_clear_house_layout_plan` | Clear house layout plan |
| `$s_ms2godot_opt_removes_the_plans_guide_cubes` | Removes the plan's guide cubes. |
| `$s_ms2godot_opt_backup_support` | Backup & Support |
| `$s_ms2godot_opt_check_for_client_updates` | Check for client updates |
| `$s_ms2godot_opt_checks_once_a_day_whether_a_new` | Checks once a day whether a new client version is out. |
| `$s_ms2godot_opt_default_off_takes_effect_after_a` | Default: Off. Takes effect after a restart. |
| `$s_ms2godot_opt_handheld_preset` | Handheld preset |
| `$s_ms2godot_opt_saves_battery_on_a_handheld_30_fps_15` | Saves battery on a handheld: 30 FPS, 15 in the background, FSR, no lamp shadows, no ray tracing, no screen AA, normal view distance. Your own choices come back when you switch it off. |
| `$s_ms2godot_opt_default_off_lamp_shadows_and_ray` | Default: Off. Lamp shadows and ray tracing change with the next map, path tracing at the next start. |
| `$s_ms2godot_opt_limit_frame_rate_in_background` | Limit frame rate in background |
| `$s_ms2godot_opt_caps_the_frame_rate_while_the_game_is` | Caps the frame rate while the game is in the background or minimized. |
| `$s_ms2godot_opt_frame_limit` | Frame limit |
| `$s_ms2godot_opt_caps_the_frame_rate_while_the_game_is_2` | Caps the frame rate while the game is in front. Custom allows 10 to 1000. |
| `$s_ms2godot_opt_default_off_a_cap_saves_power_and` | Default: Off. A cap saves power and heat. |
| `$s_ms2godot_opt_custom` | Custom |
| `$s_ms2godot_opt_background_limit` | Background limit |
| `$s_ms2godot_opt_the_frame_rate_cap_in_the_background` | The frame rate cap in the background. |
| `$s_ms2godot_opt_default_30_fps` | Default: 30 FPS. |
| `$s_ms2godot_opt_limit_when_idle` | Limit when idle |
| `$s_ms2godot_opt_draws_15_frames_a_second_after_this` | Draws 15 frames a second after this long without any input. The next input brings the full rate back. Never in a fight, a dungeon, a trade, while fishing or while you play music. |
| `$s_ms2godot_opt_default_off_5_minutes_with_the` | Default: Off. 5 minutes with the handheld preset. |
| `$s_ms2godot_opt_n0_minutes` | {0} minutes |
| `$s_ms2godot_opt_quality` | Quality |
| `$s_ms2godot_opt_3d_world_resolution_fsr_1` | 3D world resolution (FSR 1) |
| `$s_ms2godot_opt_draws_the_3d_world_at_a_lower` | Draws the 3D world at a lower resolution and upscales it with FSR 1. The interface stays sharp. |
| `$s_ms2godot_opt_default_off_raises_the_frame_rate_on` | Default: Off. Raises the frame rate on slow GPUs. |
| `$s_ms2godot_opt_anisotropic_filtering` | Anisotropic filtering |
| `$s_ms2godot_opt_keeps_ground_textures_sharp_at` | Keeps ground textures sharp at shallow angles. |
| `$s_ms2godot_opt_default_4x_higher_costs_a_little_gpu` | Default: 4x. Higher costs a little GPU time. |
| `$s_ms2godot_opt_screen_space_aa` | Screen-space AA |
| `$s_ms2godot_opt_smooths_jagged_edges_of_the_3d_view` | Smooths jagged edges of the 3D view. SMAA is sharper, FXAA is cheaper. |
| `$s_ms2godot_opt_view_distance` | View distance |
| `$s_ms2godot_opt_how_far_away_effects_name_tags_and` | How far away effects, name tags and shadows are drawn. |
| `$s_ms2godot_opt_default_100_the_originals_distance` | Default: 100% (the original's distance). Further costs GPU time. |
| `$s_ms2godot_opt_default_100_2` | Default (100%) |
| `$s_ms2godot_opt_max_unlimited` | Max (Unlimited) |
| `$s_ms2godot_opt_fsr_1_sharpness` | FSR 1 sharpness |
| `$s_ms2godot_opt_sharpening_for_fsr_1_0_0_is_sharpest` | Sharpening for FSR 1: 0.0 is sharpest, 2.0 is softest. |
| `$s_ms2godot_opt_default_0_2` | Default: 0.2. |
| `$s_ms2godot_opt_hdr_monitor` | HDR Monitor |
| `$s_ms2godot_opt_hdr_monitor_output` | HDR monitor output |
| `$s_ms2godot_opt_sends_hdr_to_an_hdr_monitor` | Sends HDR to an HDR monitor. |
| `$s_ms2godot_opt_default_off_needs_an_hdr_display_on` | Default: Off. Needs an HDR display on Windows or Wayland. |
| `$s_ms2godot_opt_hdr_peak_brightness` | HDR peak brightness |
| `$s_ms2godot_opt_the_brightest_highlight_your_monitor` | The brightest highlight your monitor shows. |
| `$s_ms2godot_opt_default_1000_nits_set_it_to_your` | Default: 1000 nits. Set it to your monitor's peak. |
| `$s_ms2godot_opt_hdr_paper_white` | HDR paper white |
| `$s_ms2godot_opt_brightness_of_the_interface_and_of` | Brightness of the interface and of white in normal scenes. |
| `$s_ms2godot_opt_default_200_nits` | Default: 200 nits. |
| `$s_ms2godot_opt_lighting` | Lighting |
| `$s_ms2godot_opt_day_and_night_cycle` | Day and night cycle |
| `$s_ms2godot_opt_towns_and_fields_change_with_the_time` | Towns and fields change with the time of day. |
| `$s_ms2godot_opt_default_off_takes_effect_on_the_next` | Default: Off. Takes effect on the next map. |
| `$s_ms2godot_opt_ray_traced_shadows` | Ray traced shadows |
| `$s_ms2godot_opt_sun_shadows_are_ray_traced` | Sun shadows are ray traced. |
| `$s_ms2godot_opt_default_off_needs_a_ray_tracing_gpu` | Default: Off. Needs a ray tracing GPU. Takes effect on the next map. |
| `$s_ms2godot_opt_ray_traced_ambient_occlusion` | Ray traced ambient occlusion |
| `$s_ms2godot_opt_corners_and_contact_points_get_ray` | Corners and contact points get ray traced shade. |
| `$s_ms2godot_opt_path_tracing` | Path Tracing |
| `$s_ms2godot_opt_path_tracing_2` | Path tracing |
| `$s_ms2godot_opt_light_shadows_and_light_bounces_are` | Light, shadows and light bounces are fully traced. |
| `$s_ms2godot_opt_experimental_default_off_needs_an` | Experimental. Default: Off. Needs an NVIDIA RTX 3060 or better. Takes effect after a restart. Large GPU cost. |
| `$s_ms2godot_opt_dlss_ray_reconstruction` | DLSS Ray Reconstruction |
| `$s_ms2godot_opt_your_dlss_ray_reconstruction_plugin` | Your DLSS Ray Reconstruction plugin cleans up the path tracing noise. |
| `$s_ms2godot_opt_experimental_default_off_needs_the` | Experimental. Default: Off. Needs the plugin you build yourself. Takes effect on the next map. |
| `$s_ms2godot_opt_ray_reconstruction_upscaling` | Ray Reconstruction upscaling |
| `$s_ms2godot_opt_ray_reconstruction_also_upscales_the` | Ray Reconstruction also upscales the image. |
| `$s_ms2godot_opt_experimental_default_off_needs_ray` | Experimental. Default: Off. Needs Ray Reconstruction. Takes effect on the next map. |
| `$s_ms2godot_opt_effect_glow_lights` | Effect glow lights |
| `$s_ms2godot_opt_glowing_skill_effects_light_up_the` | Glowing skill effects light up the scene. |
| `$s_ms2godot_opt_experimental_default_off_takes_effect` | Experimental. Default: Off. Takes effect on the next map. Costs GPU time. |
| `$s_ms2godot_opt_touch` | Touch |
| `$s_ms2godot_opt_left_handed_layout` | Left-handed layout |
| `$s_ms2godot_opt_swaps_the_sides_the_skill_buttons_on` | Swaps the sides: the skill buttons on the left, the stick on the right. |
| `$s_ms2godot_opt_stay_on_the_skill_page` | Stay on the skill page |
| `$s_ms2godot_opt_the_skill_buttons_stay_on_the_page` | The skill buttons stay on the page you turned to. |
| `$s_ms2godot_opt_default_off_off_back_to_the_first` | Default: Off. Off = back to the first page after a cast or 3 seconds. |
| `$s_ms2godot_opt_fade_skills_after_a_fight` | Fade skills after a fight |
| `$s_ms2godot_opt_the_skill_buttons_of_the_compact` | The skill buttons of the compact controls go faint 3 seconds after a fight. A touch on one works at once. |
| `$s_ms2godot_opt_default_on_off_always_shown` | Default: On. Off = always shown. |
| `$s_ms2godot_opt_return_to_page_1` | Return to page 1 |
| `$s_ms2godot_opt_the_compact_controls_go_back_to_the` | The compact controls go back to the first skill page 5 seconds after the last skill. |
| `$s_ms2godot_opt_default_off_off_the_page_you_turned` | Default: Off. Off = the page you turned to stays. |
| `$s_ms2godot_opt_drag_turns_the_camera` | Drag turns the camera |
| `$s_ms2godot_opt_a_drag_on_a_free_place_turns_the` | A drag on a free place turns the camera around you. Two fingers zoom in and out. |
| `$s_ms2godot_opt_default_on_the_original_has_a_fixed` | Default: On. The original has a fixed direction on each map; Off keeps it. |
| `$s_ms2godot_opt_on_screen_controls` | On-screen controls |
| `$s_ms2godot_opt_shows_a_stick_skill_buttons_and` | Shows a stick, skill buttons and action buttons on the screen. A key or a gamepad hides them until the next touch. |
| `$s_ms2godot_opt_default_auto_on_for_a_touch_device_on` | Default: Auto (on for a touch device). On also shows them at a desktop, where the mouse is one finger. |
| `$s_ms2godot_opt_auto` | Auto |
| `$s_ms2godot_opt_on` | On |
| `$s_ms2godot_opt_phone_windows` | Phone windows |
| `$s_ms2godot_opt_draws_windows_large_enough_for_a` | Draws windows large enough for a finger, the bag and the npc talk in a layout of their own. A window that is open keeps its form. |
| `$s_ms2godot_opt_default_auto_large_on_a_phone` | Default: Auto (large on a phone, somewhat larger on a tablet, off at a desktop). On also uses the phone's windows at a desktop. |
| `$s_ms2godot_opt_menu_icons` | Menu icons |
| `$s_ms2godot_opt_the_corner_of_the_game_menus_icons` | The corner of the game menu's icons: the stick's, which leaves the other one to the skill buttons, or under the skill buttons. |
| `$s_ms2godot_opt_default_beside_the_stick` | Default: Beside the stick. |
| `$s_ms2godot_opt_beside_the_stick` | Beside the stick |
| `$s_ms2godot_opt_below_the_skills` | Below the skills |
| `$s_ms2godot_opt_compact_quests_and_party` | Compact quests and party |
| `$s_ms2godot_opt_the_quest_tracker_folds_to_the_traced` | The quest tracker folds to the traced quest and its goal, below the party's members. A tap opens the whole list, a tap beside it closes it. It needs the native windows (Original windows off). |
| `$s_ms2godot_opt_default_auto_on_for_a_phone_off_for_a` | Default: Auto (on for a phone, off for a tablet). Off = the original's places and sizes. |
| `$s_ms2godot_opt_compact_controls` | Compact controls |
| `$s_ms2godot_opt_shows_less_on_the_screen_one_menu` | Shows less on the screen: one menu icon, a small map, six skills on four pages round a large attack button, and at most five buffs. Tap the menu, the map or the health globe for the rest. |
| `$s_ms2godot_opt_default_on_phones_tablets_have_the` | Default: On phones. Tablets have the full version. |
| `$s_ms2godot_opt_on_phones` | On phones |
| `$s_ms2godot_opt_always` | Always |
| `$s_ms2godot_opt_never` | Never |
| `$s_ms2godot_opt_compact_chat` | Compact chat |
| `$s_ms2godot_opt_the_chat_is_one_line_and_a_button` | The chat is one line and a button until you tap it. Group chats are tabs of it. |
| `$s_ms2godot_opt_default_auto_on_for_a_phone_off_for_a_2` | Default: Auto (on for a phone, off for a tablet). Off = the original's chat windows. |
| `$s_ms2godot_opt_item_button_1` | Item button 1 |
| `$s_ms2godot_opt_the_quick_slot_of_the_first_small` | The quick slot of the first small button above the skills. |
| `$s_ms2godot_opt_default_next_item_the_first_quick` | Default: Next item (the first quick slot that holds an item). |
| `$s_ms2godot_opt_next_item` | Next item |
| `$s_ms2godot_opt_slot_n0` | Slot {0} |
| `$s_ms2godot_opt_item_button_2` | Item button 2 |
| `$s_ms2godot_opt_the_quick_slot_of_the_second_small` | The quick slot of the second small button above the skills. |
| `$s_ms2godot_opt_default_next_item_the_second_quick` | Default: Next item (the second quick slot that holds an item). |
| `$s_ms2godot_opt_button_size` | Button size |
| `$s_ms2godot_opt_size_of_the_on_screen_stick_and` | Size of the on-screen stick and buttons. |
| `$s_ms2godot_opt_default_100_range_90_to_150` | Default: 100%. Range 90 to 150%. |
| `$s_ms2godot_opt_button_opacity` | Button opacity |
| `$s_ms2godot_opt_how_solid_the_on_screen_controls_are` | How solid the on-screen controls are drawn. |
| `$s_ms2godot_opt_default_80_range_30_to_100` | Default: 80%. Range 30 to 100%. |
| `$s_ms2godot_opt_chain_button` | Chain Button |
| `$s_ms2godot_opt_chain_button_2` | Chain button |
| `$s_ms2godot_opt_turns_one_skill_button_into_a_chain` | Turns one skill button into a chain button: each press uses the first of its slots that is ready. One press is one use. |
| `$s_ms2godot_opt_large_button` | Large button |
| `$s_ms2godot_opt_button_n0` | Button {0} |
| `$s_ms2godot_opt_chain_first` | Chain: first |
| `$s_ms2godot_opt_the_quick_slot_the_chain_button_tries` | The quick slot the chain button tries first. |
| `$s_ms2godot_opt_default_none` | Default: None. |
| `$s_ms2godot_opt_none` | None |
| `$s_ms2godot_opt_chain_second` | Chain: second |
| `$s_ms2godot_opt_the_quick_slot_the_chain_button_tries_2` | The quick slot the chain button tries second. |
| `$s_ms2godot_opt_chain_third` | Chain: third |
| `$s_ms2godot_opt_the_quick_slot_the_chain_button_tries_3` | The quick slot the chain button tries third. |
| `$s_ms2godot_opt_chain_fourth` | Chain: fourth |
| `$s_ms2godot_opt_the_quick_slot_the_chain_button_tries_4` | The quick slot the chain button tries last. |
| `$s_ms2godot_opt_ground_stairs_ropes_and_movement_keys` | Ground, stairs, ropes and movement keys. |
| `$s_ms2godot_opt_hit_feedback_combat_cues_and_skill` | Hit feedback, combat cues and skill effects. |
| `$s_ms2godot_opt_windows_the_minimap_message_boxes_and` | Windows, the minimap, message boxes and NPC talk. |
| `$s_ms2godot_opt_chat_timestamps_copying_and_the_chat` | Chat timestamps, copying and the chat log. |
| `$s_ms2godot_opt_taskbar_and_desktop_alerts_and_what` | Taskbar and desktop alerts, and what raises them. |
| `$s_ms2godot_opt_streamer_mode_and_the_discord_status` | Streamer mode and the Discord status. |
| `$s_ms2godot_opt_screenshot_format_details_and_folder` | Screenshot format, details and folder. |
| `$s_ms2godot_opt_save_load_and_clear_your_house_layout` | Save, load and clear your house layout. |
| `$s_ms2godot_opt_settings_backup_bug_reports_logs_and` | Settings backup, bug reports, logs and setup. |
| `$s_ms2godot_opt_performance` | Performance |
| `$s_ms2godot_opt_frame_rate_limits_and_render_quality` | Frame rate limits and render quality. |
| `$s_ms2godot_opt_hdr_output_and_its_brightness` | HDR output and its brightness. |
| `$s_ms2godot_opt_day_and_night_ray_traced_shadows_and` | Day and night, ray traced shadows and path tracing. |
| `$s_ms2godot_opt_gamepad_settings` | Gamepad Settings |
| `$s_ms2godot_opt_sticks_camera_rumble_and_button` | Sticks, camera, rumble and button prompts for a gamepad. |
| `$s_ms2godot_opt_on_screen_stick_skill_buttons_and` | On-screen stick, skill buttons and camera for a touch screen. |
| `$s_ms2godot_say_check_the_trade_before_you_confirm` | Check the trade before you confirm. |
| `$s_ms2godot_say_you_give` | You give |
| `$s_ms2godot_say_you_get` | You get |
| `$s_ms2godot_say_nothing` | Nothing |
| `$s_ms2godot_say_the_other_side_changed_its_offer` | The other side changed its offer since you first locked. |
| `$s_ms2godot_say_you_get_nothing_in_this_trade` | You get nothing in this trade. |
| `$s_ms2godot_say_your_bag_is_too_full_for_all_of_this` | Your bag is too full for all of this. What does not fit may be lost. |
| `$s_ms2godot_say_new` | (new) |
| `$s_ms2godot_say_no_longer_offered` | No longer offered: |
| `$s_ms2godot_say_and_n0_more` | and {0} more |
| `$s_ms2godot_say_n0_item` | {0} item |
| `$s_ms2godot_say_n0_items` | {0} items |
| `$s_ms2godot_say_n0_mesos` | {0} mesos |
| `$s_ms2godot_say_fee_n0` | (fee {0}) |
| `$s_ms2godot_say_was_n0` | (was {0}) |
| `$s_ms2godot_say_limit_break_n0` | limit break {0} |
| `$s_ms2godot_say_item_n0` | Item {0} |
| `$s_ms2godot_say_the_server_closed_the_session_return` | The server closed the session. Return to login to reconnect. |
| `$s_ms2godot_say_could_not_reconnect_after_multiple` | Could not reconnect after multiple attempts. Check your connection or return to login. |
| `$s_ms2godot_say_network_is_unreachable_check_your` | Network is unreachable. Check your internet connection. |
| `$s_ms2godot_say_connection_dropped_due_to_a_network` | Connection dropped due to a network reset. Try reconnecting. |
| `$s_ms2godot_say_connection_was_aborted_by_your` | Connection was aborted by your network or firewall. Try reconnecting. |
| `$s_ms2godot_say_connection_was_reset_by_the_server` | Connection was reset by the server. Check your internet or server status and reconnect. |
| `$s_ms2godot_say_connection_timed_out_check_your` | Connection timed out. Check your internet connection or server status. |
| `$s_ms2godot_say_server_refused_the_connection_the` | Server refused the connection. The server may be offline or restarting. |
| `$s_ms2godot_say_server_host_is_down_check_server` | Server host is down. Check server status and try again later. |
| `$s_ms2godot_say_server_host_is_unreachable_check_your` | Server host is unreachable. Check your internet connection or firewall. |
| `$s_ms2godot_say_server_address_could_not_be_resolved` | Server address could not be resolved. Check your DNS or server hostname. |
| `$s_ms2godot_say_temporary_dns_lookup_failure_wait_a` | Temporary DNS lookup failure. Wait a moment and try again. |
| `$s_ms2godot_say_check_your_internet_connection_or` | Check your internet connection or server status and try again. |
| `$s_ms2godot_say_disconnected_error_n0` | Disconnected (error {0}). |
| `$s_ms2godot_say_error_n0` | (error {0}) |
| `$s_ms2godot_say_map_transfer_failed_error_n0_please` | Map transfer failed (error {0}). Please try again in a moment. |
| `$s_ms2godot_say_login_failed_error_n0_please_try` | Login failed (error {0}). Please try again or check server status. |
| `$s_ms2godot_say_unexpected_login_error_code_n0_error` | Unexpected login error (code {0}, error {1}). Please try again. |
| `$s_ms2godot_say_unexpected_login_error_code_n0_please` | Unexpected login error (code {0}). Please try again. |
| `$s_ms2godot_say_photo_mode_is_disabled_in_pvp_arena` | Photo Mode is disabled in PvP, arena, and survival areas. |
| `$s_ms2godot_say_photo_mode_is_disabled_in_minigame` | Photo Mode is disabled in minigame and event fields. |
| `$s_ms2godot_say_photo_mode_is_disabled_in_maze_and` | Photo Mode is disabled in maze and hidden-path areas. |
| `$s_ms2godot_say_photo_mode_cannot_be_used_while_in` | Photo Mode cannot be used while in combat. |
| `$s_ms2godot_say_stand_still_on_the_ground_to_use` | Stand still on the ground to use Photo Mode. |
| `$s_ms2godot_say_photo_mode_cannot_be_used_during` | Photo Mode cannot be used during cutscenes or scripted cameras. |
| `$s_ms2godot_say_photo_mode_cannot_be_used_while` | Photo Mode cannot be used while incapacitated. |
| `$s_ms2godot_say_photo_mode_is_not_available_right_now` | Photo Mode is not available right now. |
| `$s_ms2godot_say_enter_a_house_to_save_its_layout` | Enter a house to save its layout. |
| `$s_ms2godot_say_this_house_has_no_placed_cubes_to` | This house has no placed cubes to save. |
| `$s_ms2godot_say_the_house_layout_plan_was_cleared` | The house layout plan was cleared. |
| `$s_ms2godot_say_there_is_no_house_layout_plan_to` | There is no house layout plan to clear. |
| `$s_ms2godot_say_house_layout_saved_n0_cube` | House layout saved: {0} cube. |
| `$s_ms2godot_say_house_layout_saved_n0_cubes` | House layout saved: {0} cubes. |
| `$s_ms2godot_say_n0_cube_outside_the_area_was_left_out` | {0} cube outside the area was left out. |
| `$s_ms2godot_say_n0_cubes_outside_the_area_were_left` | {0} cubes outside the area were left out. |
| `$s_ms2godot_say_the_house_layout_could_not_be_saved` | The house layout could not be saved. |
| `$s_ms2godot_say_this_file_is_not_a_house_layout_that` | This file is not a house layout that can be loaded. |
| `$s_ms2godot_say_house_layout_loaded` | House layout loaded |
| `$s_ms2godot_say_n0_cube_n1` | {0} cube: {1}. |
| `$s_ms2godot_say_n0_cubes_n1` | {0} cubes: {1}. |
| `$s_ms2godot_say_n0_built` | {0} built |
| `$s_ms2godot_say_n0_to_place` | {0} to place |
| `$s_ms2godot_say_n0_to_turn` | {0} to turn |
| `$s_ms2godot_say_n0_where_other_items_stand` | {0} where other items stand |
| `$s_ms2godot_say_n0_outside_this_house` | {0} outside this house |
| `$s_ms2godot_say_n0_cube_the_plan_shows_in_your_own` | {0} cube. The plan shows in your own house. |
| `$s_ms2godot_say_n0_cubes_the_plan_shows_in_your_own` | {0} cubes. The plan shows in your own house. |
| `$s_ms2godot_say_n0_entry_of_the_file_was_left_out` | {0} entry of the file was left out. |
| `$s_ms2godot_say_n0_entries_of_the_file_were_left_out` | {0} entries of the file were left out. |
| `$s_ms2godot_say_n0_attached_cube_hangs_on_a_cube_the` | {0} attached cube hangs on a cube the file does not list (it may be the house's own). |
| `$s_ms2godot_say_n0_attached_cubes_hang_on_a_cube_the` | {0} attached cubes hang on a cube the file does not list (it may be the house's own). |
| `$s_ms2godot_say_your_furnishing_storage_holds_every` | Your furnishing storage holds every item still needed. |
| `$s_ms2godot_say_missing_items` | Missing items: |
| `$s_ms2godot_say_and_n0_more_see_the_chat_log` | and {0} more (see the chat log) |
| `$s_ms2godot_say_house_layout_items_missing_from_your` | House layout: items missing from your furnishing storage |
| `$s_ms2godot_say_needs_n0_stored_n1` | (needs {0}, stored {1}) |
| `$s_ms2godot_say_whisper` | Whisper |
| `$s_ms2godot_say_you_received_a_whisper` | You received a whisper. |
| `$s_ms2godot_say_party_invite` | Party invite |
| `$s_ms2godot_say_party_invite_from_n0` | Party invite from {0}. |
| `$s_ms2godot_say_you_received_a_party_invite` | You received a party invite. |
| `$s_ms2godot_say_trade_request` | Trade request |
| `$s_ms2godot_say_trade_request_from_n0` | Trade request from {0}. |
| `$s_ms2godot_say_you_received_a_trade_request` | You received a trade request. |
| `$s_ms2godot_say_ready_check` | Ready check |
| `$s_ms2godot_say_a_party_or_dungeon_ready_check` | A party or dungeon ready check started. |
| `$s_ms2godot_say_guild_invite` | Guild invite |
| `$s_ms2godot_say_guild_invite_to_n0` | Guild invite to {0}. |
| `$s_ms2godot_say_you_received_a_guild_invite` | You received a guild invite. |
| `$s_ms2godot_say_character_died` | Character died |
| `$s_ms2godot_say_your_character_has_died` | Your character has died. |
| `$s_ms2godot_say_n0_wrote_your_name_in_chat` | {0} wrote your name in chat. |
| `$s_ms2godot_say_your_name_was_written_in_chat` | Your name was written in chat. |
| `$s_ms2godot_say_this_map_has_all_its_12_pins` | This map has all its 12 pins. |
| `$s_ms2godot_say_enter_a_name_first` | Enter a name first. |
| `$s_ms2godot_say_this_pin_is_gone` | This pin is gone. |
| `$s_ms2godot_say_the_pin_could_not_be_saved` | The pin could not be saved. |
| `$s_ms2godot_say_pins_are_kept_for_characters_in_the` | Pins are kept for characters in the game only. |
| `$s_ms2godot_say_pin_n0` | Pin {0} |
| `$s_ms2godot_say_map_pins_2` | Map pins |
| `$s_ms2godot_say_no_pins_on_this_map_yet` | No pins on this map yet. |
| `$s_ms2godot_say_choose_a_pin_first` | Choose a pin first. |
| `$s_ms2godot_say_shift_click_on_the_minimap_sets_a_pin` | Shift+click on the minimap sets a pin there. |
| `$s_ms2godot_say_choose_a_pin_to_rename_or_remove_it` | Choose a pin to rename or remove it. |
| `$s_ms2godot_say_pin_my_place_sets_a_pin_where_you` | "Pin my place" sets a pin where you stand. |
| `$s_ms2godot_say_the_pin_is_set` | The pin is set. |
| `$s_ms2godot_say_renamed` | Renamed. |
| `$s_ms2godot_say_removed` | Removed. |
| `$s_ms2godot_say_rename` | Rename |
| `$s_ms2godot_say_pin_my_place` | Pin my place |
| `$s_ms2godot_say_remove` | Remove |
| `$s_ms2godot_say_remove_n0` | Remove "{0}"? |
| `$s_ms2godot_say_this_map_has_no_minimap` | This map has no minimap. |
| `$s_ms2godot_say_the_original_minimap_has_no_pins` | The original minimap has no pins. |
| `$s_ms2godot_say_you_left_this_map` | You left this map. |
| `$s_ms2godot_say_your_place_is_not_on_the_minimap` | Your place is not on the minimap. |
| `$s_ms2godot_say_settings_profiles_2` | Settings profiles |
| `$s_ms2godot_say_no_profiles_yet_enter_a_name_and_save` | No profiles yet. Enter a name and save. |
| `$s_ms2godot_say_choose_a_profile_first` | Choose a profile first. |
| `$s_ms2godot_say_keys_can_be_saved_in_the_game_only` | Keys can be saved in the game only. |
| `$s_ms2godot_say_the_display_was_put_back` | The display was put back. |
| `$s_ms2godot_say_a_profile_holds_all_your_options` | A profile holds all your options. |
| `$s_ms2godot_say_choose_a_profile_to_load_or_remove_it` | Choose a profile to load or remove it. |
| `$s_ms2godot_say_loading_replaces_your_current` | Loading replaces your current settings. |
| `$s_ms2godot_say_profile_n0` | Profile {0} |
| `$s_ms2godot_say_save` | Save |
| `$s_ms2godot_say_load` | Load |
| `$s_ms2godot_say_with_keys` | With keys |
| `$s_ms2godot_say_replace_n0` | Replace "{0}"? |
| `$s_ms2godot_say_replace` | Replace |
| `$s_ms2godot_say_not_saved_n0` | Not saved: {0} |
| `$s_ms2godot_say_saved` | Saved. |
| `$s_ms2godot_say_not_removed_n0` | Not removed: {0} |
| `$s_ms2godot_say_not_loaded_n0` | Not loaded: {0} |
| `$s_ms2godot_say_loaded` | Loaded. |
| `$s_ms2godot_say_keep` | Keep |
| `$s_ms2godot_say_revert` | Revert |
| `$s_ms2godot_say_remove_a_profile_first` | Remove a profile first. |
| `$s_ms2godot_say_some_display_settings_apply_on_the` | Some display settings apply on the next map. |
| `$s_ms2godot_say_the_language_changes_at_the_next` | The language changes at the next login or character select. |
| `$s_ms2godot_say_the_keys_apply_when_the_character` | The keys apply when the character enters the game. |
| `$s_ms2godot_say_restart_the_game_to_use_all_imported` | Restart the game to use all imported settings. |
| `$s_ms2godot_say_keep_these_display_settings` | Keep these display settings? |
| `$s_ms2godot_say_camera_shake_strength_n0` | Camera Shake Strength: {0}% |
| `$s_ms2godot_say_camera_shake_strength_n0_locked` | Camera Shake Strength: {0}% (locked) |
| `$s_ms2godot_say_go_to_the_first_match` | Go to the first match |
| `$s_ms2godot_say_set_in_local_cfg` | Set in local.cfg. |
| `$s_ms2godot_say_set_by_the_environment_n0` | Set by the environment ({0}). |
| `$s_ms2godot_say_set_by_the_launch_option_n0` | Set by the launch option ({0}). |
| `$s_ms2godot_say_set_by_the_handheld_preset` | Set by the handheld preset. |
| `$s_ms2godot_say_needs_an_nvidia_gpu_with_ray_tracing` | Needs an NVIDIA GPU with ray tracing. |
| `$s_ms2godot_say_needs_a_gpu_with_ray_queries` | Needs a GPU with ray queries. |
| `$s_ms2godot_say_off_while_path_tracing_runs` | Off while path tracing runs. |
| `$s_ms2godot_say_needs_discord_app_id_in_settings_cfg` | Needs [discord] app_id in settings.cfg. |
| `$s_ms2godot_say_needs_the_games_own_engine_build` | Needs the game's own engine build. |
| `$s_ms2godot_say_not_available_on_this_system` | Not available on this system. |
| `$s_ms2godot_say_works_with_stereo_output_headphones` | Works with stereo output (headphones). |
| `$s_ms2godot_say_no_system_text_to_speech_voices_found` | No system text-to-speech voices found. |
| `$s_ms2godot_say_primary_default` | Primary (Default) |
| `$s_ms2godot_say_monitor_n0_disconnected` | Monitor {0} (Disconnected) |
| `$s_ms2godot_say_monitor_n0_n1` | Monitor {0} ({1}) |
| `$s_ms2godot_say_monitor_n0_n1_primary` | Monitor {0} ({1}, Primary) |
| `$s_ms2godot_say_n0_not_installed` | {0} (not installed) |
| `$s_ms2godot_say_auto_match_language` | Auto (match language) |
| `$s_ms2godot_say_text_size_speech_and_vision_aids` | Text size, speech and vision aids |
| `$s_ms2godot_say_accessibility` | Accessibility |
| `$s_ms2godot_say_design_lab` | Design Lab |
| `$s_ms2godot_say_start` | Start |
| `$s_ms2godot_say_stop` | Stop |
| `$s_ms2godot_say_delete` | Delete |
| `$s_ms2godot_say_type_a_project_name_in_the_box_first` | Type a project name in the box first. |
| `$s_ms2godot_say_the_project_is_still_loading_try` | The project is still loading. Try again in a moment. |
| `$s_ms2godot_say_no_projects_saved_yet` | No projects saved yet. |
| `$s_ms2godot_say_start_puts_the_saved_project_back_and` | Start puts the saved project back and removes the cubes you placed since the last save. Start anyway? |
| `$s_ms2godot_say_loading_replaces_the_cubes_in_this` | Loading replaces the cubes in this room, and the ones you placed since the last save are lost. Load anyway? |
| `$s_ms2godot_say_loading_this_project_again_puts_its` | Loading this project again puts its saved script back, and the script text you did not save is lost. Load anyway? |
| `$s_ms2godot_say_loading_replaces_the_cubes_in_this_2` | Loading replaces the cubes in this room and puts the saved script back. The cubes and the script text you did not save are lost. Load anyway? |
| `$s_ms2godot_say_delete_this_project_this_cannot_be` | Delete this project? This cannot be undone. |
| `$s_ms2godot_say_that_project_name_cannot_be_used_use` | That project name cannot be used. Use 1 to 30 letters or numbers. |
| `$s_ms2godot_say_the_script_is_too_long_to_keep_in_a` | The script is too long to keep in a project. |
| `$s_ms2godot_say_too_many_cubes_for_one_project` | Too many cubes for one project. |
| `$s_ms2godot_say_you_already_have_the_most_projects` | You already have the most projects. Delete one first. |
| `$s_ms2godot_say_that_project_no_longer_exists` | That project no longer exists. |
| `$s_ms2godot_say_the_project_could_not_be_stored_try` | The project could not be stored. Try again. |
| `$s_ms2godot_say_projects_work_only_inside_your_own` | Projects work only inside your own Design Lab. |
| `$s_ms2godot_say_save_or_load_a_project_first` | Save or load a project first. |
| `$s_ms2godot_say_the_projects_script_did_not_start` | The project's script did not start. |
| `$s_ms2godot_say_wait_a_moment_then_try_again` | Wait a moment, then try again. |
| `$s_ms2godot_say_you_can_publish_once_every_10_minutes` | You can publish once every 10 minutes. |
| `$s_ms2godot_say_clear_this_version_of_the_project` | Clear this version of the project first. |
| `$s_ms2godot_say_you_already_rated_this_version` | You already rated this version. |
| `$s_ms2godot_say_a_rating_is_1_5` | A rating is 1-5. |
| `$s_ms2godot_say_that_is_your_own_project` | That is your own project. |
| `$s_ms2godot_say_you_already_reported_this_project` | You already reported this project. |
| `$s_ms2godot_say_give_a_report_reason_of_1_5` | Give a report reason of 1-5. |
| `$s_ms2godot_say_this_published_project_is_hidden` | This published project is hidden. |
| `$s_ms2godot_say_only_a_gm_may_hide_or_unhide_a` | Only a GM may hide or unhide a published project. |
| `$s_ms2godot_say_a_published_project_is_played_not` | A published project is played, not saved. Load one of your own projects first. |
| `$s_ms2godot_say_publish` | Publish |
| `$s_ms2godot_say_browse` | Browse |
| `$s_ms2godot_say_script` | Script |
| `$s_ms2godot_say_play` | Play |
| `$s_ms2godot_say_rate` | Rate |
| `$s_ms2godot_say_report` | Report |
| `$s_ms2godot_say_withdraw` | Withdraw |
| `$s_ms2godot_say_hide` | Hide |
| `$s_ms2godot_say_unhide` | Unhide |
| `$s_ms2godot_say_search` | Search |
| `$s_ms2godot_say_clear` | Clear |
| `$s_ms2godot_say_cancel` | Cancel |
| `$s_ms2godot_say_a_description_is_at_most_200` | A description is at most 200 characters on one line. |
| `$s_ms2godot_say_a_search_is_at_most_30_characters` | A search is at most 30 characters. |
| `$s_ms2godot_say_description_of_n0_one_line_up_to_200` | Description of {0} (one line, up to 200 characters): |
| `$s_ms2godot_say_published_projects` | Published Projects |
| `$s_ms2godot_say_author` | Author |
| `$s_ms2godot_say_project` | Project |
| `$s_ms2godot_say_rating` | Rating |
| `$s_ms2godot_say_newest` | Newest |
| `$s_ms2godot_say_top_rated` | Top Rated |
| `$s_ms2godot_say_friends` | Friends |
| `$s_ms2godot_say_mine` | Mine |
| `$s_ms2godot_say_offensive` | Offensive |
| `$s_ms2godot_say_copied` | Copied |
| `$s_ms2godot_say_broken` | Broken |
| `$s_ms2godot_say_spam` | Spam |
| `$s_ms2godot_say_other` | Other |
| `$s_ms2godot_say_select_a_published_project_to_see_it` | Select a published project to see it here. |
| `$s_ms2godot_say_no_published_projects_here` | No published projects here. |
| `$s_ms2godot_say_your_rating_for_this_version` | Your rating for this version: |
| `$s_ms2godot_say_why_do_you_report_this_project` | Why do you report this project? |
| `$s_ms2godot_say_hidden_only_you_and_gms_can_see_or` | Hidden: only you and GMs can see or play it. |
| `$s_ms2godot_say_no_description` | (no description) |
| `$s_ms2godot_say_version_n0_n1_cubes_script_n2_b` | Version {0}, {1} cubes, script {2} B |
| `$s_ms2godot_say_not_rated_yet` | Not rated yet |
| `$s_ms2godot_say_rating_n0` | Rating {0} |
| `$s_ms2godot_say_cleared_once` | Cleared once |
| `$s_ms2godot_say_cleared_n0_times` | Cleared {0} times |
| `$s_ms2godot_say_you_cleared_this_version_and_rated_it` | You cleared this version and rated it {0}. |
| `$s_ms2godot_say_you_cleared_this_version_you_can_rate` | You cleared this version. You can rate it. |
| `$s_ms2godot_say_clear_this_version_to_rate_it` | Clear this version to rate it. |
| `$s_ms2godot_say_script_n0` | Script: {0} |
| `$s_ms2godot_say_the_script_is_over_n0_bytes_shorten` | The script is over {0} bytes. Shorten it before saving. |
| `$s_ms2godot_say_no_script_errors` | No script errors. |
| `$s_ms2godot_say_script_errors` | Script errors: |
| `$s_ms2godot_say_save_or_load_a_project_in_the_console` | Save or load a project in the console first, then open the script. |
| `$s_ms2godot_say_the_console_is_closed_so_nothing_was` | The console is closed, so nothing was sent. Enter your design lab again to open it. |
| `$s_ms2godot_say_the_script_has_no_changes_to_save` | The script has no changes to save. |
| `$s_ms2godot_say_the_saved_script_of_this_project_is` | The saved script of this project is not loaded here, so the box is empty. |
| `$s_ms2godot_say_the_saved_script_of_this_project_n0` | The saved script of this project ({0} bytes) is not loaded here, so the box is empty. |
| `$s_ms2godot_say_the_projects_saved_script_is_not_the` | The project's saved script is not the text in the box. |
| `$s_ms2godot_say_this_project_already_has_a_saved` | This project already has a saved script that this window does not show. Replace it with the text in the box? |
| `$s_ms2godot_say_this_project_already_has_a_saved_2` | This project already has a saved script ({0} bytes) that this window does not show. Replace it with the text in the box? |
| `$s_ms2godot_say_the_projects_saved_script_changed` | The project's saved script changed after you started typing. Replace it with the text in the box? |
| `$s_ms2godot_say_the_new_script_is_empty_remove_the` | The new script is empty. Remove the project's saved script? |
| `$s_ms2godot_say_open_file` | Open file |
| `$s_ms2godot_say_run` | Run |
| `$s_ms2godot_say_prev` | Prev |
| `$s_ms2godot_say_next` | Next |
| `$s_ms2godot_say_page_n0_of_n1` | Page {0} of {1} |
| `$s_ms2godot_say_the_design_lab_answered_with_an` | The Design Lab answered with an unknown result ({0}). |
| `$s_ms2godot_say_the_design_lab_sent_an_answer_this` | The Design Lab sent an answer this client cannot read. |
| `$s_ms2godot_say_script_started` | Script started. |
| `$s_ms2godot_say_n0_cubes_n1_b` | ({0} cubes, {1} B) |
| `$s_ms2godot_say_the_script_is_longer_than_65535_bytes` | The script is longer than 65535 bytes, so it was not sent. |
| `$s_ms2godot_say_the_script_file_could_not_be_read` | The script file could not be read. |
| `$s_ms2godot_say_controls` | Controls |
| `$s_ms2godot_say_text_size` | Text size |
| `$s_ms2godot_say_quick_setup_everything_here_can_be` | Quick setup. Everything here can be changed later in the options. Left and right change a choice. |
| `$s_ms2godot_say_skip` | Skip |
| `$s_ms2godot_say_back` | Back |
| `$s_ms2godot_say_done` | Done |
| `$s_ms2godot_say_screen_mode` | Screen mode |
| `$s_ms2godot_say_resolution` | Resolution |
| `$s_ms2godot_say_a_larger_ui_scale_helps_on_1440p_and` | A larger UI scale helps on 1440p and 4K screens. |
| `$s_ms2godot_say_play_with` | Play with |
| `$s_ms2godot_say_button_prompts` | Button prompts |
| `$s_ms2godot_say_steam_deck_found_the_pad_and_its` | Steam Deck found: the pad and its button prompts are chosen. |
| `$s_ms2godot_say_key_and_pad_bindings_are_in_the` | Key and pad bindings are in the options' key settings. |
| `$s_ms2godot_say_the_quick_brown_fox_jumps_over_the` | The quick brown fox jumps over the lazy dog. |
| `$s_ms2godot_say_this_display_mode_cannot_be_used_here` | This display mode cannot be used here. |
| `$s_ms2godot_say_keep_this_display_it_goes_back_in_n0` | Keep this display? It goes back in {0} s. |
| `$s_ms2godot_say_window` | Window |
| `$s_ms2godot_say_full_window_borderless` | Full window (borderless) |
| `$s_ms2godot_say_full_screen` | Full screen |
| `$s_ms2godot_say_keyboard_and_mouse` | Keyboard and mouse |
| `$s_ms2godot_say_game_pad` | Game pad |
| `$s_ms2godot_say_export_settings_2` | Export Settings |
| `$s_ms2godot_say_import_settings_2` | Import Settings |
| `$s_ms2godot_say_includes_keybinds_keyboard_and_pad_ui` | Includes keybinds (keyboard and pad), UI layout (dialog positions, chat tabs), GameOption.xml and settings.cfg. |
| `$s_ms2godot_say_restores_settings_keybinds_and_per` | Restores settings, keybinds, and per-character UI layout. Current settings are backed up automatically first. |
| `$s_ms2godot_say_format` | Format: |
| `$s_ms2godot_say_single_zip_archive_recommended` | Single .zip archive (recommended) |
| `$s_ms2godot_say_folder` | Folder |
| `$s_ms2godot_say_character_files` | Character files: |
| `$s_ms2godot_say_restore_character_to` | Restore character to: |
| `$s_ms2godot_say_target_accountid_characterid_e_g_1001` | Target accountId/characterId (e.g. 1001/2002) |
| `$s_ms2godot_say_choose_destination` | Choose destination... |
| `$s_ms2godot_say_choose_archive` | Choose archive... |
| `$s_ms2godot_say_close` | Close |
| `$s_ms2godot_say_confirm_settings_import` | Confirm Settings Import |
| `$s_ms2godot_say_backup_import` | Backup & Import |
| `$s_ms2godot_say_current_character_n0` | Current character ({0}) |
| `$s_ms2godot_say_character_n0_n1_files` | Character {0} ({1} files) |
| `$s_ms2godot_say_keep_archives_original_character` | Keep archive's original character |
| `$s_ms2godot_say_other_character_enter_accountid` | Other character (enter accountId/characterId)... |
| `$s_ms2godot_say_none_global_settings_and_keybinds` | None (global settings and keybinds only) |
| `$s_ms2godot_say_enter_target_character_as_accountid` | Enter target character as accountId/characterId (numbers only). |
| `$s_ms2godot_say_export_settings_archive` | Export Settings Archive |
| `$s_ms2godot_say_export_settings_to_folder` | Export Settings to Folder |
| `$s_ms2godot_say_choose_settings_archive_zip` | Choose Settings Archive (.zip) |
| `$s_ms2godot_say_choose_settings_backup_folder` | Choose Settings Backup Folder |
| `$s_ms2godot_say_exported_n0_items_n1_keybinds_n2` | Exported {0} items ({1} keybinds, {2} character files) to: |
| `$s_ms2godot_say_left_out_damaged_n0` | Left out, damaged: {0} |
| `$s_ms2godot_say_export_failed_n0` | Export failed: {0} |
| `$s_ms2godot_say_cannot_import_n0` | Cannot import: {0} |
| `$s_ms2godot_say_none_global_only` | none (global only) |
| `$s_ms2godot_say_global_only` | global only |
| `$s_ms2godot_say_import_settings_from` | Import settings from: |
| `$s_ms2godot_say_yes` | yes |
| `$s_ms2godot_say_no` | no |
| `$s_ms2godot_say_keybinds_keyboard_pad_n0` | Keybinds (keyboard + pad): {0} |
| `$s_ms2godot_say_character_ui_chat_files_n0_source_n1` | Character UI / chat files: {0} (source: {1} -> target: {2}) |
| `$s_ms2godot_say_your_current_settings_will_be_backed` | Your current settings will be backed up to user://backups/ before restoring. |
| `$s_ms2godot_say_imported_settings_n0_keybinds_n1` | Imported settings ({0} keybinds, {1} character files). |
| `$s_ms2godot_say_backup_saved_to` | Backup saved to: |
| `$s_ms2godot_say_import_failed_n0` | Import failed: {0} |
| `$s_ms2godot_say_settings_imported_the_display_was_put` | Settings imported. The display was put back. |
| `$s_ms2godot_say_quick_slots` | Quick slots |
| `$s_ms2godot_say_emotes` | Emotes |
| `$s_ms2godot_say_mount_and_pet_calls` | Mount and pet calls |
| `$s_ms2godot_say_n0_page_n1_of_n2` | {0}, page {1} of {2} |
| `$s_ms2godot_say_could_not_create_the_character_error` | Could not create the character (error {0}). |
| `$s_ms2godot_say_cannot_enter_dungeon_error_n0` | Cannot enter dungeon (error {0}). |
| `$s_ms2godot_say_changing_the_channel` | Changing the channel... |
| `$s_ms2godot_say_update_available_n0` | Update available: {0} |
| `$s_ms2godot_say_open_release` | Open release |
| `$s_ms2godot_say_dismiss` | Dismiss |
| `$s_ms2godot_say_music_scores_cannot_be_purchased_with` | Music scores cannot be purchased with event merets. |
| `$s_ms2godot_say_ctrl_wheel_up` | Ctrl+Wheel Up |
| `$s_ms2godot_say_ctrl_wheel_down` | Ctrl+Wheel Down |
| `$s_ms2godot_say_shift_wheel_up` | Shift+Wheel Up |
| `$s_ms2godot_say_shift_wheel_down` | Shift+Wheel Down |
| `$s_ms2godot_say_alt_wheel_up` | Alt+Wheel Up |
| `$s_ms2godot_say_alt_wheel_down` | Alt+Wheel Down |
| `$s_ms2godot_say_hidden_n0` | [Hidden] {0} |
| `$s_ms2godot_say_back_in_n0_s` | Back in {0} s. |
| `$s_ms2godot_say_party` | Party |
| `$s_ms2godot_say_n0_default` | {0} (Default) |
| `$s_ms2godot_say_where_and_how_the_games_sound_plays` | Where and how the game's sound plays. |
| `$s_ms2godot_say_to_login` | To Login |
| `$s_ms2godot_say_exit_game` | Exit Game |
| `$s_ms2godot_say_instruments` | Instruments |
| `$s_ms2godot_say_music_scores` | Music Scores |
| `$s_ms2godot_say_copy` | Copy |
| `$s_ms2godot_say_photo_mode` | Photo Mode |
| `$s_ms2godot_say_quiet` | Quiet |
| `$s_ms2godot_say_normal` | Normal |
| `$s_ms2godot_say_busy` | Busy |
| `$s_ms2godot_say_revives_n0_n1` | Revives {0}/{1} |
| `$s_ms2godot_say_cannot_connect_error_n0` | Cannot connect (error {0}). |
| `$s_ms2godot_say_export_house_layout_2` | Export House Layout |
| `$s_ms2godot_say_import_house_layout_2` | Import House Layout |
| `$s_ms2godot_say_debug_info_copied_to_the_clipboard` | Debug info copied to the clipboard. Paste it into the bug report. |
| `$s_ms2godot_say_could_not_collect_the_debug_info` | Could not collect the debug info |
| `$s_ms2godot_say_open_this_address_in_your_web_browser` | Open this address in your web browser? |
| `$s_ms2godot_say_site_n0` | Site: {0} |
| `$s_ms2godot_say_house_layout` | House layout |
| `$s_ms2godot_say_ms2godot_settings_archive` | MS2Godot Settings Archive |
| `$s_ms2godot_say_foraging_boost` | foraging boost |
| `$s_ms2godot_say_mining_boost` | mining boost |
| `$s_ms2godot_say_ranching_boost` | ranching boost |
| `$s_ms2godot_say_farming_boost` | farming boost |
| `$s_ms2godot_say_there_is_no_item_for_a_n0_in` | There is no item for a {0} in your bag. |
| `$s_ms2godot_say_use_n0_now` | Use {0} now? |
| `$s_ms2godot_say_1_item` | 1 item |
| `$s_ms2godot_say_default` | Default |
| `$s_ms2godot_say_n0_n1` | {0}: {1} |
| `$s_ms2godot_say_n0_deg` | {0} deg |
| `$s_ms2godot_say_system_default` | System default |
| `$s_ms2godot_say_1_0x_normal` | 1.0x (Normal) |
| `$s_ms2godot_say_custom_n0` | Custom ({0}%) |
| `$s_ms2godot_say_balanced` | Balanced |
| `$s_ms2godot_say_ultra_performance` | Ultra performance |
| `$s_ms2godot_say_select_server` | Select Server |
| `$s_ms2godot_say_options` | Options |
| `$s_ms2godot_say_quit` | Quit |
| `$s_ms2godot_say_edit` | Edit |
| `$s_ms2godot_say_refresh` | Refresh |
| `$s_ms2godot_say_ok` | OK |
| `$s_ms2godot_say_yes_2` | Yes |
| `$s_ms2godot_say_no_2` | No |

## Shipping a translation in a patch package

The bring-your-own-data patch tool (`m2d patch`) builds the file from a patch file. A German example:

```
patch ms2godot-de
made-for KMS2 KR Live client Data/Xml.m2d
file Xml/string/de/ms2godot.xml new
row key[id=$s_ms2godot_language_next_scene] <key id="$s_ms2godot_language_next_scene" value="Die neue Sprache gilt ab dem nächsten Wechsel zur Charakterauswahl."/>
row key[id=$s_unlimited_enchant_dialog_retry] <key id="$s_unlimited_enchant_dialog_retry" value="Erneut versuchen"/>
```

The lines are the patch tool's own ops:

- `file <path> new` starts the file with an empty `<ms2>` root. The tool stops if the player's data already has a file
  at that path.
- `row <selector> <element>` puts the element in the file: it replaces the one row the selector matches, or adds it when
  none does. `key[id=...]` matches the `key` row with that `id`.

Run the tool with `--repack` so the file goes into the patched `Xml.m2d`: MS2Godot reads string files from the packs
only, not from loose files.

## Rules for contributed text

- Only text you wrote yourself goes into a patch file.
- Text from an official client (another region's data) is never pasted into a patch. Take it with the tool's copy ops
  (`copy-row`, `copy-attr`, `copy-text`), which read it from the player's own data at build time, so the package holds
  no official text.
- Keep the meaning of the English row; keep markup and `\n` breaks where the English has them.

## When a language change shows

Options > Language switches the client's text without a restart on the login screen and at character select: the
screen rebuilds in the new language, and so does everything the next field shows (quests, npc talks and names, items and
item sets, trophies, mail, the maps, field missions, loading tips, key names). In the field the new language applies from
the next visit to character select or the login screen, and the client says so; until then the field stays in the old
language as a whole.

The tables that were in use are read again in the background right after the switch. A screen that needs one before it is
ready waits for that read; it never shows the old language.

A voice language change still needs a restart.
