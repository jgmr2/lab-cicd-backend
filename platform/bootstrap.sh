#!/usr/bin/env bash
# Monta toda la plataforma del laboratorio sobre k3s (en Docker, ver docker-compose.yml):
#   monitoring: kube-prometheus-stack (Prometheus, Alertmanager, Grafana) + Loki + Alloy
#   argocd:     Argo CD + Argo CD Image Updater
#   lab:        backend (+ Redis) y frontend, desplegados por Argo CD desde GitHub
#
# Se ejecuta dentro del contenedor "tools" (kubectl + helm):
#   docker compose -f platform/docker-compose.yml run --rm tools bash platform/bootstrap.sh
# Es idempotente: se puede relanzar para aplicar cambios en values/ o argocd/.
set -euo pipefail
cd "$(dirname "$0")"

echo "==> Esperando a k3s"
kubectl wait --for=condition=Ready node --all --timeout=180s
until kubectl get crd ingressroutes.traefik.io >/dev/null 2>&1; do sleep 3; done   # Traefik instalado

helm repo add prometheus-community https://prometheus-community.github.io/helm-charts >/dev/null
helm repo add grafana https://grafana.github.io/helm-charts >/dev/null
helm repo add argo https://argoproj.github.io/argo-helm >/dev/null
helm repo update >/dev/null

echo "==> Monitoreo"
helm upgrade --install kps prometheus-community/kube-prometheus-stack --version 96.2.1 \
  -n monitoring --create-namespace -f values/kube-prometheus-stack.yaml --wait --timeout 15m
helm upgrade --install loki grafana/loki --version 7.7.0 \
  -n monitoring -f values/loki.yaml --wait --timeout 10m
helm upgrade --install alloy grafana/alloy --version 1.16.1 \
  -n monitoring -f values/alloy.yaml --wait --timeout 5m

echo "==> Argo CD"
helm upgrade --install argocd argo/argo-cd --version 10.20.9 \
  -n argocd --create-namespace -f values/argocd.yaml --wait --timeout 10m
helm upgrade --install argocd-image-updater argo/argocd-image-updater --version 1.5.2 \
  -n argocd -f values/image-updater.yaml --wait --timeout 5m

echo "==> Aplicaciones"
kubectl apply -f argocd/

echo
echo "Listo. Argo CD tarda 1-2 min en sincronizar. Accesos (desde el navegador del host):"
echo "  App:          http://localhost/"
echo "  Argo CD:      http://argocd.localhost   (admin / $(kubectl -n argocd get secret argocd-initial-admin-secret -o jsonpath='{.data.password}' | base64 -d))"
echo "  Grafana:      http://grafana.localhost  (admin / lab-admin)"
echo "  Prometheus:   http://prometheus.localhost"
echo "  Alertmanager: http://alertmanager.localhost"
