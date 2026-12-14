# lab-cicd-backend

API **.NET 10** (minimal API) del laboratorio CI/CD, más la **plataforma** completa en `platform/`:
k3s (en Docker) + Argo CD + Image Updater + Prometheus/Alertmanager/Grafana + Loki/Alloy.

Frontend: [lab-cicd-frontend](https://github.com/jgmr2/lab-cicd-frontend).

## Arquitectura

```
 GitHub (push a main)
   └─ GitHub Actions: unit → integración (+Redis) → docker build → humo (+Redis) → push a GHCR (1.0.<run>)
                                                                                   │
 Docker ─ contenedor k3s ──────────────────────────────────────────────────────────┼──────
   argocd       Image Updater ── consulta GHCR cada 2 min ─────────────────────────┘
                     │ actualiza el tag en la Application
                Argo CD ── sincroniza deploy/ ── Job de humo PostSync
   lab          frontend x2 (nginx)  ←  Traefik :80  →  backend x2 (/api) ──→ Redis (estado compartido)
   monitoring   Prometheus ← /metrics, ServiceMonitor, PrometheusRule → Alertmanager
                Alloy → Loki (logs JSON)          Grafana (métricas + logs + alertas)
```

**Balanceo de carga:** el Service de Kubernetes reparte las peticiones entre las réplicas del backend.
Como los datos viven en Redis y no en el pod, da igual qué réplica responda. Cada respuesta trae la
cabecera `X-Served-By` con el pod que la atendió, y el frontend lo muestra en el pie de página.

## Pruebas

Todo corre en contenedores; no hace falta instalar .NET.

| Tipo | Qué cubre | Dónde |
|---|---|---|
| Unitarias | `ItemStore`: validación, ids, toggle, orden | CI y local |
| Integración | API completa con `WebApplicationFactory` (rutas, códigos HTTP, health, métricas) + `RedisItemStore` contra Redis real (dos "réplicas" comparten datos) | CI (Redis como *service*) y local |
| Humo | Imagen real conectada a Redis: `/healthz`, `/readyz`, versión, crear/leer/borrar, `/metrics`, pods | CI y cluster (Job PostSync) |

En local, con Docker (PowerShell o bash):

```bash
docker network create labtest
docker run -d --name labredis --network labtest redis:7-alpine
docker run --rm --network labtest -e REDIS_TEST_CONNECTION=labredis:6379 -v "${PWD}:/src:ro" \
  mcr.microsoft.com/dotnet/sdk:10.0 sh -c "cp -r /src /work && cd /work && dotnet test tests/Api.UnitTests && dotnet test tests/Api.IntegrationTests"
```

Sin `REDIS_TEST_CONNECTION`, las pruebas de Redis aparecen como *omitidas*.

## Montar el laboratorio (todo en Docker)

> Requisitos: Docker Desktop (Windows/macOS) o Docker Engine (Linux) con **≥ 6 GB de RAM** asignados (usa ~4.7 GB),
> **~15 GB de disco** (≈7 GB el cluster, ≈2.5 GB imágenes de pruebas/herramientas, hasta 3 GB de métricas y logs) y los puertos 80, 443 y 6443 libres.

```bash
# 1. k3s en un contenedor (Traefik escucha en http://localhost)
docker compose -f platform/docker-compose.yml up -d k3s

# 2. monitoreo + Argo CD + Image Updater + apps (dentro del contenedor "tools": kubectl + helm)
docker compose -f platform/docker-compose.yml run --rm tools bash platform/bootstrap.sh

# Shell con kubectl/helm apuntando al cluster
docker compose -f platform/docker-compose.yml run --rm tools
```

El kubeconfig queda también en `platform/.kube/kubeconfig.yaml` (ignorado por git). Con él puedes usar
`kubectl` desde Windows: `$env:KUBECONFIG="platform/.kube/kubeconfig.yaml"`.

| Servicio | URL | Credenciales |
|---|---|---|
| App | http://localhost | — |
| Argo CD | http://argocd.localhost | `admin` / la imprime `bootstrap.sh` |
| Grafana | http://grafana.localhost | `admin` / `lab-admin` |
| Prometheus | http://prometheus.localhost | — |
| Alertmanager | http://alertmanager.localhost | — |

En Grafana: dashboard **Lab CI/CD**, logs en *Explore → Loki* (`{namespace="lab"}`), alertas en *Alerting*.

Apagar y encender: `docker compose -f platform/docker-compose.yml stop` / `start` (el cluster se conserva
en el volumen `k3s-data`). Borrar todo: `docker compose -f platform/docker-compose.yml down -v`.

## Despliegue automático

1. Haces push a `main`.
2. Si pasan las tres capas de pruebas, CI publica `ghcr.io/jgmr2/lab-cicd-backend:1.0.<run>` (paquete público).
3. Image Updater ve el tag semver más alto (restricción `1.x`) y actualiza la Application.
4. Argo CD hace un rolling update (`maxUnavailable: 0`) y ejecuta el Job de humo `PostSync`.

Los cambios en `deploy/` (manifiestos) no lanzan CI: Argo CD los aplica directamente desde Git.

## Rollback

```bash
T="docker compose -f platform/docker-compose.yml run --rm tools bash platform/rollback.sh"
$T backend --history   # versiones desplegadas
$T backend             # vuelve a la anterior, veta la actual y se queda fijo ahí
$T frontend 1.0.4      # a una versión concreta (también queda fija)
$T backend --resume    # vuelve a seguir la última versión no vetada
$T backend --unban     # --resume y además quita todos los vetos
```

Image Updater siempre busca el tag más alto. Por eso el script **veta** la versión mala (`ignoreTags`) y
**fija** la elegida en el `ImageUpdater`; si no, en 2 minutos volvería a desplegar otra.
Cuando publiques la corrección, ejecuta `--resume`.

## Alertas incluidas (`deploy/prometheusrule.yaml`)

`BackendDown`, `BackendHighErrorRate` (>5% 5xx), `BackendHighLatencyP95` (>500 ms), `LabPodCrashLooping`,
`FrontendUnavailable`, `RedisDown`, `ArgoAppDegraded`, `ArgoAppOutOfSync`,
`ArgoSyncFailed` (sync fallido, p. ej. humo PostSync en el cluster).
Para recibirlas en Telegram/Discord/email, configura `alertmanager.config` en `platform/values/kube-prometheus-stack.yaml`.

## Experimentos sugeridos

- Recarga la app varias veces: el pie muestra qué pod del backend respondió.
- `kubectl -n lab scale deploy/lab-cicd-backend --replicas=4`: Argo CD (selfHeal) lo devuelve a 2.
- Borra un pod del backend durante la demo: la app sigue funcionando y no se pierden tareas.
- Rompe una prueba unitaria y haz push: CI falla y nada se despliega.
- Haz que `/healthz` falle tras arrancar: el humo de CI lo para.
- Devuelve 500 en `/api/items` (pasando CI con un flag): mira saltar `BackendHighErrorRate` y haz rollback.
- Siguiente paso: **Argo Rollouts** con análisis de Prometheus para hacer canary con rollback automático.
