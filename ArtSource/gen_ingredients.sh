#!/bin/bash
# Generates every ingredient in ingredients.tsv, one image call each, strictly one after another (about US$0.04 each).
# Needs ANTHROPIC_BASE_URL and ANTHROPIC_AUTH_TOKEN in the environment (gen.sh reads them; they are never printed).
# Output: ArtSource/<name>_raw.png (skips any that already exist, so it is safe to re-run after a failure).
cd "$(dirname "$0")"
COMMON=" A single food item as a game icon, centered, filling most of the frame, bold thick black outline, very simple and instantly recognizable silhouette, bright vivid saturated colors. Do not use pink or magenta anywhere on the food. Background: one perfectly flat solid bright magenta color (RGB 255,0,255) filling the entire image edge to edge, no gradient, no paper texture, no table, no text, no border, no shadow."
while IFS='|' read -r name subject; do
  [ -z "$name" ] && continue
  if [ -f "${name}_raw.png" ] || [ -f "archive/${name}_raw.png" ]; then echo "[$name] already exists, skipping"; continue; fi
  echo "[$name] generating..."
  SIZE="1024x1024" ./gen.sh "$name" "$subject$COMMON" 2>&1 | tail -2 || echo "[$name] FAILED"
done < ingredients.tsv
echo "ALL DONE"
