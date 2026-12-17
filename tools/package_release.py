"""Create and verify the portable v1.1.1 release archive (standard library only)."""
from __future__ import annotations

import hashlib
import shutil
import sys
import zipfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
VERSION = "1.1.1"
PACKAGE = f"MaxsunRgb-{VERSION}"
STAGE_PARENT = ROOT / ".test-runs" / "package"
STAGE = STAGE_PARENT / PACKAGE
DIST = ROOT / "dist"
ARCHIVE = DIST / f"{PACKAGE}.zip"


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main() -> int:
    for binary in ("MaxsunRgb.exe", "MaxsunRgb-cli.exe"):
        if not (ROOT / "build" / binary).is_file():
            raise FileNotFoundError(f"run build.cmd first: missing {binary}")
    if STAGE_PARENT.exists():
        # Fixed, repository-local scratch directory owned by this script.
        shutil.rmtree(STAGE_PARENT)
    STAGE.mkdir(parents=True)
    DIST.mkdir(exist_ok=True)

    files = [
        ROOT / "build" / "MaxsunRgb.exe",
        ROOT / "build" / "MaxsunRgb-cli.exe",
        ROOT / "README.md",
        ROOT / "LICENSE",
    ]
    files += sorted(p for p in (ROOT / "docs").iterdir() if p.is_file())
    for source in files:
        shutil.copy2(source, STAGE / source.name)
    sums = "".join(
        f"{sha256(STAGE / name)}  {name}\n"
        for name in ("MaxsunRgb.exe", "MaxsunRgb-cli.exe")
    )
    (STAGE / "SHA256SUMS.txt").write_text(sums, encoding="utf-8", newline="\n")

    if ARCHIVE.exists():
        ARCHIVE.unlink()
    with zipfile.ZipFile(ARCHIVE, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for path in sorted(p for p in STAGE.rglob("*") if p.is_file()):
            z.write(path, str(Path(PACKAGE) / path.relative_to(STAGE)))
    with zipfile.ZipFile(ARCHIVE) as z:
        bad = z.testzip()
        if bad is not None:
            raise RuntimeError(f"CRC check failed: {bad}")
        checked = ROOT / ".test-runs" / "extracted-release"
        if checked.exists():
            shutil.rmtree(checked)
        z.extractall(checked)
        print("archive bytes", ARCHIVE.stat().st_size)
        print("archive sha256", sha256(ARCHIVE))
        for path in sorted(p for p in STAGE.rglob("*") if p.is_file()):
            name = path.relative_to(STAGE).as_posix()
            out = checked / PACKAGE / Path(name)
            ok = out.is_file() and sha256(out) == sha256(path)
            print(f"{'OK' if ok else 'BAD'} {out.stat().st_size if out.exists() else 0:>7} {name} {sha256(path)}")
            if not ok:
                return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
