#!/usr/bin/env bash
# Headless EditMode test runner for AncientWarfareUnity.
# Usage: bash tools/run_tests.sh [results.xml]
# IMPORTANT: no -quit with -runTests (Unity auto-exits when tests finish).
set -u
UNITY="C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe"
PROJ="C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity"
OUT="${1:-C:/Users/user/Desktop/Ancient Warfare/testresults.xml}"
LOG="C:/Users/user/Desktop/Ancient Warfare/unity_test_run.log"
"$UNITY" -batchmode -runTests -testPlatform EditMode \
  -projectPath "$PROJ" -testResults "$OUT" -logFile "$LOG"
echo "unity exit=$?"
if [ -f "$OUT" ]; then
  grep -oE '<test-run[^>]*' "$OUT" | head -c 400
  echo ""
  grep -oE 'result="Failed"[^>]*fullname="[^"]*"' "$OUT" | head -40
else
  echo "NO RESULTS XML — check $LOG (first run may need a repeat)"
fi