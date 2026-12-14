# Herramientas para operar el cluster sin instalar nada en el host.
FROM alpine:3.22
ARG KUBECTL_VERSION=v1.37.4
ARG HELM_VERSION=v3.22.2
RUN apk add --no-cache bash curl git jq python3 ca-certificates \
 && curl -fsSL -o /usr/local/bin/kubectl "https://dl.k8s.io/release/${KUBECTL_VERSION}/bin/linux/amd64/kubectl" \
 && chmod +x /usr/local/bin/kubectl \
 && curl -fsSL "https://get.helm.sh/helm-${HELM_VERSION}-linux-amd64.tar.gz" | tar xz -C /tmp \
 && install -m 755 /tmp/linux-amd64/helm /usr/local/bin/helm && rm -rf /tmp/linux-amd64
COPY entrypoint.sh /entrypoint.sh
RUN chmod +x /entrypoint.sh
ENTRYPOINT ["/entrypoint.sh"]
CMD ["bash"]
