#!/usr/bin/env bash
# Importa (o actualiza) el catálogo de ejercicios de free-exercise-db en producción y muestra el progreso.
# Uso en el VPS:  /opt/formio/importar-ejercicios.sh [--forzar] [--sin-esperar]
#   --forzar       encola una importación aunque haya otra en curso
#   --sin-esperar  solo encola y muestra el jobId
# Lee FORMIO_API_KEY, OWNER_EMAIL y OWNER_PASSWORD de /opt/formio/.env (lo genera el deploy). Es idempotente.
set -euo pipefail

DIR=$(cd "$(dirname "$0")" && pwd)
BASE=${FORMIO_BASE:-http://127.0.0.1:5090}
FORZAR=false
ESPERAR=true
for ARG in "$@"; do
  case "$ARG" in
    --forzar) FORZAR=true ;;
    --sin-esperar) ESPERAR=false ;;
    *) echo "Opción desconocida: $ARG" >&2; exit 2 ;;
  esac
done

set -a
# shellcheck disable=SC1091
. "$DIR/.env"
set +a

json() { printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'; }
campo() { sed -n "s/.*\"$1\":\"\{0,1\}\([^\",}]*\)\"\{0,1\}.*/\1/p" | head -1; }

login() {
  curl -fsS --max-time 20 -X POST "$BASE/api/auth/login" \
    -H "X-Api-Key: $FORMIO_API_KEY" -H 'Content-Type: application/json' \
    -d "{\"email\":\"$(json "$OWNER_EMAIL")\",\"password\":\"$(json "$OWNER_PASSWORD")\"}" | campo accessToken
}

TOKEN=$(login)
[ -n "$TOKEN" ] || { echo "No se pudo iniciar sesión con OWNER_EMAIL/OWNER_PASSWORD." >&2; exit 1; }

RESPUESTA=$(curl -sS --max-time 20 -X POST "$BASE/api/admin/ejercicios/importar?forzar=$FORZAR" \
  -H "X-Api-Key: $FORMIO_API_KEY" -H "Authorization: Bearer $TOKEN")
JOB=$(printf '%s' "$RESPUESTA" | campo jobId)
[ -n "$JOB" ] || { echo "La API no encoló la importación: $RESPUESTA" >&2; exit 1; }

if printf '%s' "$RESPUESTA" | grep -q '"yaEnCurso":true'; then
  echo "Ya había una importación en curso: job $JOB"
else
  echo "Importación encolada: job $JOB"
fi
echo "Progreso: curl -H \"X-Api-Key: ...\" -H \"Authorization: Bearer ...\" $BASE/api/admin/ejercicios/importar/$JOB"
$ESPERAR || exit 0

while true; do
  sleep 20
  ESTADO=$(curl -sS --max-time 20 -o /tmp/formio-importacion.$$ -w '%{http_code}' "$BASE/api/admin/ejercicios/importar/$JOB" \
    -H "X-Api-Key: $FORMIO_API_KEY" -H "Authorization: Bearer $TOKEN" || echo 000)
  CUERPO=$(cat /tmp/formio-importacion.$$ 2>/dev/null || true)
  rm -f /tmp/formio-importacion.$$
  if [ "$ESTADO" = "401" ]; then
    TOKEN=$(login) # el access token dura 60 min y la importación puede durar más
    continue
  fi
  [ "$ESTADO" = "200" ] || { echo "$(date +%T) la API respondió $ESTADO, reintento..."; continue; }

  E=$(printf '%s' "$CUERPO" | campo estado)
  echo "$(date +%T) $E · etapa $(printf '%s' "$CUERPO" | campo etapa) · $(printf '%s' "$CUERPO" | campo procesados)/$(printf '%s' "$CUERPO" | campo total) procesados · $(printf '%s' "$CUERPO" | campo nuevos) nuevos · $(printf '%s' "$CUERPO" | campo traducidos) traducidos · $(printf '%s' "$CUERPO" | campo sinTraducir) sin traducir · $(printf '%s' "$CUERPO" | campo errores) errores"
  case "$E" in
    terminada) echo "Listo."; exit 0 ;;
    fallida|eliminada) echo "La importación terminó como $E: $(printf '%s' "$CUERPO" | campo error)" >&2; exit 1 ;;
  esac
done
