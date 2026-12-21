# Copy/Paste Translate

Translate subtitles by copying text blocks for translation in an external tool, then pasting back the results.

- **Menu:** Translate → Auto-translate via copy-paste...

<!-- Screenshot: Copy/paste translate window -->
![Copy/Paste Translate](../screenshots/copy-paste-translate.png)

## How to Use

1. Open **Translate → Auto-translate via copy-paste...**
2. Choose a **Provider** and click **Open website** to open it in your browser. For another website or a desktop tool, choose **Custom** and open the translator yourself.
3. Check **Max block size** and **Line separator**. If your settings are from an older version, try `@@@` for the separator.
4. Click **Translate** to copy the first block to the clipboard.
5. Paste the block into the translator. Keep the line breaks if the site asks whether to merge them.
6. Copy the translation and paste it back into Subtitle Edit. Confirm the result and repeat for each remaining block.
7. Click **OK** to apply the translations and save the selected provider, block size and separator.

## When the translation looks incomplete

If the number of translated segments differs from the number of subtitles, Subtitle Edit pauses before changing the block. **Retry** copies the current block again, offering a smaller size when possible. The new size also applies to the remaining subtitles. Earlier translations stay in place.

Choose **Align anyway** only if you have checked that the translation is complete and the translator changed the separators. **Cancel** returns to the grid without applying the current block.

If a service cuts off long pastes, try a maximum of 450 characters. Subtitle Edit counts separators and line breaks toward the limit and keeps each subtitle intact, even if a single subtitle exceeds it.

## Settings

New installations start with DeepL, **1,450** characters and `@@@` on a separate line between subtitles. Subtitle Edit keeps your existing block size and separator when you upgrade.

Choosing a website sets the block size to 50 characters below its observed signed-out limit. These limits can change or vary by account. You can edit the size from 100 to 500,000 characters. Choosing **Custom** keeps the current size. Changing providers leaves the separator unchanged.

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Escape | Close / Cancel |
