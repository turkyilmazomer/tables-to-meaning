#!/usr/bin/env bash
# Checks the exported OWL with ROBOT (the OWL API, which Protégé also uses): for each bundled sample it exports the
# ontology Auto mode builds as RDF/XML, with and without provenance, and runs
#   robot validate-profile --profile DL   (is it OWL 2 DL?)
#   robot reason --reasoner HermiT        (is it consistent, with no unsatisfiable classes?)
#   robot convert --format ofn            (does the OWL API read every axiom?)
# Optional and not part of CI: it needs Docker and a running instance. The results are written up in
# docs/operations.md ("Export check").
#
# Usage, with an instance running (docker compose up --build, or dotnet run --project src/TablesToMeaning.AppHost):
#   scripts/check-exports.sh [base-url]        # default http://localhost:8080
#
# Environment:
#   OUT_DIR       where the exports and ROBOT's reports go (default: a new temporary folder, printed at the end)
#   ROBOT_IMAGE   the ROBOT image (default below, pinned by digest)
#   SAMPLES       samples to check (default "aero chinook northwind")
#
# The instance allows 5 new sessions a minute per address by default; this script creates one per sample.

set -euo pipefail

BASE="${1:-http://localhost:8080}"
BASE="${BASE%/}"
ROBOT_IMAGE="${ROBOT_IMAGE:-obolibrary/robot:v1.9.10@sha256:eadf0156864d66e3b7c626846693393955c4aee87d2f3382505fcbec02da8200}"
SAMPLES="${SAMPLES:-aero chinook northwind}"
OUT_DIR="${OUT_DIR:-$(mktemp -d "${TMPDIR:-/tmp}/ontology-exports.XXXXXX")}"
POLL_SECONDS=1
POLL_ATTEMPTS=300

mkdir -p "$OUT_DIR"
command -v docker >/dev/null || { echo "error: docker is required" >&2; exit 1; }
curl -fsS "$BASE/api/samples" >/dev/null || { echo "error: no instance answers at $BASE" >&2; exit 1; }

json_field() { python3 -c "import json,sys; print(json.load(sys.stdin)[sys.argv[1]])" "$1"; }

wait_for() { # url field value...
  local url="$1" field="$2"; shift 2
  for _ in $(seq "$POLL_ATTEMPTS"); do
    local status
    status="$(curl -fsS "$url" | json_field "$field")"
    for wanted in "$@"; do [[ "$status" == "$wanted" ]] && { echo "$status"; return 0; }; done
    sleep "$POLL_SECONDS"
  done
  echo "error: gave up waiting for $url" >&2
  return 1
}

robot() {
  docker run --rm --user "$(id -u):$(id -g)" -v "$OUT_DIR:/work" -w /work "$ROBOT_IMAGE" robot "$@"
}

failures=0
check() { # label command...
  local label="$1"; shift
  if "$@" >"$OUT_DIR/$label.log" 2>&1; then
    printf '  %-34s ok\n' "$label"
  else
    printf '  %-34s FAILED (see %s)\n' "$label" "$OUT_DIR/$label.log"
    failures=$((failures + 1))
  fi
}

for sample in $SAMPLES; do
  echo "$sample"
  session="$(curl -fsS -X POST "$BASE/api/sessions" -H 'Content-Type: application/json' -d "{\"sampleId\":\"$sample\"}" | json_field sessionId)"
  [[ "$(wait_for "$BASE/api/sessions/$session" pipelineStatus completed failed)" == completed ]] || { echo "error: the pipeline failed for $sample" >&2; exit 1; }
  curl -fsS -X POST "$BASE/api/sessions/$session/auto" >/dev/null

  for provenance in true false; do
    name="$sample-provenance-$provenance"
    curl -fsS "$BASE/api/sessions/$session/export?artifact=ontology&format=rdfXml&provenance=$provenance" -o "$OUT_DIR/$name.rdf"
    check "$name: DL profile" robot validate-profile --profile DL --input "$name.rdf" --output "$name.dl-profile.txt"
    check "$name: HermiT" robot reason --reasoner HermiT --input "$name.rdf" --output "$name.reasoned.owl"
    check "$name: OWL API read" robot convert --input "$name.rdf" --format ofn --output "$name.ofn"
  done
done

echo
echo "exports and reports: $OUT_DIR"
if (( failures > 0 )); then
  echo "$failures check(s) failed"
  exit 1
fi
echo "all checks passed"
