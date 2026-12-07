#!/usr/bin/env bash
# Änderungshistorie aus git für „Hilfe → Änderungshistorie“: je Eintrag auf main (zusammengeführter Pull Request oder
# direkter Commit) Datum, Titel und die einzelnen Commits mit ihrer Beschreibung. Der Server-Build hat kein .git – deshalb
# wird die Datei vor dem Ausliefern erzeugt und mit ins Archiv gelegt (siehe README, Ausliefern).
# Keine Namen oder E-Mail-Adressen (Co-Authored-By und ähnliche Zeilen werden weggelassen).
#
# Aufruf: tools/changelog.sh [Zieldatei]   (Standard: backend/Verein.Api/changelog.txt)
#
# Format (Zeilen):  @@ <kurz-hash> <ISO-Datum> [<PR-Nummer>]
#                   T <Titel>
#                   - <Commit-Betreff>
#                   > <Zeile der Commit-Beschreibung>
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
out="${1:-backend/Verein.Api/changelog.txt}"
tmp="$out.tmp"

# Betreff und Beschreibung eines Commits (ohne Trailer wie Co-Authored-By, Claude-Session, Signed-off-by).
commit() {
  echo "- $(git log -1 --format=%s "$1")"
  git log -1 --format=%b "$1" \
    | grep -Ev '^(Co-Authored-By|Claude-Session|Signed-off-by|Reviewed-by):|Generated with \[?Claude Code|claude\.ai/code/session' \
    | sed -n '/[^[:space:]]/s/^/> /p' || true
}

{
  echo "# Erzeugt $(date -u +%Y-%m-%dT%H:%M:%SZ) aus $(git rev-parse --short HEAD)"
  git log --first-parent --format='%H %h %cI %P' | while read -r full short date p1 p2 _; do
    subject="$(git log -1 --format=%s "$full")"
    if [ -n "${p2:-}" ]; then
      # Zusammengeführter Pull Request: Titel in der ersten Zeile der Nachricht, darunter die Commits des Zweigs.
      title="$(git log -1 --format=%b "$full" | sed -n '/[^[:space:]]/{p;q;}')"
      pr="$(printf '%s\n' "$subject" | sed -n 's/^Merge pull request #\([0-9][0-9]*\).*/\1/p')"
      echo "@@ $short $date $pr"
      echo "T ${title:-$subject}"
      for c in $(git rev-list --reverse --no-merges "$p1..$p2"); do commit "$c"; done
    else
      echo "@@ $short $date"
      echo "T $subject"
      commit "$full" | tail -n +2
    fi
  done
} > "$tmp"
mv "$tmp" "$out"
echo "Änderungshistorie geschrieben: $out"
