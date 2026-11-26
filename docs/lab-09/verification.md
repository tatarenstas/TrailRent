# Lab 09 — verification

## Permission matrix (tables 3.3.1–3.3.3): actual response codes

The table was produced by running real requests through the full ASP.NET Core pipeline of
`Orders.Api`, `Catalog.Api` and `Payments.Api` (policy scheme → Keycloak JWT bearer → `[RequirePermission]` →
`PermissionAuthorizationHandler`). The tokens had the Keycloak RPT shape (`iss = …/realms/DevRealmDrivers`,
`aud = <resource server>`, `authorization.permissions` per role from table 7). They were signed with a test key
instead of fetching keys from a running Keycloak. The same matrix passed with tokens carrying the `permissions`
mapper claim. Roles ran in order admin → manager → user → guest against the same in-memory data.

| Endpoint | Permission | admin | manager | user | guest |
|---|---|---|---|---|---|
| GET /orders | orders:read | 200 | 200 | 200 | 403 |
| POST /orders | orders:create | 201 | 403 | 201 | 403 |
| PUT /orders/{id} | orders:update | 200 | **200** | 403 | 403 |
| DELETE /orders/{id} | orders:delete | 204 | **403** | 403 | 403 |
| POST /orders/{id}/approve | orders:approve | 200 | 409¹ | 403 | 403 |
| GET /products | products:read | 200 | 200 | 200 | 200 |
| POST /products | products:create | 201 | 403 | 403 | 403 |
| PUT /products/{id} | products:update | 200 | 200 | 403 | 403 |
| DELETE /products/{id} | products:delete | 204 | 403 | 403 | 403 |
| POST /products/{id}/publish | products:publish | 200 | 200 | 403 | 403 |
| GET /payments | payments:read | 200 | 403 | **403** | 403 |
| POST /payments/process | payments:process | 200 | 403 | **403** | 403 |
| POST /payments/refund | payments:refund | 200 | 403 | **403** | 403 |

¹ The permission check passed. The order had already been approved by admin earlier in the same run, so the business rule answered 409 Conflict.

Additional checks in the same run:

- no token, or a token for another audience → **401**; a malformed token → **401** (not 500);
- an Auth Service `User` token sees only their own orders, gets 403 on `DELETE /orders/{id}`, and a token signed with a wrong secret gets 401;
- an IdentityServer Client Credentials token (no `sub`, scope `orders.read`) → 200 on `GET /orders/summary`, 403 on `DELETE /orders/{id}`;
- an IdentityServer user token with role `user` and scope `orders.write` → 403 on `DELETE` (scopes limit the client, roles limit the user); a `manager` token gets 200 on `PUT` and 403 on `DELETE`;
- an IdentityServer token with `typ: JWT` instead of `at+jwt` → 401.

Re-run against the live stack with the Postman collection `postman/TrailRent.Lab09.postman_collection.json`
(folder *3. Keycloak + Pulumi → Matrix*, log in once per role folder).

## Decoded JWTs (shapes)

**Auth Service (Part 1)**: `POST /auth/login`, HS256, 15 min:

```json
{
  "sub": "8b0c…",
  "unique_name": "tester1",
  "email": "tester1@trailrent.local",
  "jti": "…",
  "role": "User",
  "iss": "trailrent-auth",
  "aud": "trailrent-api",
  "exp": 1796000000
}
```

The refresh token is not a JWT. It is 64 random bytes in the `trailrent_refresh` cookie (HttpOnly, SameSite=Strict, Path=/auth).
Only its SHA-256 hash is stored in the `RefreshTokens` table, which has the columns created, expires, revoked and replaced-by.

**IdentityServer Client Credentials (Part 2)**: `aggregator_service`. There is **no `sub`**, so the token carries no user context:

```json
{
  "iss": "http://localhost:5000",
  "aud": ["orders_api", "products_api"],
  "client_id": "aggregator_service",
  "scope": ["orders.read", "products.read"],
  "typ": "at+jwt"
}
```

**Keycloak manager (Part 3)**: an RPT for `orders-api` (grant `urn:ietf:params:oauth:grant-type:uma-ticket`):

```json
{
  "iss": "http://localhost:8080/realms/DevRealmDrivers",
  "aud": "orders-api",
  "preferred_username": "john.manager",
  "realm_access": { "roles": ["manager", "default-roles-devrealmdrivers"] },
  "authorization": {
    "permissions": [
      { "rsname": "orders", "scopes": ["orders:read", "orders:update", "orders:approve"] }
    ]
  }
}
```

A regular access token from the `orders.postman` client also carries the mapper claim
`"permissions": { "orders-api": ["orders:read", "orders:update", "orders:approve"], "products-api": ["products:read", "products:update", "products:publish"] }`.

Replace these shapes with real tokens from your run, decoded on jwt.io, before submitting the report.
