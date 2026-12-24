#!/usr/bin/env python3
"""Convert student world archives to Minecraft Java Edition 1.21.4."""

import argparse
from collections import Counter
from pathlib import Path
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile


OUTPUT_FOLDER = "java-1.21.4"
OUTPUT_FORMAT = "JAVA_1_21_4"
WORLD_EXTENSIONS = {".mcworld", ".mkworld"}


def convert_world(archive, destination, java, jar):
    destination.parent.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".chunker-", dir=destination.parent) as work:
        work = Path(work)
        unpacked = work / "input"
        output = work / "output"
        with zipfile.ZipFile(archive) as source:
            remaining = shutil.disk_usage(work).free - 256 * 1024**2
            if sum(entry.file_size for entry in source.infolist()) > remaining:
                raise OSError("保存先の空き容量が不足しています（256 MiB以上の余裕が必要です）")
            source.extractall(unpacked)

        world_roots = [
            level.parent
            for level in unpacked.rglob("level.dat")
            if level.is_file() and (level.parent / "db").is_dir()
        ]
        if len(world_roots) != 1:
            raise ValueError("level.dat と db/ を含むワールドが1個必要です")

        subprocess.run(
            [java, "-jar", str(jar), "-i", str(world_roots[0]),
             "-f", OUTPUT_FORMAT, "-o", str(output)],
            check=True, timeout=1800,
        )
        if not (output / "level.dat").is_file() or not (output / "region").is_dir():
            raise ValueError("変換結果に level.dat または region/ がありません")
        if destination.exists() or destination.is_symlink():
            raise FileExistsError(f"出力先がすでに存在します: {destination}")
        output.rename(destination)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("parent", type=Path, help="生徒ごとのフォルダが入った親フォルダ")
    parser.add_argument("--jar", required=True, type=Path, help="Chunker CLIのJAR")
    args = parser.parse_args()
    parent = args.parent.resolve()
    jar = args.jar.resolve()
    java = shutil.which("java")
    if not parent.is_dir():
        parser.error(f"親フォルダが見つかりません: {parent}")
    if not jar.is_file():
        parser.error(f"Chunker CLIのJARが見つかりません: {jar}")
    if java is None:
        parser.error("Java 17以上をインストールし、java をPATHに追加してください")

    failures = []

    def report_error(error):
        failures.append((error.filename, error))

    archives = []
    is_junction = getattr(os.path, "isjunction", lambda _: False)
    for directory, folders, names in os.walk(parent, onerror=report_error):
        current = Path(directory)
        depth = len(current.relative_to(parent).parts)
        folders[:] = [
            name for name in folders
            if depth < 9 and not name.startswith(".")
            and name.casefold() not in {OUTPUT_FOLDER, "mc-migrate-backups"}
            and not is_junction(current / name)
        ]
        if not depth:
            continue
        student = parent / current.relative_to(parent).parts[0]
        for name in names:
            path = current / name
            if path.suffix.lower() in WORLD_EXTENSIONS and path.is_file() and not path.is_symlink():
                archives.append((student, path))
    archives.sort()
    if not archives and not failures:
        print("生徒フォルダ内に .mcworld / .mkworld が見つかりません", file=sys.stderr)
        return 1

    names = Counter((student, archive.stem.casefold()) for student, archive in archives)
    converted = skipped = 0
    for student, archive in archives:
        label = archive.relative_to(parent)
        destination = student / OUTPUT_FOLDER / archive.stem
        try:
            if names[student, archive.stem.casefold()] > 1:
                raise ValueError("同じ出力名になるファイルがあります")
            if destination.is_symlink():
                raise ValueError("出力先にシンボリックリンクがあります")
            if (destination / "level.dat").is_file() and (destination / "region").is_dir():
                print(f"スキップ {label}", flush=True)
                skipped += 1
                continue
            if destination.exists() or destination.parent.is_symlink() or is_junction(destination.parent):
                raise ValueError("出力先が既存のファイル・フォルダと衝突しています")
            print(f"変換中 {label}", flush=True)
            convert_world(archive, destination, java, jar)
            converted += 1
        except (OSError, ValueError, RuntimeError, subprocess.SubprocessError,
                zipfile.BadZipFile) as error:
            failures.append((label, error))

    print(f"変換 {converted}件 / スキップ {skipped}件 / 失敗 {len(failures)}件")
    for label, error in failures:
        print(f"失敗 {label}: {error}", file=sys.stderr)
    return int(bool(failures))


if __name__ == "__main__":
    sys.exit(main())
