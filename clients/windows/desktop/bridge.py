"""以单次标准输入输出连接本地桌面和 Freefall，密钥不经过命令行。"""

import sys
from pathlib import Path

if not getattr(sys, "frozen", False):
    sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "src"))

from freefall.desktop_zh import main  # noqa: E402

if __name__ == "__main__":
    sys.stdin.reconfigure(encoding="utf-8")
    main()
