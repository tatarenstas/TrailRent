# TrailRent — Lab 09: authentication and authorization

TrailRent is a hiking-equipment rental platform. This lab protects its microservices in three ways, from simplest to most complex.
The API Gateway (`Platform.ApiGateway`, YARP) stays the only public entry point.

| Part | Component | What it does |
|---|---|---|
| 1. ASP.NET Identity + JWT | `Services/Auth/Auth.Api` | Own users in `IdentityDb`. Access JWT (15 min) in the response body; refresh token (7 days, rotated, revocable) in an HttpOnly cookie. Email verification, password reset and change. `User` / `Admin` roles. |
| 2. Duende IdentityServer | `Platform.IdentityServer` | OAuth 2.0 / OIDC on `http://localhost:5000` with its own `IdentityServerDb`. Clients: `postman` (Authorization Code + PKCE), `swagger` (public client, PKCE, no secret), `aggregator_service` (Client Credentials). |
| 3. Keycloak + Pulumi | `Platform.AppHost` + `infra/keycloak` | Keycloak from Aspire on `:8080`. `pulumi up` creates realm `DevRealmDrivers` with resource servers, scopes, roles, permission policies, clients and test users. |

Business services: `Orders.Api` (orders-api, `:5001`), `Catalog.Api` (products-api, `:5002`) and the `Payments.Api` stub (payments-api, `:5003`).
Each one validates tokens from all three providers **locally**, with no call to the provider per request. It picks the handler by the token's `iss`
(`TokenIssuerSelector`) and checks the endpoint's permission with `[RequirePermission("orders:update")]`.

## Authorization model

`Platform.ServiceDefaults/Security` holds the shared model:

- `Permissions`: the scopes of each resource server (table 6) and the role matrix (table 7);
- `PermissionRequirement`, `PermissionAuthorizationHandler`, `RequirePermissionAttribute`: one policy per permission, registered in each service's `Program.cs`.

The handler reads the permissions granted by the token:

| Issuer | Source in the token |
|---|---|
| Keycloak | `authorization.permissions[].scopes` (RPT), `permissions.<rs>` (Pulumi protocol mapper), `resource_access.<rs>.roles` |
| IdentityServer | `scope` (`orders.read`, `orders.write`, …). For a user token the result is intersected with the user's `role`. A Client Credentials token has no `sub`, so only its scopes count. |
| Auth Service | `role` (`Admin` / `User`), mapped through the same matrix |

A missing permission gives **403**, never 500. `manager` can call `PUT /orders/{id}` but gets 403 on `DELETE /orders/{id}`, and only `admin` reaches payments.
The full matrix with actual response codes is in [docs/lab-09/verification.md](docs/lab-09/verification.md).

## Run

Requirements: .NET 8 SDK, Docker Desktop and the [Pulumi CLI](https://www.pulumi.com/docs/install/).
The AppHost uses the `Aspire.AppHost.Sdk` NuGet SDK, so no `aspire` workload is needed.

```bash
dotnet run --project Platform.AppHost
```

Development parameters are in `Platform.AppHost/appsettings.Development.json`: the JWT secret, the seed password, the aggregator secret and the Keycloak admin.
Change them, or move them to user secrets, before running anywhere other than a local machine.

Provision Keycloak once its admin console opens on <http://localhost:8080>:

```bash
cd infra/keycloak
pulumi stack init dev
pulumi config set --secret adminPassword admin123
pulumi config set --secret testUserPassword 'Temp#Pass2026'
pulumi preview
pulumi up
pulumi stack output --show-secrets
```

Remove it after the demo with `pulumi destroy`.

Test users:

- Keycloak: `alice` (admin), `john.manager` (manager), `bob` (user), `gina.guest` (guest). Each has a temporary password that must be changed on first login.
- IdentityServer: `alice`, `john.manager`, `bob`, `guest`, all with the AppHost `seed-password`.
- Auth Service: `admin@trailrent.local`, also with `seed-password`.

## Postman

`postman/TrailRent.Lab09.postman_collection.json` has three folders:

1. register → verify email → login → refresh → revoke/logout → forgot/reset/change password → `/users` endpoints;
2. Authorization Code + PKCE, Client Credentials (decoded and checked: no `sub`), and the aggregator call;
3. Keycloak: Client Credentials, RPT through `uma-ticket`, and the permission matrix per role.

The mock email service stores letters for `GET /auth/dev/mailbox/{email}` (Development only), so the collection can read the verification and reset tokens.

## Project layout

```text
Platform.slnx
Platform.AppHost/          AppHost.cs: SQL Server ×2 (IdentityDb, IdentityServerDb), Keycloak, all projects
Platform.ServiceDefaults/  OpenTelemetry, health, service discovery, Security/ (permissions, handler, issuer selector)
Platform.ApiGateway/       YARP routes /auth /users /orders /products /payments /aggregate, JWT check, X-User-Id, Dockerfile
Platform.Aggregator/       Client Credentials token (Duende.AccessTokenManagement) → Orders + Products summaries
Platform.IdentityServer/   Duende IdentityServer, Config.cs (resources/scopes/clients), Quickstart UI, Migrations/ (3 contexts)
Services/Auth/Auth.Api/    ASP.NET Identity + JWT, RefreshTokens, Migrations/
Services/Orders/Orders.Api/        orders-api
Services/Catalog/Catalog.Api/      products-api
Services/Payments/Payments.Api/    payments-api (stub)
infra/keycloak/            Pulumi: Pulumi.yaml, KeycloakStack.cs, PermissionMatrix.cs, ClientFactory.cs, ClientExtensions.cs
postman/                   Postman collection
docs/lab-09/               verification matrix, decoded JWT shapes
```
