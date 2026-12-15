#!/usr/bin/env python3
"""Build offline Windows ZIPs from Chunker's pinned official distributions."""

import hashlib
import os
import shutil
import subprocess
import tempfile
from pathlib import Path
import urllib.request
import zipfile


VERSION = "1.21.0"
ASSETS = (
    ("x64", "x86", "0646f8ad1a616a9a34ff930b94857dec597be964e0031dd4ac6944d53f115a9b"),
    ("arm64", "arm64", "d2015621b9a0788185e8e1e825351f68c1dfdde523cc4e8e84cae846b217ca95"),
)
HERE = Path(__file__).resolve().parent
APP = "MC-Migrate.exe"


def compile_launcher(directory):
    compiler = shutil.which("csc")
    if compiler is None and os.name == "nt":
        framework = Path(os.environ["WINDIR"]) / "Microsoft.NET"
        compiler = next((
            path for architecture in ("Framework64", "Framework")
            if (path := framework / architecture / "v4.0.30319" / "csc.exe").is_file()
        ), None)
    if compiler is None:
        raise RuntimeError("A C# compiler targeting .NET Framework is required.")

    executable = directory / APP
    subprocess.run([
        compiler, "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+",
        "/codepage:65001", f"/out:{executable}", "/reference:System.Drawing.dll",
        "/reference:System.Windows.Forms.dll", "/reference:System.IO.Compression.dll",
        "/reference:System.IO.Compression.FileSystem.dll",
        str(HERE / "Launcher.cs"), str(HERE / "WorldConverter.cs"),
    ], check=True)
    return executable


def build(output, executable, label, architecture, sha256):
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
    with tempfile.TemporaryDirectory(dir=output) as staging:
        package = Path(staging) / target.name
        with zipfile.ZipFile(source) as engine, zipfile.ZipFile(
            package, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=1
        ) as release:
            release.write(executable, APP)
            release.write(HERE.parent / "LICENSE", "LICENSE.txt")
            for name in ("README.html", "README-screen.png", "Chunker-LICENSE.txt"):
                release.write(HERE / name, name)
            for member in engine.infolist():
                if member.is_dir():
                    continue
                relative = Path(member.filename).relative_to("chunker-cli")
                with engine.open(member) as src, release.open(
                    f"engine/{relative.as_posix()}", "w"
                ) as dest:
                    shutil.copyfileobj(src, dest)
        package.replace(target)
    print(target)


if __name__ == "__main__":
    output = HERE.parent / "dist"
    output.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory() as staging:
        executable = compile_launcher(Path(staging))
        for asset_info in ASSETS:
            build(output, executable, *asset_info)
