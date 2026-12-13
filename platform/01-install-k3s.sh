#!/usr/bin/env bash
# Instala k3s (un solo nodo) en esta maquina. REQUIERE sudo.
# Uso:  sudo bash platform/01-install-k3s.sh <usuario>
set -euo pipefail
TARGET_USER="${1:-${SUDO_USER:-}}"
[ -n "$TARGET_USER" ] || { echo "Uso: sudo bash $0 <usuario>"; exit 1; }

curl -sfL https://get.k3s.io | INSTALL_K3S_CHANNEL=stable sh -s - \
  --write-kubeconfig-mode 600 \
  --disable metrics-server

HOME_DIR=$(getent passwd "$TARGET_USER" | cut -d: -f6)
mkdir -p "$HOME_DIR/.kube"
cp /etc/rancher/k3s/k3s.yaml "$HOME_DIR/.kube/config"
chown -R "$TARGET_USER": "$HOME_DIR/.kube"
chmod 600 "$HOME_DIR/.kube/config"
echo "k3s instalado. kubeconfig copiado a $HOME_DIR/.kube/config"
