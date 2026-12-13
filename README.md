# lab-cicd-backend

API **.NET 10** (minimal API) del laboratorio CI/CD, más la **plataforma** completa en `platform/`:
k3s + Argo CD + Image Updater + Prometheus/Alertmanager/Grafana + Loki/Alloy.

Frontend: [lab-cicd-frontend](https://github.com/jgmr2/lab-cicd-frontend).

## Arquitectura

```
 GitHub (push a main)
   └─ GitHub Actions: unit → integración → docker build → humo → push a GHCR (1.0.<run>)
                                                                   │
 k3s ─────────────────────────────────────────────────────────────┼───────────────
   argocd       Image Updater ── consulta GHCR cada 2 min ────────┘
                     │ actualiza el tag en la Application
                Argo CD ── sincroniza deploy/ ── Job de humo PostSync
   lab          frontend (nginx)  ←  Traefik  →  backend (/api)
   monitoring   Prometheus ← /metrics, ServiceMonitor, PrometheusRule → Alertmanager
                Alloy → Loki (logs JSON)          Grafana (métricas + logs + alertas)
```

## Pruebas

| Tipo | Qué cubre | Comando |
|---|---|---|
| Unitarias | `ItemStore`: validación, ids, toggle, orden | `dotnet test tests/Api.UnitTests` |
| Integración | API completa en memoria con `WebApplicationFactory`: rutas, códigos HTTP, health, métricas | `dotnet test tests/Api.IntegrationTests` |
| Humo | Imagen real: `/healthz`, versión, crear/leer/borrar, `/metrics` | `sh deploy/smoke.sh http://localhost:8080` |

## Montar el laboratorio

> Requisitos: Linux con ~4 GB de disco libre y ~4 GB de RAM para la plataforma.

```bash
sudo bash platform/01-install-k3s.sh $USER   # k3s (necesita sudo)
bash platform/02-install-helm.sh             # helm en ~/.local/bin
bash platform/03-bootstrap.sh                # monitoreo + Argo CD + apps
```

| Servicio | URL | Credenciales |
|---|---|---|
| App | http://localhost | — |
| Argo CD | http://argocd.localhost | `admin` / `kubectl -n argocd get secret argocd-initial-admin-secret -o jsonpath='{.data.password}' \| base64 -d` |
| Grafana | http://grafana.localhost | `admin` / `lab-admin` |
| Prometheus | http://prometheus.localhost | — |
| Alertmanager | http://alertmanager.localhost | — |

En Grafana: dashboard **Lab CI/CD**, logs en *Explore → Loki* (`{namespace="lab"}`), alertas en *Alerting*.

## Despliegue automático

1. Haces push a `main`.
2. Si pasan las tres capas de pruebas, CI publica `ghcr.io/jgmr2/lab-cicd-backend:1.0.<run>`.
3. Image Updater ve el tag semver más alto y actualiza la Application.
4. Argo CD hace un rolling update (`maxUnavailable: 0`) y ejecuta el Job de humo `PostSync`.

Los cambios en `deploy/` (manifiestos) no lanzan CI: Argo CD los aplica directamente desde Git.

## Rollback

```bash
bash platform/rollback.sh backend --history   # versiones desplegadas
bash platform/rollback.sh backend             # vuelve a la anterior y veta la actual
bash platform/rollback.sh frontend 1.0.4      # a una versión concreta
bash platform/rollback.sh backend --unban     # quita vetos: vuelve a seguir la última
```

El script veta la versión mala en el `ImageUpdater` (si no, Image Updater la volvería a poner) y fija la buena en la Application.
También puedes hacer rollback desde la UI de Argo CD (*History and rollback*), pero recuerda vetar la versión.

## Alertas incluidas (`deploy/prometheusrule.yaml`)

`BackendDown`, `BackendHighErrorRate` (>5% 5xx), `BackendHighLatencyP95` (>500 ms), `LabPodCrashLooping`,
`FrontendUnavailable`, `ArgoAppDegraded`, `ArgoSyncFailed` (p. ej. humo fallido en el cluster).
Para recibirlas en Telegram/Discord/email, configura `alertmanager.config` en `platform/values/kube-prometheus-stack.yaml`.

## Experimentos sugeridos

- Rompe una prueba unitaria y haz push: CI falla y nada se despliega.
- Haz que `/healthz` falle tras arrancar: el humo de CI lo para.
- Devuelve 500 en `/api/items` (pasando CI con un flag): mira saltar `BackendHighErrorRate` y haz rollback.
- Siguiente paso: **Argo Rollouts** con análisis de Prometheus para hacer canary con rollback automático.
