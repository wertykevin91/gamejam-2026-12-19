#!/bin/bash
# Generates every character in animals.tsv, one image call each, strictly one after another.
# Needs ANTHROPIC_BASE_URL and ANTHROPIC_AUTH_TOKEN in the environment (gen.sh reads them; they are never printed).
# Output: ArtSource/<name>_raw.png (skips any that already exist, so it is safe to re-run after a failure).
cd "$(dirname "$0")"
COMMON=" Single character only, standing upright on two legs like a person, compact narrow pose with arms close to the body, full body from head to feet, facing the viewer. Do not use green anywhere on the character. Background: one perfectly flat solid saturated bright green color (RGB 0,200,0) filling the entire image edge to edge, no gradient, no paper texture, no scenery, no ground, no text, no border, no ground shadow."
while IFS='|' read -r name subject; do
  [ -z "$name" ] && continue
  if [ -f "${name}_raw.png" ] || [ -f "archive/${name}_raw.png" ]; then echo "[$name] already exists, skipping"; continue; fi
  echo "[$name] generating..."
  SIZE="1024x1536" ./gen.sh "$name" "$subject$COMMON" 2>&1 | tail -2 || echo "[$name] FAILED"
done < animals.tsv
echo "ALL DONE"
