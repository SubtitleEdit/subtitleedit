# ASSA Set Position

Visually position subtitles on screen by dragging them over a video screenshot, generating the appropriate ASSA \pos override tag.

**Menu:** `ASSA tools` → `Set position...`

![ASSA Set Position Screenshot](../screenshots/assa-set-position.png)

## How to Use

1. Load a video and select one or more subtitle lines.
2. Go to **ASSA tools** → **Set position...** to open the positioning dialog.
3. A screenshot of the current video frame is shown with the focused subtitle line overlaid.
4. Drag the subtitle text to the desired position on the screen.
5. The position coordinates update in real time.
6. Click **OK** to apply the same \pos tag to all selected subtitle lines.

## Features

### Visual Positioning
- Drag-and-drop subtitle text over a video screenshot.
- Real-time coordinate display.
- Supports left, center, and right horizontal alignment.
- Supports top, center, and bottom vertical alignment.

### Rotation and Centering
- **Center horizontally** / **Center vertically** buttons.
- **Rotation** — Rotates the text with a \frz tag.

### Result
- Generates ASSA \pos(x,y) override tags.
- Updates the subtitle with the new position.

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |
| Escape | Close dialog |
