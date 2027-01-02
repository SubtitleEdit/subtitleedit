# ASSA and SSA Styles

Manage styles in Advanced SubStation Alpha (ASS) and SubStation Alpha (SSA) files and their separate style libraries.

**Menu** · `ASSA tools` → `Styles...` or `SSA tools` → `Styles...`

![ASSA Styles Screenshot](../screenshots/assa-styles.png)

## How to Use

1. Open a subtitle file in ASS/SSA format (or convert your current subtitle to ASSA format).
2. Open **Styles...** under **ASSA tools** for ASS files or **SSA tools** for SSA files.
3. On the left, **Styles in file** lists styles in the current subtitle. The **Style library** below it holds reusable styles.
4. Select a style to view and edit its properties — font, colors, border, shadow, alignment, margins, and more.
5. Use the preview area to see how your style looks.
6. Click **OK** to apply changes.

## Features

<a id="file-styles"></a>

### Styles in file
- View all styles defined in the current subtitle file.
- Add, remove, copy, or rename styles.
- Choose **… → Import** to import styles into this file only.
- The **Usages** column shows how many lines use each style. Right-click a style for **Take usages from...** (pick which other styles' lines should use it instead) and **Replace style with...**.
- Reorder styles via the right-click menu — **Move up** (`Ctrl+Up`), **Move down** (`Ctrl+Down`), **Move to top**, and **Move to bottom**. Select several styles first to move them as a block. This is the order the styles are written to the file with, so it is also the order other tools will list them in.

<a id="storage-styles"></a>

### Style library

- To reuse styles across subtitles, click the **Import styles** icon beside **Style library**, open your styles file, select the styles, and click **OK** in the styles manager. Subtitle Edit saves them in your settings.
- To use a library style in the current subtitle, select it, click **Copy to file styles** (↑), then assign it to the relevant lines. Editing a library style alone leaves the current subtitle unchanged.
- To save a style from the current file, select it under **Styles in file** and choose **… → Copy to style library**.
- In the ASSA library, pick a category from the **Category** dropdown, use the **New category...**, **Rename category...** and **Delete category** buttons next to it, and right-click a style for **Move to category...**.
- Set a style as the default for new subtitles (this only affects newly created/converted subtitles, not the current one).
- **Default template:** when a new subtitle is created as ASSA, or an existing subtitle is converted to ASSA (via the format dropdown or *Save as*), the whole category of the default style is copied into the file — so a multi-style template (e.g. dialogue + signs) survives the conversion — and the lines start out on the default style. If no style is marked as default, the styles in the *Default* category are used. SSA has a separate library without categories.

<a id="copy-formatting"></a>

### Copy formatting and duplicate styles in ASSA and SSA

In either editor, you can copy formatting within a list or between **Styles in file** and **Style library**.

1. Select one style and choose **Copy formatting** from the right-click or **…** menu.
2. Select one or more destination styles and choose **Paste formatting** from either menu. The styles keep their names, positions, default status, line assignments and any ASSA library categories.
3. Choose **Apply** or **OK** to save your changes.

You can paste the same formatting again until you copy another style or close the editor. Editing the source after copying leaves the copied formatting unchanged. SSA uses opaque colors.

To create new styles, select one or more rows in either list and choose **Duplicate** from the right-click menu or press **Ctrl+D** (**⌘D** on macOS). Each copy gets a unique name in the same list. ASSA library copies stay in their original categories.

### Style Properties
- **Font:** Name, size, bold, italic, underline, strikeout. The `...` button opens the font picker with two tabs — **Installed fonts** and **Collected fonts** (fonts gathered in Subtitle Edit's own `Fonts` folder inside the data folder) — the paperclip button picks a font from the subtitle's attachments, and the font button opens the **Font collector**, which shows the fonts the subtitle uses, whether they are available, and can copy them to a folder — including SE's `Fonts` folder. The font combo also lists the collected fonts.
- **Scale X**, **Scale Y**, **Spacing**, **Angle**.
- **Colors:** Primary, secondary, outline, and back (shadow) colors.
- **Border:** Outline width and border style (outline + shadow or opaque box).
- **Shadow:** Shadow depth.
- **Alignment:** 9-position alignment grid.
- **Margins:** Left, right, and vertical margins.

### Preview
- Live preview of the selected style with sample text.
- Preview updates as you change style properties.

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |
| Escape | Close dialog |
