import sys

from piper.__main__ import main


if __name__ == "__main__":
    # Subtitle Edit writes UTF-8 to a redirected pipe on every platform.
    sys.stdin.reconfigure(encoding="utf-8")
    main()
