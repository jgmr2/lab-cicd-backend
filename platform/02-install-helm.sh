#!/usr/bin/env bash
# Instala helm en ~/.local/bin (sin sudo).
set -euo pipefail
VERSION="${HELM_VERSION:-v3.19.0}"
mkdir -p "$HOME/.local/bin"
tmp=$(mktemp -d)
curl -fsSL "https://get.helm.sh/helm-${VERSION}-linux-amd64.tar.gz" | tar xz -C "$tmp"
install -m 755 "$tmp/linux-amd64/helm" "$HOME/.local/bin/helm"
rm -rf "$tmp"
"$HOME/.local/bin/helm" version
