#!/bin/sh
set -eu
curl -fsS http://127.0.0.1:5082/openapi/v1.json >web/openapi.json
cd web
npm run generate
npx prettier --write 'src/app/api/**/*.ts' >/dev/null
