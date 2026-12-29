#!/bin/sh
# Build, and only test what actually built. Usage: ./check.sh live episode,pause 1
cd "$(dirname "$0")"; out=$(dotnet build -c Release -v q --nologo 2>&1) || { echo "$out" | grep error | sort -u | head; exit 1; }
[ $# -eq 0 ] && exit 0; what=$1; shift; exec node "tests/$what.mjs" "$@"
