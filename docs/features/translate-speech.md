# Translate Speech

Dub a video into another language, in the voices of the people who speak in it. The music and sound effects are kept.

- **Menu:** Video → More → Translate speech...
- **Shortcut:** Not set by default (configurable)

This opens three windows one after another, each set up for the next step. The **More** submenu is shown while a video is loaded, and ffmpeg is required (you are offered to download it when it is missing).

## How to Use

1. Open the video and choose **Video → More → Translate speech...**
2. **[Speech to text](speech-to-text.md)** opens. Choose the engine and the language that is spoken, click **Transcribe**, and then **OK**.
3. **[Auto-translate](auto-translate.md)** opens with what was said. Choose the language to translate into, click **Translate**, correct what needs it, and click **OK**.
4. **[Text to speech](text-to-speech.md)** opens, ready to dub. Click **Generate speech from text** and choose where to save.

What was said becomes the original subtitle and the translation the subtitle, so you can save both.

If a subtitle is already open, you are asked whether to use it. Choose **Use open subtitle** when it has what is said in the video - or a translation of that, shown next to the original - and the steps that are done already are skipped. This is also how to go on after you stopped half way.

## What Text to Speech Starts With

- **Voice:** *Clone from video (voice of each line)*, so each line is spoken by the voice that says it in the video.
- **Engine:** **CosyVoice3** for Chinese, English, French, German, Italian, Japanese, Korean, Russian and Spanish, and **OmniVoice TTS** for other languages. Text to speech's usual default, FireRedTTS3, mixes up the languages when the voice in the video speaks another one. If you choose another engine, it is remembered for that language.
- **Language:** the one you translated into.
- **Remove original speech** and **Add audio to video file** are on.
- **VAD silence compression** and **High-quality time-stretch** under **Advanced...** are on, as a translation often takes longer to say than the original. The first shortens the pauses between words in lines that are too long, the second makes speech that is sped up sound better.

You can change all of it. None of it changes what Text to speech opens with the next time you use it on its own.

## Getting a Good Result

- **Check the text first.** A mistake in the transcription is translated and then spoken.
- **Keep the translation short.** A line that takes longer to say than in the original is sped up to fit. When you review the audio segments, lines sped up more than 1.5 times have a red **Speed**: shorten the text or give the line more time, and regenerate it.
- **Full sentences sound best.** Say yes when Text to speech offers to merge lines that continue a sentence.
- Turn on **TTS - Review audio segments** to listen to each line, and make the bad ones again, before the video is saved.

You need the right to use the voices you clone - see [Voice cloning](text-to-speech.md#voice-cloning).
