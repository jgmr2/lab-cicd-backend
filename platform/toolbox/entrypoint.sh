#!/bin/sh
# Copia el kubeconfig que escribe k3s y lo apunta al servicio "k3s" de la red de compose.
set -e
for _ in $(seq 60); do [ -s /kube/kubeconfig.yaml ] && break; sleep 2; done
[ -s /kube/kubeconfig.yaml ] || { echo "No encuentro /kube/kubeconfig.yaml: arranca antes el servicio k3s"; exit 1; }
mkdir -p /root/.kube
sed 's#https://127.0.0.1:6443#https://k3s:6443#' /kube/kubeconfig.yaml > /root/.kube/config
chmod 600 /root/.kube/config
exec "$@"
