#!/usr/bin/env python3
"""Build offline Windows ZIPs from Chunker's pinned official distributions."""

import hashlib
import shutil
from pathlib import Path
import urllib.request
import zipfile


VERSION = "1.21.0"
ASSETS = (
    ("x64", "x86", "0646f8ad1a616a9a34ff930b94857dec597be964e0031dd4ac6944d53f115a9b"),
    ("arm64", "arm64", "d2015621b9a0788185e8e1e825351f68c1dfdde523cc4e8e84cae846b217ca95"),
)
HERE = Path(__file__).resolve().parent


def build(output, label, architecture, sha256):
    cache = output / ".cache"
    cache.mkdir(exist_ok=True)
    asset = f"chunker-cli-windows-{architecture}.zip"
    source = cache / asset
    if not source.exists():
        url = f"https://github.com/HiveGamesOSS/Chunker/releases/download/{VERSION}/{asset}"
        urllib.request.urlretrieve(url, source)
    digest = hashlib.sha256()
    with source.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    if digest.hexdigest() != sha256:
        raise ValueError(f"SHA-256 mismatch: {source}")
    target = output / f"MC-Migrate-Windows-{label}.zip"
    with zipfile.ZipFile(source) as engine, zipfile.ZipFile(
        target, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=1
    ) as release:
        for name in ("Start.cmd", "Launcher.ps1", "Convert.ps1", "README.txt", "Chunker-LICENSE.txt"):
            release.write(HERE / name, name)
        for member in engine.infolist():
            if member.is_dir():
                continue
            relative = Path(member.filename).relative_to("chunker-cli")
            with engine.open(member) as src, release.open(
                f"engine/{architecture}/{relative.as_posix()}", "w"
            ) as dest:
                shutil.copyfileobj(src, dest)
    print(target)


if __name__ == "__main__":
    output = HERE.parent / "dist"
    output.mkdir(exist_ok=True)
    for asset_info in ASSETS:
        build(output, *asset_info)
