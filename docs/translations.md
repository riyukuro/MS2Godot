# Translating MS2Godot's own text

Almost all text the client shows comes from the game data's string tables, so it already follows the language picked
under Options > Language. A few features are ours and not the original client's: their text has no row in any data set.
This page is about that text: where it stands, how to translate it, how to try it and how to add one.

## The files

One file per language in `translations/`, in the .NET resource format (`.resx`), UTF-8 with real letters:

| Language             | File           | String folder of the game |
|----------------------|----------------|---------------------------|
| English (the source) | `en.resx`      | `en` |
| Korean               | `ko.resx`      | `kr` |
| Japanese             | `ja.resx`      | `jp` |
| Chinese (simplified) | `zh_Hans.resx` | `cn` |
| French               | `fr.resx`      | `fr` |
| German               | `de.resx`      | `de` |
| Portuguese (Brazil)  | `pt_BR.resx`   | `pt` |
| Spanish              | `es.resx`      | `es` |

`en.resx` has every key with its English text and a note to translators (`comment`): where the text stands and what a
placeholder is. The other files have the keys that are translated. The files are built into the program
(`src/Ms2.Formats/World/OwnTexts.cs`), so a changed file needs a new build. The game has no string folder for any other
language: a file for one is built in and never read, and the tests give a warning. A second file for a language of the table
(`pt.resx`, `pt-BR.resx`) is a fault: it would not be read either.

## Translating

Change the file of your language and send it as a pull request. If you do not work with git, open an issue instead, with the
language, the English text or its key, and your translation. For a key your file lacks, copy its `data` element from
`en.resx`, without its `comment` and `weblate-flags`, and change the `value`. The `weblate-flags` in `en.resx` are the limits
of a text; the tests read them.

- `{0}`, `{1}` stand for a number or a name. Keep every one; their order may change.
- Keep the line breaks: as many as the English text has. They are real line breaks, not `\n`. A text with the flag
  `ignore-newline-count` stands in a field that does not wrap: break it where your words need it.
- Keep `<font ...>` and `</font>` (written `&lt;font ...&gt;` in the file) around the same words, and an `<img ...>` as it is.
  No other markup is read.
- `max-length` is the room a button or label has, in letters. A Korean, Japanese or Chinese letter counts as two. A text
  without it may be a little over twice as long as the English one, no longer.
- Use the words the game itself has for a thing in that language.
- A key that is missing or has no text shows the English. Leave a text you cannot translate empty; a copy of an English
  sentence is told as a fault.
- Many of the present translations are machine written: corrections are welcome.

The tests check all of this and name the file, the language and the key: `dotnet test tests/Ms2.Formats.Tests --filter OwnTextFilesTests`.
With the game's data set up they also look for sentences of the game in the files (`OwnTextCopyTests`).

A fault that gets past them does not stop the game. A text with other values or markup than the English one is not used, and
its place shows the English. A file that is no XML, is missing or has a DOCTYPE is told in the log with its name; the texts
before the fault are used, and English stands for the rest.

A language may be incomplete, but it does not lose what it had. `translations/kept.tsv` lists for each key the languages
that have a text, and a text in that list may not go or become empty. `python3 tools/texts/kept.py` adds the new ones; run
it when translations were merged and before a release. To give a text up on purpose, take the language out of its line.

## Trying a text in the game

Change the file, build the game and start it (README.md), and pick the language under Options > Language. The data must
have that language's string folder. Without a build, a patch package can carry the text (below).

## Adding a text of our own

1. Look for a text of the game first: its string tables already have most words in every language.
2. Add one `data` element to `translations/en.resx`, beside the texts of the same window: a key that starts with
   `$s_ms2godot_`, the English text and a note that says where it stands and what its placeholders are.
3. Give it `weblate-flags="c-sharp-format"` when it has a placeholder, and `max-length:N` when it stands in a narrow place
   (both: `"c-sharp-format, max-length:22"`). For N take the limit of the texts beside it.
4. Ask for it in the code by its key. A test fails when the code names a key the English file lacks.

That is all: the other languages show the English until someone translates it. When a key goes, take it out of every file.
When an English text changes its meaning, change its key too, so the old translations do not stay.

Three groups of texts are found by their English, not by their key, so the English in the file must be the words in the
code, and each stands in the file once:

- the option pages, `$s_ms2godot_opt_`, and other sentences, `$s_ms2godot_say_`: `OwnWords.Of("Pin {0}", 3)` in the code. A test
  fails when the code has a sentence without a key;
- the status lines of the first start, `$s_ms2godot_setup_`.

To change such an English text, change it in the code and in `en.resx` together. A translation never needs a change in the English file.

Keys without the `$` are common strings of the game (`stringcommon.xml`): the item name, price and refusals of the limit
break, and the labels and questions of the wedding windows, which the global data lacks. They are used where the data
has no text for them in the player's language.

## Which text wins

For each key the client takes the first of:

1. the folder's own string tables (`korflash.xml`, `usmsubtitletext.xml`, `stringmovie.xml`) from the data. A row that holds
   only the data's placeholder counts as none;
2. this folder's `ms2godot.xml`, when a patch package added one (below); then our own text in this language from
   `translations/`, for `kr` only when its tables are in Korean;
3. the `en` folder's tables, so a text of the game a language lacks shows in English and never as its key;
4. outside the `kr` folder, that folder's tables without their rows in Korean;
5. our own English text, `translations/en.resx`.

So the data's own text always wins: our files only fill keys the data lacks or has only a placeholder for. A sentence with
values whose translation asks for others than the English shows in English, whether it comes from our files or from a patch
package. A data set that carries a row for one of
these keys (the KMS data has the Limit Break rows, for example) keeps its own text.

## A translation in the game data

A patch package can bring texts of its own, in the string tables' format. They win over the files above. They do not reach
the common strings (the keys without `$`).

One file per string folder: `Xml/string/<folder>/ms2godot.xml` in the data. The folders are those of the table above. The rows use the same format as the data's `korflash.xml`:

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
- A row with no value, an empty value, or the key itself as its value is skipped, so the next text in the order above
  shows instead of the key.
- Later rows with the same key replace earlier ones.

### Shipping it in a patch package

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
- No text of the game goes into `translations/` either. When the game has the same sentence, ask for its key instead.
- Keep the meaning of the English text; keep markup and line breaks where the English has them.

## When a language change shows

Options > Language switches the client's text without a restart on the login screen and at character select: the
screen rebuilds in the new language, and so does everything the next field shows (quests, npc talks and names, items and
item sets, trophies, mail, the maps, field missions, loading tips, key names). In the field the new language applies from
the next visit to character select or the login screen, and the client says so; until then the field stays in the old
language as a whole.

The tables that were in use are read again in the background right after the switch. A screen that needs one before it is
ready waits for that read; it never shows the old language.

A voice language change still needs a restart.
