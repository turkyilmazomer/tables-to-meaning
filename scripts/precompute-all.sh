#!/usr/bin/env bash
# Runs the nine Claude precompute runs for the bundled samples:
#   claude-opus-5-5 full and schema-only (shipped with the app) and claude-sonnet-5-5 full (evaluation only)
#   for aero, chinook and northwind.
#
# Usage (from any directory, in a shell where ANTHROPIC_API_KEY is exported):
#   scripts/precompute-all.sh
#
# Environment:
#   ANTHROPIC_API_KEY  required; the script stops at once when it is not set. It is never printed.
#   BUDGET_USD         limit in USD for this invocation (default 5). A run is not started when the cost so far
#                      plus that run's --max-cost would exceed it. Skipped runs cost nothing and are not counted.
#   FORCE=1            rerun runs whose output file already exists (default: skip them, so a failed batch
#                      can be resumed without paying twice).
#
# Each run passes --max-cost: precompute estimates the cost first and refuses to start above it. The actual
# cost (from the token usage the API reports) is printed after each run and summed at the end.

set -euo pipefail
export LC_ALL=C   # decimal points in printf/awk, whatever the shell's locale

if [[ -z "${ANTHROPIC_API_KEY:-}" ]]; then
  echo "error: ANTHROPIC_API_KEY is not set in this shell. Export it here and run the script again." >&2
  exit 1
fi

budget="${BUDGET_USD:-5}"
force="${FORCE:-0}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$repo/tools/TablesToMeaning.SampleBuilder"
opus="claude-opus-5-5"
sonnet="claude-sonnet-5-5"

# sample  data-policy  model  max-cost-usd
runs=(
  "aero      full         $opus    1.00"
  "aero      schema-only  $opus    1.00"
  "aero      full         $sonnet  0.50"
  "chinook   full         $opus    1.00"
  "chinook   schema-only  $opus    1.00"
  "chinook   full         $sonnet  0.50"
  "northwind full         $opus    1.00"
  "northwind schema-only  $opus    1.00"
  "northwind full         $sonnet  0.50"
)

output_path() {
  local sample="$1" policy="$2" model="$3"
  if [[ "$model" == "$opus" ]]; then
    echo "$repo/samples/$sample/precomputed/llm-$policy.json"
  else
    echo "$repo/samples/$sample/precomputed/evaluation/llm-$policy.$model.json"
  fi
}

add() { awk -v a="$1" -v b="$2" 'BEGIN { printf "%.4f", a + b }'; }
above() { awk -v a="$1" -v b="$2" 'BEGIN { exit !(a > b) }'; }

total="0"
summary=()
log="$(mktemp -t precompute-all.XXXXXX)"

print_summary() {
  echo
  echo "=== summary ==="
  if ((${#summary[@]} > 0)); then
    printf '%s\n' "${summary[@]}"
  fi
  printf 'total     $%.2f of $%.2f budget\n' "$total" "$budget"
  rm -f "$log"
}
trap print_summary EXIT

echo "building SampleBuilder (Release)..."
dotnet build "$project" -c Release -v quiet --nologo > /dev/null

for run in "${runs[@]}"; do
  read -r sample policy model max_cost <<< "$run"
  label="$(printf '%-9s %-11s %s' "$sample" "$policy" "$model")"
  path="$(output_path "$sample" "$policy" "$model")"

  if [[ -f "$path" && "$force" != "1" ]]; then
    echo
    echo "--- $label: skipped, ${path#"$repo"/} exists (set FORCE=1 to rerun)"
    summary+=("skipped   $label")
    continue
  fi

  if above "$(add "$total" "$max_cost")" "$budget"; then
    echo "error: \$$total spent; $label (--max-cost $max_cost) could exceed the \$$budget budget. Stopping." >&2
    exit 1
  fi

  echo
  echo "--- $label (--max-cost $max_cost)"
  dotnet run --project "$project" -c Release --no-build -- \
    precompute --repo "$repo" --sample "$sample" --data-policy "$policy" --model "$model" --max-cost "$max_cost" 2>&1 | tee "$log"

  cost="$(awk '/^cost-usd/ { print $2 }' "$log")"
  if [[ -z "$cost" ]]; then
    echo "error: no cost line in the output of $label. Stopping." >&2
    exit 1
  fi

  total="$(add "$total" "$cost")"
  printf 'actual    $%.4f (total so far $%.2f of $%.2f)\n' "$cost" "$total" "$budget"
  summary+=("$(printf '$%.4f   %s' "$cost" "$label")")
done
