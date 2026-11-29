import argparse
import os
import sys
import wave
from pathlib import Path

from piper import PiperVoice
from piper.phonemize_espeak import ESPEAK_DATA_DIR


def main():
    parser = argparse.ArgumentParser(description="Piper 1.8.0 for Subtitle Edit")
    parser.add_argument("-m", "--model", required=True, type=Path)
    parser.add_argument("-c", "--config", required=True, type=Path)
    parser.add_argument("-f", "--output_file", required=True, type=Path)
    args = parser.parse_args()
    model, config, output = (path.resolve() for path in (args.model, args.config, args.output_file))

    # eSpeak's Windows C file APIs cannot open UTF-8 absolute paths. Set its working
    # directory via Python's Unicode-aware API and give eSpeak an ASCII relative path.
    os.chdir(ESPEAK_DATA_DIR.parent)
    voice = PiperVoice.load(model, config_path=config, espeak_data_dir=Path(ESPEAK_DATA_DIR.name))
    sys.stdin.reconfigure(encoding="utf-8")
    with wave.open(str(output), "wb") as wav:
        voice.synthesize_wav(sys.stdin.read(), wav)


if __name__ == "__main__":
    main()
