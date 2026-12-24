#!/bin/sh
# Run from the repository root with Mono installed.
set -eu
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cat > "$work/engine" <<'EOF'
#!/bin/sh
set -eu
test "$5" = "-o"
mkdir -p "$6/region"
echo new > "$6/level.dat"
EOF
chmod +x "$work/engine"
mcs -langversion:5 -r:System.IO.Compression.FileSystem -r:System.IO.Compression \
    -out:"$work/test.exe" windows/WorldConverter.cs tests/Duplicates.cs
mono "$work/test.exe" "$work/engine"
