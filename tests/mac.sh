#!/bin/sh
set -e
cd "$(dirname "$0")/.."
OUT="$(mktemp -d)"
swiftc -swift-version 5 -parse-as-library macos/Sources/Agent.swift macos/Sources/Mac.swift tests/AgentTest.swift -o "$OUT/agenttest"
python3 tests/mock.py & MOCK=$!
trap 'kill $MOCK; rm -rf "$OUT"' EXIT
sleep 1
"$OUT/agenttest"
