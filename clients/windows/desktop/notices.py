"""把本地便携包所用运行库的授权文本一并放入压缩包。"""

import shutil
import sys
from importlib.metadata import distribution
from pathlib import Path

dest = Path(sys.argv[1])
dest.mkdir()
shutil.copyfile(Path(sys.base_prefix) / "LICENSE.txt", dest / "Python.txt")
for package in ("anyio", "certifi", "click", "h11", "httpcore", "httpx", "idna", "typing_extensions", "pyinstaller"):
    dist = distribution(package)
    licenses = [f for f in dist.files or () if f.name.upper().startswith(("LICENSE", "COPYING", "NOTICE"))]
    if not licenses:
        raise SystemExit(f"Missing license: {package}")
    for index, file in enumerate(licenses):
        shutil.copyfile(dist.locate_file(file), dest / f"{package}-{dist.version}-{index}.txt")
