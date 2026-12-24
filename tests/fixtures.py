"""Prepare isolated classroom fixtures and run the Python CLI against a mock JVM."""
from pathlib import Path
import os
import subprocess
import sys
import zipfile

root = Path(sys.argv[1])
school = root / "教育版" / "生徒"
for name in ("学校", "読取不可"):
    (school / name / "db").mkdir(parents=True)
    (school / name / "level.dat").write_text("source")
title = school / "読取不可" / "levelname.txt"
title.touch()
title.chmod(0)
room = root / "教室"
for student in "ABDE":
    (room / student).mkdir(parents=True)
(room / "B").chmod(0)
(room / "A" / "提出").mkdir()
archive = room / "A" / "提出" / "提出物.mcworld"
with zipfile.ZipFile(archive, "w") as z:
    z.writestr("level.dat", "source")
    z.writestr("db/table", "example")
(room / "D" / "broken.mcworld").write_text("bad")
(room / "E" / "link.mcworld").symlink_to(archive)

java = root / "java"
java.write_text('#!/bin/sh\nset -eu\nmkdir -p "$8/region"\necho new > "$8/level.dat"\n')
java.chmod(0o700)
cli = Path(__file__).resolve().parents[1] / "convert_worlds.py"
result = subprocess.run([sys.executable, cli, room, "--jar", java], capture_output=True, text=True,
                        env=dict(os.environ, PATH=str(root) + os.pathsep + os.environ["PATH"]), timeout=15)
assert result.returncode == 1 and "変換 1件 / スキップ 0件 / 失敗 2件" in result.stdout, result
assert (room / "A" / "java-1.21.4" / "提出物" / "level.dat").is_file()
print("Python recovery tests passed")
