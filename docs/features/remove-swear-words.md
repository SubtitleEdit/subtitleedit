# Remove Swear Words in Speech

Find the swear words that are said in a video and mute them, beep them, or replace them with something else in the same voice. The music and sound effects under the words are kept.

- **Menu:** Video → More → Remove swear words in speech...
- **Shortcut:** Not set by default (configurable)

![Remove Swear Words in Speech](../screenshots/remove-swear-words.png)

This changes the **audio of the video**, not the subtitle. Everything runs on your own computer - nothing is sent to an online service. The **More** submenu is shown while a video is loaded, and ffmpeg is required (you are offered to download it when it is missing).

## How to Use

1. Open **Video → More → Remove swear words in speech...**
2. Choose the **Spoken language**, or leave it at *Auto*, and click **Find swear words**. The first time, the speech-to-text model is downloaded (see [Requirements](#requirements)).
3. Go through the list. Uncheck the words to leave as they are, and choose **Mute**, **Beep** or **Replace** for the selected word, or for all words with **For all**.
4. Click **Play original** and **Play result** to compare. **Play result** makes the change to that one word or sentence, so you hear exactly what will be saved.
5. Click **Save video...** to write a copy of the video with the checked words changed.

## Fine-tuning

Speech-to-text knows where a word is to within about a tenth of a second, so a little of the first or last sound of a word may still be heard, or a little of the word next to it may be lost. Listen with **Play result**, and:

- Drag the edges of the word in the waveform to where it really starts and ends.
- Change **Start earlier** to move the start of all words you have not moved yourself.

Speech-to-text can also miss a word, so watch the result before you share it. To add a word that was not found, drag across it in the waveform, right-click it, and choose **Add as swear word**.

## Mute, Beep or Replace

- **Mute** removes the voice.
- **Beep** plays a 1 kHz tone, about as loud as the voice was.
- **Replace** says something else, in a voice cloned from the sentences around the word. You can edit what is said for each word.

With **Speak the whole sentence**, which is on by default, the whole sentence is spoken anew with the replacement in it. This usually sounds more natural, and very short words are often spoken poorly on their own. A sentence where another word is muted or beeped keeps its own voice, and only the word is replaced.

Each cloned clip is checked with speech-to-text, and made again if it still has a swear word in it.

> Only clone voices you have the right to use. You are asked to confirm this the first time.

## Options

| Option | Description | Default |
|--------|-------------|---------|
| Spoken language | Decides which word list is used; *Auto* finds it from what is said | Auto |
| Word list... | Edit the swear words and replacements | - |
| Audio track | The track to change, when the video has more than one | The track in use |
| Include mild words | Also look for words such as "damn" and "hell" | Off |
| Isolate speech first | Remove music and effects before listening. Slower, but finds more in noisy videos | Off |
| Keep background sound | Music and effects go on where a word is removed. When off, there is silence, and the separation model is not needed | On |
| Start earlier (ms) | How much earlier than heard to start each word, 0-500 | 60 |
| Cloned voice | The voice engine for replacements | CosyVoice3, or the first installed one |
| Speak the whole sentence | Speak the whole sentence anew instead of only the word | On |

## Word Lists

There are lists with replacements for Danish, Dutch, English, French, German, Italian, Polish, Portuguese, Russian and Spanish. Click **Word list...** to change them, or to make one for another language.

- A `*` at the end of a word matches any ending: `bastard*` also finds "bastards".
- Several words can be one entry.
- **Mild** words are only looked for when **Include mild words** is on.
- **Reset to default** removes your changes to the list shown.

Your changes are kept in `<language>_SwearWords_User.xml` in the Dictionaries folder, so they survive an update of the lists.

## The Saved Video

- The video, subtitles and other audio tracks are copied, not re-encoded.
- Only the chosen audio track is encoded again, in the same format where possible, with its language, title and number of channels kept. Outside the changed words it is the original sound.
- In surround sound, the low-frequency channel is left as it is.
- The output file cannot be the input video.

## Requirements

- **CrispASR** with the **Parakeet** speech-to-text model - finds the words.
- **Mel-Band RoFormer** model - separates speech from background, for **Keep background sound** and **Isolate speech first**.
- A **voice cloning engine** - only for **Replace**. Which languages can be spoken depends on the engine.
- **ffmpeg**

You are asked before anything is downloaded.

On macOS, FireRedTTS3 can take minutes per sentence here, as it is slow to change voice. Another engine is a better choice.

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Space | Play / pause the video |
| F5 | Play result |
| Shift+F5 | Play original |
| Escape | Cancel what is running / close |
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |
