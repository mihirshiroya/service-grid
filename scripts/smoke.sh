#!/bin/sh
set -eu
export DOTNET_ENVIRONMENT=Development
dotnet src/Api/bin/${CONFIGURATION:-Debug}/net10.0/Api.dll --urls http://127.0.0.1:5082 --webroot "$PWD/web/dist/web/browser" &
pid=$!
trap 'kill "$pid"' EXIT
curl -fsS --retry 6 --retry-connrefused http://127.0.0.1:5082/health/live
kill -0 "$pid"
python tests/api.py
python tests/browser.py
sh scripts/client.sh
git diff --exit-code -- web/openapi.json web/src/app/api
test -z "$(git ls-files --others --exclude-standard web/src/app/api)"
sh scripts/probe.sh
