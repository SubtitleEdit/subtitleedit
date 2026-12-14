# Change Casing

Fix the casing (capitalization) of subtitle text.

- **Menu:** Tools → Change casing...

<!-- Screenshot: Change casing window -->
![Change Casing](../screenshots/change-casing.png)

## Options

- **Normal casing** — Capitalize first letter of each sentence
  - **Fix names** — Also capitalize proper names using a names list
  - **Only fix uppercase lines** — Only apply the change to lines that are entirely uppercase
- **Fix names only** — Only fix the casing of proper names; leave other text untouched
- **All uppercase** — Convert all text to uppercase
- **All lowercase** — Convert all text to lowercase

## Casing of the selected text

Select text in the subtitle text box, right-click, and choose one of these commands under **Casing**.

- **Cycle casing** — Cycles the selection: ALL CAPS → all lowercase → Title Case (`Ctrl+Shift+F3`)
- **Selection to UPPERCASE** (`Ctrl+Shift+U`)
- **Selection to lowercase** (`Ctrl+U`)
- **Selection to Sentence case** — Applies **Normal casing** to the selection. It uses the text before the selection to decide whether the first word starts a sentence.

If you select only `EDIT` in `Please EDIT this line.`, **Selection to Sentence case** changes it to `edit`. In `Ready? EDIT this line.`, the same command changes it to `Edit`.

To capitalize a single lowercase word anywhere in a sentence, select it and use **Cycle casing** once (`Ctrl+Shift+F3` or `Cmd+Shift+F3` on macOS).

You can assign shortcuts to all four commands in [Options → Shortcuts](shortcuts.md) → Text box.

The **Change casing...** command at the bottom of the submenu opens the dialog for the entire lines selected in the subtitle list. The **Cycle casing** shortcut also works on those lines when the list has focus.

## Fix Names

When **Fix names** (or **Fix names only**) is selected, a follow-up window lists the proposed name fixes so you can include or exclude individual items before applying.

<!-- Screenshot: Fix names window -->
![Fix Names](../screenshots/fix-names.png)
