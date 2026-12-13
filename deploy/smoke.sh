#!/bin/sh
# Prueba de humo del backend. Se usa en dos sitios:
#   - CI:      sh deploy/smoke.sh http://localhost:8080   (contra el contenedor recien construido)
#   - Cluster: Job PostSync de Argo CD                     (contra el Service ya desplegado)
# Si falla, la imagen no se publica (CI) o el sync queda en "Failed" (cluster).
set -eu
BASE="${1:-${BASE_URL:-http://localhost:8080}}"
CURL="curl -fsS --max-time 5"

echo "==> Smoke test contra $BASE"
curl -fsS --retry 15 --retry-connrefused --retry-all-errors --retry-delay 2 --max-time 5 "$BASE/healthz" >/dev/null
echo "    /healthz OK"

$CURL "$BASE/api/version"; echo

created=$($CURL -X POST -H 'Content-Type: application/json' -d '{"name":"smoke"}' "$BASE/api/items")
id=$(echo "$created" | sed -n 's/.*"id":\([0-9][0-9]*\).*/\1/p')
[ -n "$id" ] || { echo "No se pudo crear el item: $created"; exit 1; }
echo "    POST /api/items -> id=$id"

$CURL "$BASE/api/items/$id" >/dev/null
$CURL -X DELETE "$BASE/api/items/$id" >/dev/null
echo "    GET + DELETE OK"

$CURL "$BASE/metrics" | grep -q http_requests_received_total
echo "    /metrics OK"
echo "SMOKE OK"
