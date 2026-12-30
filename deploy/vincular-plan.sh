#!/usr/bin/env bash
# Vincula los ejercicios del plan de entrenamiento ya generado con el catálogo importado de free-exercise-db (tabla de
# equivalencias del generador) y completa el ejercicio de las series ya registradas, para que la app muestre las
# imágenes y el historial por ejercicio. Idempotente: no borra sesiones ni historial y se puede correr las veces que haga
# falta. La importación (importar-ejercicios.sh) ya lo corre sola al terminar.
# Uso en el VPS:  /opt/formio/vincular-plan.sh
# Lee FORMIO_API_KEY, OWNER_EMAIL y OWNER_PASSWORD de /opt/formio/.env (lo genera el deploy).
set -euo pipefail

DIR=$(cd "$(dirname "$0")" && pwd)
BASE=${FORMIO_BASE:-http://127.0.0.1:5090}
[ "$#" -eq 0 ] || { echo "Uso: $0 (sin opciones)" >&2; exit 2; }

set -a
# shellcheck disable=SC1091
. "$DIR/.env"
set +a

json() { printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'; }
campo() { sed -n "s/.*\"$1\":\"\{0,1\}\([^\",}]*\)\"\{0,1\}.*/\1/p" | head -1; }
lista() { sed -n "s/.*\"$1\":\[\([^]]*\)\].*/\1/p" | head -1 | tr -d '"'; }

TOKEN=$(curl -fsS --max-time 20 -X POST "$BASE/api/auth/login" \
  -H "X-Api-Key: $FORMIO_API_KEY" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$(json "$OWNER_EMAIL")\",\"password\":\"$(json "$OWNER_PASSWORD")\"}" | campo accessToken)
[ -n "$TOKEN" ] || { echo "No se pudo iniciar sesión con OWNER_EMAIL/OWNER_PASSWORD." >&2; exit 1; }

ESTADO=$(curl -sS --max-time 60 -o /tmp/formio-vinculo.$$ -w '%{http_code}' -X POST "$BASE/api/admin/plan/vincular-catalogo" \
  -H "X-Api-Key: $FORMIO_API_KEY" -H "Authorization: Bearer $TOKEN" || echo 000)
CUERPO=$(cat /tmp/formio-vinculo.$$ 2>/dev/null || true)
rm -f /tmp/formio-vinculo.$$
[ "$ESTADO" = "200" ] || { echo "La API respondió $ESTADO: $CUERPO" >&2; exit 1; }

echo "Puestos revisados:     $(printf '%s' "$CUERPO" | campo puestos)"
echo "Vinculados:            $(printf '%s' "$CUERPO" | campo vinculados)"
echo "Corregidos:            $(printf '%s' "$CUERPO" | campo corregidos)"
echo "Ya estaban vinculados: $(printf '%s' "$CUERPO" | campo yaVinculados)"
echo "Series actualizadas:   $(printf '%s' "$CUERPO" | campo seriesActualizadas)"
SIN_CATALOGO=$(printf '%s' "$CUERPO" | lista sinCatalogo)
SIN_EQUIVALENCIA=$(printf '%s' "$CUERPO" | lista sinEquivalencia)
[ -z "$SIN_EQUIVALENCIA" ] || echo "Sin equivalencia en la tabla (quedan como estaban): $SIN_EQUIVALENCIA"
if [ -n "$SIN_CATALOGO" ]; then
  echo "Sin ejercicio importado todavía: $SIN_CATALOGO" >&2
  echo "Corré /opt/formio/importar-ejercicios.sh (al terminar vuelve a vincular)." >&2
  exit 3
fi
echo "Listo."
