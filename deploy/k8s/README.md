# Manual Kubernetes deployment (Lab 10, parts 2–3)

Hand-written manifests for `catalog-api` and `gateway`, plus the SQL Server that `catalog-api` needs.
Run every command from the repository root with the `docker-desktop` context
(Docker Desktop → Settings → Kubernetes → Enable Kubernetes).

| File | Object |
|---|---|
| `configmap.yaml` | ConfigMaps `gateway-config` (service addresses `services__<name>__http__0`, JWT issuer/audience) and `catalog-config` |
| `catalog-api-deployment.yaml` / `catalog-api-service.yaml` | Deployment (2 replicas, liveness `/health/live`, readiness `/health/ready`) and ClusterIP Service `catalog-api:80 → 8080` |
| `gateway-deployment.yaml` / `gateway-service.yaml` | Same for the YARP gateway |
| `sqlserver-deployment.yaml` / `sqlserver-service.yaml` | SQL Server 2022 for `CatalogDb` (Service `sqlserver:1433`) |

Secrets are **not** in this folder: they are created with `kubectl create secret`, so the values never reach Git.

## 1. Images

```bash
kubectl config use-context docker-desktop
docker build -t catalog-api:v1 -f Services/Catalog/Catalog.Api/Dockerfile .
docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .
```

Docker Desktop's cluster sees local images, so the Deployments use `imagePullPolicy: IfNotPresent` and no registry.

## 2. Secrets

Keep the values in environment variables of your shell, not in files:

```bash
export SQL_PASSWORD='<strong password: upper, lower, digit, 8+ chars>'
export CATALOG_DB="Server=sqlserver,1433;Database=CatalogDb;User Id=sa;Password=$SQL_PASSWORD;TrustServerCertificate=true"
export JWT_SECRET='<JWT signing key from Lab 09, 32+ characters>'

kubectl create secret generic sqlserver-secrets \
  --from-literal=MSSQL_SA_PASSWORD="$SQL_PASSWORD"
kubectl create secret generic catalog-secrets \
  --from-literal=ConnectionStrings__CatalogDb="$CATALOG_DB"
kubectl create secret generic gateway-secrets \
  --from-literal=Jwt__SecretKey="$JWT_SECRET"
```

Secret data is only Base64-encoded, not encrypted: `kubectl get secret gateway-secrets -o yaml` shows it and
`base64 --decode` reveals it. Production clusters add etcd encryption and an external store (Vault, Key Vault).

## 3. Apply

```bash
kubectl apply -f deploy/k8s/configmap.yaml
kubectl apply -f deploy/k8s/sqlserver-deployment.yaml -f deploy/k8s/sqlserver-service.yaml
kubectl apply -f deploy/k8s/catalog-api-deployment.yaml -f deploy/k8s/catalog-api-service.yaml
kubectl apply -f deploy/k8s/gateway-deployment.yaml -f deploy/k8s/gateway-service.yaml
kubectl get pods,services -w
```

`catalog-api` creates `CatalogDb` and seeds five products on start. Until SQL Server answers, its pods are
`Running` but `0/1 READY`: liveness passes, readiness does not.

## 4. Check the request path

```bash
kubectl port-forward service/gateway 8080:80
curl http://localhost:8080/api/products
kubectl logs deploy/gateway | grep -i catalog
kubectl logs -l app=catalog-api --prefix | grep "Returned"
```

Path: `curl` → port-forward → Service `gateway` → a gateway pod → YARP cluster `http://catalog-api`
(service discovery: `services:catalog-api:http:0` from `gateway-config`) → cluster DNS → Service `catalog-api`
→ one of the two catalog pods (the log line shows which host answered) → SQL Server via Service `sqlserver`.

## 5. Control points

```bash
# Self-healing: the Deployment replaces a deleted pod at once
kubectl delete pod -l app=catalog-api --wait=false && kubectl get pods -l app=catalog-api -w

# Readiness vs liveness: stop the database
kubectl scale deploy/sqlserver --replicas=0
kubectl get pods -l app=catalog-api -w          # Running, 0/1 READY, RESTARTS unchanged
kubectl describe pod -l app=catalog-api | grep -A3 Readiness
kubectl get endpoints catalog-api               # no addresses -> no traffic
kubectl scale deploy/sqlserver --replicas=1     # pods return to 1/1 READY

# ConfigMap changes reach the container only after a restart
kubectl edit configmap gateway-config
kubectl rollout restart deploy/gateway

# Secret is Base64 only
kubectl get secret gateway-secrets -o jsonpath='{.data.Jwt__SecretKey}' | base64 --decode
```

## 6. Clean up

```bash
kubectl delete -f deploy/k8s/
kubectl delete secret sqlserver-secrets catalog-secrets gateway-secrets
```

## Hand-written vs aspirate-generated

Compare with `Platform.AppHost/aspirate-output/`:

| | aspirate (`aspirate-output/`) | Manual (`deploy/k8s/`) |
|---|---|---|
| Layout | Kustomize: one folder per resource, `configMapGenerator` / `secretGenerator` | Plain YAML, `kubectl apply -f` |
| Replicas | 1, `strategy: Recreate`, `minReadySeconds: 60` | 2, rolling update |
| Probes | none | liveness `/health/live`, readiness `/health/ready` |
| Ports | Service `8080` (+ an unused `8443` https port) | Service `80 → 8080` |
| Config | `<name>-env` ConfigMap with every Aspire variable (`services__…__http__0=http://catalog-api:8080`, `OTEL_*`, `ASPNETCORE_URLS`) | Only what the service reads |
| Secrets | Encrypted in `aspirate-state.json`, written to `.<name>.secrets` only during `aspirate apply` | `kubectl create secret` by hand |
| Infrastructure | SQL Server, MongoDB, Redis, RabbitMQ as Deployments without volumes | Only SQL Server |
| Images | `dotnet publish /t:PublishContainer`, no Dockerfile | Multi-stage Dockerfiles |
| Resources | no requests/limits | requests/limits set |

aspirate is fast and keeps the cluster in sync with the AppHost model; the manual manifests give full control
(probes, replicas, ports, resources), which aspirate's templates do not express.
