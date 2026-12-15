#!/usr/bin/env python3
"""Build the macOS portable app ZIPs with the official Chunker engine."""

import hashlib
import plistlib
import shutil
import subprocess
import tempfile
import urllib.request
from pathlib import Path


VERSION = "0.3.1"
CHUNKER = "1.21.0"
ASSETS = (
    ("arm64", "arm64", "f7e7197fac9668634383f45cb40f494e1719a8b5cb38f862b785bc53fe930761"),
    ("x64", "amd64", "f48925b35a0f6c0ea6c53e80e64946cc3ecb84cc76f028f5ee696e494a4381aa"),
)
HERE = Path(__file__).resolve().parent


def build(out, label, asset_arch, sha256):
    cache = out / ".cache"
    cache.mkdir(exist_ok=True)
    asset = cache / f"chunker-cli-mac-{asset_arch}.app.zip"
    if not asset.is_file():
        url = f"https://github.com/HiveGamesOSS/Chunker/releases/download/{CHUNKER}/{asset.name}"
        partial = asset.with_suffix(".download")
        urllib.request.urlretrieve(url, partial)
        partial.replace(asset)

    digest = hashlib.sha256()
    with asset.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    if digest.hexdigest() != sha256:
        raise ValueError(f"SHA-256 mismatch: {asset}")

    with tempfile.TemporaryDirectory() as temporary:
        staging = Path(temporary)
        app = staging / "MC-Migrate.app"
        contents = app / "Contents"
        macos = contents / "MacOS"
        helpers = contents / "Helpers"
        macos.mkdir(parents=True)
        helpers.mkdir()
        subprocess.run(["ditto", "--norsrc", "--noextattr", "-x", "-k", asset, helpers], check=True)
        engine = helpers / "chunker-cli.app" / "Contents" / "MacOS" / "chunker-cli"
        if not engine.is_file():
            raise RuntimeError("Chunker launcher is missing from the upstream bundle")
        engine.chmod(0o755)
        architecture = "arm64" if label == "arm64" else "x86_64"
        subprocess.run([
            "swiftc", "-swift-version", "5", "-O", "-target", f"{architecture}-apple-macos13.0",
            "-module-cache-path", str(cache / "swift"), HERE / "Main.swift", "-o", macos / "MC-Migrate",
        ], check=True)
        with (contents / "Info.plist").open("wb") as plist:
            plistlib.dump({
                "CFBundleExecutable": "MC-Migrate",
                "CFBundleIdentifier": "com.nanosize.mc-migrate",
                "CFBundleName": "MC-Migrate",
                "CFBundlePackageType": "APPL",
                "CFBundleShortVersionString": VERSION,
                "CFBundleVersion": VERSION,
                "LSMinimumSystemVersion": "13.0",
                "NSHighResolutionCapable": True,
                "NSDocumentsFolderUsageDescription": "変換済みのMinecraftワールドを保存します。",
                "NSDesktopFolderUsageDescription": "選択したMinecraftワールドを読み込んで変換します。",
                "NSRemovableVolumesUsageDescription": "選択したワールドを読み込むか、変換済みワールドを保存します。",
            }, plist)
        resources = contents / "Resources"
        resources.mkdir()
        shutil.copyfile(HERE.parent / "LICENSE", resources / "LICENSE.txt")
        (resources / "Chunker-LICENSE.txt").write_bytes(
            (HERE.parent / "windows" / "Chunker-LICENSE.txt").read_bytes()
        )
        subprocess.run(["xattr", "-cr", app], check=True)
        subprocess.run(["codesign", "--force", "--deep", "--sign", "-", engine.parents[2]], check=True)
        subprocess.run(["codesign", "--force", "--sign", "-", app], check=True)
        subprocess.run(["codesign", "--verify", "--deep", "--strict", app], check=True)
        name = f"MC-Migrate-macOS-{label}.zip"
        archive = staging / name
        subprocess.run(["ditto", "-c", "-k", "--keepParent", app, archive], check=True)
        target = out / name
        shutil.move(archive, target)
        print(target, flush=True)


if __name__ == "__main__":
    output = HERE.parent / "dist"
    output.mkdir(exist_ok=True)
    for entry in ASSETS:
        build(output, *entry)
