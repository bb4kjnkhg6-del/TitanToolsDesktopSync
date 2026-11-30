#!/usr/bin/env bash
set -euo pipefail
app="${1:?Pass the staged app bundle}"
fixture="$(mktemp -d)"
trap 'rm -rf "$fixture"' EXIT
exporter="$app/Contents/MacOS/TitanToolsExport"
mkdir -p "$fixture/SavedVariables"
save="$fixture/SavedVariables/TitanTools.lua"
cat >"$save" <<'EOF'
TitanToolsProfessionCache = { ["version"]=1, ["owners"]={["Player-1"]={["name"]="Sample Smith",["professions"]={[165]={["revision"]=100,["digest"]="113252308",["ids"]={2149}}}}} }
TitanToolsData = { ["lootHistory"]={{["item"]="item:2318",["winner"]="Sample Smith"}} }
EOF
touch -t 202501010101 "$save"
"$exporter" profiles "$save" >"$fixture/profiles.json"
"$exporter" export "$save" Player-1 owned >"$fixture/upload.json"
python3 - "$fixture" <<'PY'
import base64
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
profiles = json.loads((root / "profiles.json").read_text())
assert profiles == [{"id": "Player-1", "name": "Sample Smith"}], profiles
upload = json.loads((root / "upload.json").read_text())
raw = base64.b64decode(upload["recipes"].split(".")[4])
assert raw.decode() == "TitanTools\tGuildRecipes\t1\nSample Smith\t165\t2149"
loot = base64.b64decode(upload["loot"])
loot = bytes((byte - 37 - (index + 1) % 157) % 256 for index, byte in enumerate(loot))
assert b"|item:2318|Sample Smith|" in loot
PY
if "$exporter" export "$save" unknown owned >/dev/null 2>&1; then
    printf 'Exporter accepted a mismatched character.\n' >&2
    exit 1
fi
"$app/Contents/MacOS/TitanToolsDesktopSync" --self-test
