import platform
import shutil
import subprocess
import sys
from pathlib import Path


def main():
    platform_name = sys.argv[1]
    windows = platform.system() == "Windows"
    executable_name = "piper.exe" if windows else "piper"
    root = Path("piper-package")
    executable_dir = root / "piper" / "engine-1.8.0"
    subprocess.run(
        [
            sys.executable, "-m", "PyInstaller", "--noconfirm", "--onedir",
            "--name", "piper", "--collect-all", "piper",
            "--copy-metadata", "piper-tts", "scripts/piper/cli.py",
        ],
        check=True,
    )
    shutil.copytree("dist/piper", executable_dir)
    if not (executable_dir / executable_name).is_file():
        raise RuntimeError("Packaged Piper executable is missing")
    shutil.make_archive(f"piper-1.8.0-{platform_name}", "zip", root)


if __name__ == "__main__":
    main()
