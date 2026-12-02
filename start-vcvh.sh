#!/usr/bin/env sh
set -eu
cd "$(dirname "$0")"
pointer=artifacts/creator-updates/active.txt
if [ -f "$pointer" ]; then
    id=$(cat "$pointer")
    if printf '%s\n' "$id" | grep -Eq '^[0-9a-f]{12}-[0-9a-f]{8}$'; then
        executable="artifacts/creator-updates/$id/VCVH.Creator"
        if [ -x "$executable" ]; then exec "$executable"; fi
    fi
fi
exec dotnet run --project src/VCVH.Creator --configuration Release
