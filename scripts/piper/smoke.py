import hashlib
import os
import shutil
import subprocess
import sys
import urllib.request
import wave
import zipfile
from pathlib import Path


MODEL = "ur_PK-fasih-medium.onnx"
VOICES = "https://huggingface.co/rhasspy/piper-voices/resolve/7d1912925c997866f80a3948d2122926c87a6058"
FASIH = f"{VOICES}/ur/ur_PK/fasih/medium/{MODEL}"
LEGACY = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip"


def synthesize(executable, folder, model, text):
    return subprocess.run(
        [str(executable), "-m", model, "-c", model + ".json", "-f", str(folder / "test output.wav")],
        cwd=folder,
        input=text.encode("utf-8"),
        capture_output=True,
        timeout=90,
    )


def verify_audio(executable, folder, model, text):
    result = synthesize(executable, folder, model, text)
    if result.returncode:
        raise RuntimeError(result.stderr.decode("utf-8", errors="replace"))
    output = folder / "test output.wav"
    with wave.open(str(output)) as audio:
        assert audio.getframerate() == 22050 and audio.getnframes() >= 11025
        samples = audio.readframes(audio.getnframes())
        assert any(samples)
        print(f"{model}: {audio.getnframes()} frames at {audio.getframerate()} Hz", flush=True)
    output.unlink()


def main():
    archive = Path(sys.argv[1]).resolve()
    install = Path("smoke test é").resolve()
    folder = install / "piper"
    folder.mkdir(parents=True)
    windows = os.name == "nt"
    executable_name = "piper.exe" if windows else "piper"
    if windows:
        urllib.request.urlretrieve(LEGACY, install / "legacy.zip")
        with zipfile.ZipFile(install / "legacy.zip") as legacy:
            legacy.extractall(install)

    urllib.request.urlretrieve(FASIH, folder / MODEL)
    urllib.request.urlretrieve(FASIH + ".json", folder / (MODEL + ".json"))
    config = folder / (MODEL + ".json")
    model_digest = hashlib.sha256((folder / MODEL).read_bytes()).hexdigest()
    config_bytes = config.read_bytes()
    text = "یہ ایک سادہ جملہ ہے۔"
    if windows:
        result = synthesize(folder / executable_name, folder, MODEL, text)
        if result.returncode == 0 or b"is not a single codepoint" not in result.stderr:
            raise RuntimeError(f"Unexpected legacy Piper result: {result.returncode} {result.stderr!r}")

        print(f"Legacy Windows Piper failed as expected: {result.stderr!r}", flush=True)

    shutil.unpack_archive(archive, install)
    executable = folder / "engine-1.8.0" / executable_name
    if not windows:
        executable.chmod(0o755)
    assert hashlib.sha256((folder / MODEL).read_bytes()).hexdigest() == model_digest
    assert config.read_bytes() == config_bytes
    verify_audio(executable, folder, MODEL, text)
    english = "en_US-lessac-medium.onnx"
    for suffix in ("", ".json"):
        urllib.request.urlretrieve(f"{VOICES}/en/en_US/lessac/medium/{english}{suffix}", folder / (english + suffix))
    verify_audio(executable, folder, english, "This is a test.")


if __name__ == "__main__":
    main()
