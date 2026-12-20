# Copy/Paste Translate

Translate subtitles by copying text blocks for translation in an external tool, then pasting back the results.

- **Menu:** Translate → Auto-translate via copy-paste...

<!-- Screenshot: Copy/paste translate window -->
![Copy/Paste Translate](../screenshots/copy-paste-translate.png)

## How to Use

1. Open **Translate → Auto-translate via copy-paste...**
2. Set the **Max block size** — maximum block size in characters
3. Set the **Line separator** — character(s) used between subtitle lines in the copied text
4. Click **Translate** to start; the next block of subtitle text is copied to the clipboard
5. Paste the text into your preferred translation tool (e.g., Google Translate, DeepL website)
6. Copy the translated text
7. Paste the translated text back into the dialog and confirm
8. Repeat for all blocks
9. Click **OK** to apply all translations

## When the translation looks incomplete

If the number of translated segments differs from the number of subtitles, Subtitle Edit pauses before changing the block. **Retry** copies the current block again, offering a smaller size when possible. The new size also applies to the remaining subtitles. Earlier translations stay in place.

Choose **Align anyway** only if you have checked that the translation is complete and the translator changed the separators. **Cancel** returns to the grid without applying the current block.

If a service cuts off long pastes, try a maximum of 450 characters. Subtitle Edit counts separators and line breaks toward the limit and keeps each subtitle intact, even if a single subtitle exceeds it.

## Settings

- **Max block size** — Maximum number of characters per block (default 5000, range 100–500,000). Smaller blocks generally give more reliable translations.
- **Line separator** — The separator inserted between subtitle lines in the clipboard text (default: `(...)`)

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Escape | Close / Cancel |
