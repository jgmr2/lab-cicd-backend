#!/usr/bin/env bash
# Rollback de una app, compatible con Argo CD Image Updater.
# Se ejecuta dentro del contenedor tools:
#   docker compose -f platform/docker-compose.yml run --rm tools bash platform/rollback.sh <app> [...]
#
#   rollback.sh backend --history   # versiones desplegadas (historial de Argo CD)
#   rollback.sh backend             # vuelve a la version previa y veta la actual
#   rollback.sh frontend 1.0.4      # vuelve a una version concreta y veta la actual
#   rollback.sh backend --resume    # deja de fijar: vuelve a seguir la ultima version NO vetada
#   rollback.sh backend --unban     # --resume y ademas quita todos los vetos
#
# Como funciona: Image Updater siempre busca el tag semver mas alto. Para que no "deshaga"
# el rollback, el script (1) veta la version mala en ignoreTags y (2) fija imageName a la
# version elegida, de modo que Image Updater se queda ahi hasta --resume.
set -euo pipefail
APP_SHORT="${1:?Uso: rollback.sh <backend|frontend> [version|--history|--resume|--unban]}"
APP="lab-cicd-$APP_SHORT"
IMAGE="ghcr.io/jgmr2/$APP"
TRACK="1.x"          # restriccion normal: cualquier 1.y.z (debe coincidir con platform/argocd/*.yaml)
NS=argocd

current_tag() {
  kubectl -n lab get deploy "$APP" -o jsonpath='{.spec.template.spec.containers[0].image}' | sed 's/.*://'
}

show_history() {
  # Argo CD guarda el historial de syncs con las imagenes de cada revision.
  kubectl -n "$NS" get application "$APP" -o json |
    python3 -c 'import json,sys
h=json.load(sys.stdin).get("status",{}).get("history",[])
for e in h:
    imgs=e.get("source",{}).get("kustomize",{}).get("images",["(tag base)"])
    print(e["id"], e.get("deployedAt",""), ", ".join(imgs))'
}

set_tracking() {  # $1 = tag o restriccion que sigue Image Updater
  kubectl -n "$NS" patch imageupdater "$APP" --type json \
    -p "[{\"op\":\"replace\",\"path\":\"/spec/applicationRefs/0/images/0/imageName\",\"value\":\"$IMAGE:$1\"}]"
}

case "${2:-}" in
  --history) show_history; exit 0 ;;
  --resume)
    set_tracking "$TRACK"
    echo "Image Updater vuelve a seguir la ultima version no vetada de $APP."; exit 0 ;;
  --unban)
    set_tracking "$TRACK"
    kubectl -n "$NS" patch imageupdater "$APP" --type json \
      -p '[{"op":"replace","path":"/spec/applicationRefs/0/commonUpdateSettings/ignoreTags","value":[]}]'
    echo "Vetos eliminados: Image Updater volvera a desplegar la ultima version."; exit 0 ;;
esac

BAD=$(current_tag)
TARGET="${2:-}"
if [ -z "$TARGET" ]; then
  TARGET=$(kubectl -n "$NS" get application "$APP" -o json | python3 -c '
import json,sys
bad=sys.argv[1]
h=json.load(sys.stdin).get("status",{}).get("history",[])
for e in reversed(h):
    for i in e.get("source",{}).get("kustomize",{}).get("images",[]):
        tag=i.rsplit(":",1)[-1]
        if tag!=bad: print(tag); sys.exit()
' "$BAD")
fi
[ -n "$TARGET" ] || { echo "No encontre version previa en el historial; indicala: rollback.sh $APP_SHORT <version>"; exit 1; }
[ "$TARGET" != "$BAD" ] || { echo "$APP ya esta en $TARGET"; exit 1; }

echo "Rollback $APP: $BAD -> $TARGET (vetando $BAD y fijando $TARGET)"

# 1) vetar la version mala (para cuando se haga --resume)
kubectl -n "$NS" patch imageupdater "$APP" --type json \
  -p "[{\"op\":\"add\",\"path\":\"/spec/applicationRefs/0/commonUpdateSettings/ignoreTags/-\",\"value\":\"$BAD\"}]"

# 2) fijar la version buena en Image Updater y en la Application (mismo mecanismo que usa Image Updater)
set_tracking "$TARGET"
kubectl -n "$NS" patch application "$APP" --type merge \
  -p "{\"spec\":{\"source\":{\"kustomize\":{\"images\":[\"$IMAGE:$TARGET\"]}}}}"

echo "Esperando el rollout..."
kubectl -n lab rollout status deploy/"$APP" --timeout=180s
echo "Hecho. Version actual: $(current_tag)"
echo "Cuando publiques una version corregida, ejecuta:  rollback.sh $APP_SHORT --resume"
