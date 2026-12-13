#!/usr/bin/env bash
# Rollback de una app a una version anterior, vetando la version mala para que
# Image Updater no la vuelva a desplegar.
#
#   bash platform/rollback.sh backend            # vuelve a la version previa a la actual
#   bash platform/rollback.sh frontend 1.0.12    # vuelve a una version concreta
#   bash platform/rollback.sh backend --history  # muestra versiones desplegadas
#   bash platform/rollback.sh backend --unban    # quita los vetos (vuelve a seguir la ultima)
set -euo pipefail
APP_SHORT="${1:?Uso: rollback.sh <backend|frontend> [version|--history|--unban]}"
APP="lab-cicd-$APP_SHORT"
IMAGE="ghcr.io/jgmr2/$APP"
NS=argocd

current_tag() {
  kubectl -n lab get deploy "$APP" -o jsonpath='{.spec.template.spec.containers[0].image}' | sed 's/.*://'
}

history() {
  # Argo CD guarda el historial de syncs con las imagenes de cada revision.
  kubectl -n "$NS" get application "$APP" -o json |
    python3 -c 'import json,sys
h=json.load(sys.stdin).get("status",{}).get("history",[])
for e in h:
    imgs=e.get("source",{}).get("kustomize",{}).get("images",["(tag base)"])
    print(e["id"], e.get("deployedAt",""), ", ".join(imgs))'
}

case "${2:-}" in
  --history) history; exit 0 ;;
  --unban)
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

echo "Rollback $APP: $BAD -> $TARGET (vetando $BAD)"

# 1) vetar la version mala para que Image Updater no la reponga
kubectl -n "$NS" patch imageupdater "$APP" --type json \
  -p "[{\"op\":\"add\",\"path\":\"/spec/applicationRefs/0/commonUpdateSettings/ignoreTags/-\",\"value\":\"$BAD\"}]"

# 2) fijar la version buena en la Application (mismo mecanismo que usa Image Updater)
kubectl -n "$NS" patch application "$APP" --type merge \
  -p "{\"spec\":{\"source\":{\"kustomize\":{\"images\":[\"$IMAGE:$TARGET\"]}}}}"

echo "Esperando el rollout..."
kubectl -n lab rollout status deploy/"$APP" --timeout=180s
echo "Hecho. Version actual: $(current_tag)"
echo "Cuando publiques una version corregida (tag mas alto), Image Updater la desplegara sola."
