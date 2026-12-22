#!/bin/bash
# Runs inside the unityci/editor container: activate a free Personal license, prove the editor starts, return the seat.
set -u
ED=/opt/unity/Editor
LC=$(find $ED -type f -name Unity.Licensing.Client | head -1)
[ -x "$LC" ] || { echo "licensing client not found"; exit 1; }
redact() { sed -E 's/[A-Z0-9]{2}(-[A-Z0-9]{4}){5}/SERIAL-REDACTED/g; s/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}/EMAIL-REDACTED/g'; }
echo "== activate"
"$LC" --activate-all --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" --include-personal 2>&1 | redact | tail -30
echo "activation exit: ${PIPESTATUS[0]}"
echo "== editor start test"
mkdir -p /tmp/p
$ED/Unity -batchmode -nographics -quit -createProject /tmp/p/test -logFile /tmp/unity.log
rc=$?
echo "editor exit: $rc"
grep -aiE "licen|entitlement" /tmp/unity.log | redact | tail -12
echo "== return seat"
"$LC" --return-ulf 2>&1 | redact | tail -5
exit $rc
