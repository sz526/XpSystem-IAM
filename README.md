# XpSystem — Containerized XP API with Keycloak IAM

A small XP/leveling Web API: ASP.NET Core on .NET 10, PostgreSQL, exposed through
a Traefik ingress, with Keycloak as the identity provider (OAuth 2.0 /
OpenID Connect). Players can only see and modify their own data; administrators
can list all players.

## Architecture

| Project / service | Responsibility |
|---|---|
| `XpSystem` (Core) | `PlayerModel`, `IPlayerRepository`, `FakePlayerRepository`, `PlayerService`, `ICurrentUser`. Knows nothing about JWT, EF Core or PostgreSQL. |
| `XpSystem.Api` | Controllers, DTOs, `XpSystemDbContext`, `EfPlayerRepository`, `HttpCurrentUser`, Scalar UI, JwtBearer setup. |
| `XpSystem.Tests` | Unit tests (fake repository) and contract tests (`WebApplicationFactory`). |
| `keycloak` | Keycloak 26 in dev mode, realm `xpsystem` imported from `keycloak/realm-export.json`. |
| `traefik` | Ingress. Routes `api.localhost` to the API and `keycloak.localhost` to Keycloak. |
| `postgres` | Database `xpdb`, volume `pgdata`. |

## Start the stack

```powershell
docker compose up -d --build

```
Give Keycloak ~60 seconds on the first start: it creates the realm from
`keycloak/realm-export.json` (log line `Realm 'xpsystem' imported`). The API
applies EF Core migrations itself at startup.



| Entry | URL |
| --- | --- |
| API health | [http://api.localhost/health](http://api.localhost/health) |
| Scalar UI | [http://api.localhost/scalar/v1](http://api.localhost/scalar/v1) |
| Keycloak admin console | [http://keycloak.localhost/admin/](http://keycloak.localhost/admin/) (`admin` / `admin`) |
| pgAdmin | [http://pgadmin.localhost](http://pgadmin.localhost) (`admin@admin.com` / `admin`) |
| Traefik dashboard | [http://localhost:8081/dashboard/](http://localhost:8081/dashboard/) |

Direct host ports kept for debugging: API `8080`, Keycloak `8082`,
pgAdmin `5051`, PostgreSQL `5433`.

## How to log in

1. Open [http://api.localhost/scalar/v1](http://api.localhost/scalar/v1)
2. Click **Authorize** in the right-hand panel.
3. Keep **Client Secret** empty — `xp-api` is a public client and uses
Authorization Code with PKCE (S256).
4. Click **Authorize**: you are redirected to Keycloak, sign in with one of the
test users below, and the access token is handed back to Scalar automatically.
5. Execute any endpoint. A valid token starts with `eyJ`.

`xp-api` requests the scopes `openid profile`. The access token carries:
`sub` (the Keycloak user id, used as `UserId` in the database), `preferred_username`
and `roles` (realm roles, mapped to a flat claim by the `xp-api-dedicated` client scope).

## How to switch user

Keycloak keeps a browser SSO session, so simply clicking *Authorize* again would
log you back in as the same user. Either:

- Open [http://keycloak.localhost/realms/xpsystem/protocol/openid-connect/logout](http://keycloak.localhost/realms/xpsystem/protocol/openid-connect/logout)
and **click the confirmation button** on the page, then log in again, or
- use an incognito / private window for the second user.

After switching, verify in the token payload (or at [https://jwt.io](https://jwt.io)) that `sub`
and `roles` actually changed.

## Test users



| User | Password | Realm roles | Can do |
| --- | --- | --- | --- |
| `alice` | `Passw0rd!` | `user`, `admin` | everything `bob` can, plus `GET /api/admin/players` |
| `bob` | `Passw0rd!` | `user` | own players only |

Self-registration is enabled (Realm settings → Login → User registration). A newly
registered user automatically receives the `user` role, because `user` is assigned
as a default role through the composite role `default-roles-xpsystem`.

## Authorization rules



| Endpoint | Requires | Notes |
| --- | --- | --- |
| `GET /api/players` | authenticated | returns only the caller's players |
| `POST /api/players` | authenticated | `UserId` is taken from the token `sub` |
| `GET /api/players/{id}` | authenticated | 404 if the player belongs to someone else |
| `POST /api/players/{id}/xp` | authenticated | 404 if not the caller's player |
| `DELETE /api/players/{id}` | authenticated | 404 if not the caller's player |
| `GET /api/admin/players` | role `admin` | all players across users |

Status codes are deliberate: **401** = no/invalid token, **403** = valid token but
insufficient role, **404** = valid token but the resource is not yours (never leak
the existence of another user's data).

## Tests

```
dotnet test
```

- `PlayerTest.cs` — unit tests for `PlayerService` against `FakePlayerRepository`
(id/level/xp initialisation, level-up, per-user filtering, negative XP).
- `ContractTests.cs` — end-to-end tests through `WebApplicationFactory<Program>`:
they exercise routing, authentication, authorization, controllers, service and
repository. The `Testing` environment replaces PostgreSQL with an in-memory
database and swaps JwtBearer for a stub handler that reads the identity from
the `X-Test-UserId` / `X-Test-Roles` request headers, so no running Keycloak is
required.

## Configuration notes

- The realm is defined in `keycloak/realm-export.json` (partial export plus the
users, which a partial export does not include). `docker compose down -v`
followed by `up` re-imports it, so console changes must be exported back into
that file to survive.
- The API container cannot resolve `*.localhost` (the resolver maps it to
loopback), so instead of a lazy `MetadataAddress` fetch the signing keys are
loaded once at startup from the internal service URL
(`Keycloak__JwksAddress`); issuer, audience and lifetime are still validated
against `Keycloak__Issuer` / `Keycloak__Audience`.
- `Keycloak__Issuer` must be the public URL (`http://keycloak.localhost/realms/xpsystem`)
because that is the `iss` value inside tokens issued through the browser.





The container cannot resolve `*.localhost` (the resolver maps it to loopback), so instead of a lazy `MetadataAddress` fetch we load the JWKS once at startup from the internal service URL and validate issuer/audience ourselves.