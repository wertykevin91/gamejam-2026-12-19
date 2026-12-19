#!/bin/bash
# Usage: gen.sh <output_name_without_ext> "<subject prompt>"
# Prepends the shared Lat-style prefix, calls the image API once, saves ArtSource/<name>_raw.png. The key/URL come from env vars and are never printed.
set -e
cd "$(dirname "$0")"
name="$1"; subject="$2"
prompt="$(cat style-prefix.txt) $subject"
PJ="$(printf "%s" "$prompt" | sed 's/\\/\\\\/g; s/"/\\"/g' | awk '{printf "\"%s\"", $0}')"
if [ -n "$SIZE" ]; then body="{\"model\":\"jam-image\",\"size\":\"$SIZE\",\"prompt\":$PJ}"; else body="{\"model\":\"jam-image\",\"prompt\":$PJ}"; fi
curl -s --max-time 240 -X POST "$ANTHROPIC_BASE_URL/v1/images/generations" -H "Authorization: Bearer $ANTHROPIC_AUTH_TOKEN" -H "Content-Type: application/json" -d "$body" -o "${name}_resp.json" -w "HTTP %{http_code}\n"
powershell -NoProfile -Command "\$j = Get-Content '${name}_resp.json' -Raw | ConvertFrom-Json; if (-not \$j.data -or -not \$j.data[0].b64_json) { 'NO IMAGE: ' + (\$j | ConvertTo-Json -Depth 4 -Compress).Substring(0,300); exit 1 }; [IO.File]::WriteAllBytes('${name}_raw.png', [Convert]::FromBase64String(\$j.data[0].b64_json)); 'saved ${name}_raw.png'"
rm -f "${name}_resp.json"
