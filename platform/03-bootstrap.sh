#!/usr/bin/env bash
# Monta toda la plataforma del laboratorio sobre k3s:
#   monitoring: kube-prometheus-stack (Prometheus, Alertmanager, Grafana) + Loki + Alloy
#   argocd:     Argo CD + Argo CD Image Updater
#   lab:        las dos aplicaciones, desplegadas por Argo CD desde GitHub
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$HOME/.local/bin:$PATH"

helm repo add prometheus-community https://prometheus-community.github.io/helm-charts >/dev/null
helm repo add grafana https://grafana.github.io/helm-charts >/dev/null
helm repo add argo https://argoproj.github.io/argo-helm >/dev/null
helm repo update >/dev/null

echo "==> Monitoreo"
helm upgrade --install kps prometheus-community/kube-prometheus-stack --version 96.2.1 \
  -n monitoring --create-namespace -f values/kube-prometheus-stack.yaml --wait --timeout 10m
helm upgrade --install loki grafana/loki --version 7.7.0 \
  -n monitoring -f values/loki.yaml --wait --timeout 10m
helm upgrade --install alloy grafana/alloy --version 1.16.1 \
  -n monitoring -f values/alloy.yaml --wait

echo "==> Argo CD"
helm upgrade --install argocd argo/argo-cd --version 10.20.9 \
  -n argocd --create-namespace -f values/argocd.yaml --wait --timeout 10m
helm upgrade --install argocd-image-updater argo/argocd-image-updater --version 1.5.2 \
  -n argocd -f values/image-updater.yaml --wait

echo "==> Aplicaciones"
kubectl apply -f argocd/

echo
echo "Listo. Accesos:"
echo "  App:        http://localhost/"
echo "  Argo CD:    http://argocd.localhost   (usuario admin)"
echo "              password: kubectl -n argocd get secret argocd-initial-admin-secret -o jsonpath='{.data.password}' | base64 -d"
echo "  Grafana:    http://grafana.localhost  (admin / ver values/kube-prometheus-stack.yaml)"
echo "  Alertas:    http://alertmanager.localhost  |  Prometheus: http://prometheus.localhost"
