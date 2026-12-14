# API gateway: manual tests

Run on 2026-12-14 against `apps/compose.dev.yaml` (Postgres from `Database/Postgres/compose.yaml`, seed data loaded). Login as `qc@btb.test` (role Quality controller) through the gateway.

## Traffic under test

```mermaid
flowchart LR
    Client[Client / curl<br/>host] -->|":8080 (only published port)"| GW[api-gateway<br/>Ocelot + JWT]
    GW -->|"/api/auth/login, /api/{everything}"| Mono[gateway<br/>monolith :8080]
    GW -->|"/api/qc/{everything}"| QS[quality<br/>:8081]
    OW[outbox-worker] -->|publish| RMQ[(RabbitMQ)]
    RMQ -->|consume| QS
```

North–south traffic (client → services) goes through the gateway. East–west traffic (worker → QualityService) goes through RabbitMQ and never touches the gateway.

## Tests

| # | Test | How | Expected | Result |
|---|---|---|---|---|
| 1 | Frontend only knows the gateway | `grep -rn "localhost:8080"` (and `8081`) in `apps/frontend_service` | Only the `API_BASE_URL` fallbacks | ✅ Passed |
| 2 | No token | `GET /api/genre` and `GET /api/qc/releases` via `:8080` without `Authorization` | 401 from the gateway. Nothing in the `gateway`/`quality` logs | ✅ Passed |
| 3 | Invalid token | The same calls with a tampered signature, wrong issuer, expired token and wrong signing key | 401 from the gateway. Nothing in the downstream logs | ✅ Passed |
| 4 | Services not reachable from the host | `curl localhost:8081`, `docker port`, and a curl to the container IPs | No published ports. Connection refused | ⚠️ Partly passed: see below |
| 5 | East–west bypasses the gateway | Read the QC queue after startup and compare it with the gateway log | 3 seeded releases in the queue. Only our own requests in the gateway log | ✅ Passed |

### 1. Frontend only knows the gateway: passed

**Steps:** `grep -rn "localhost:8080" apps/frontend_service --include=*.razor --include=*.cs`, plus the same with `localhost:8081`.

**Result:**
```
apps/frontend_service/src/Frontend.Debug/Program.cs:11:  ?? "http://localhost:8080/";
apps/frontend_service/src/Frontend.Wasm/Program.cs:13:   ?? "http://localhost:8080/";
```
- Only the two `API_BASE_URL` fallbacks. Every page uses relative paths on `Http.BaseAddress`.
- No hits for `localhost:8081`: the hardcoded QualityService URLs are gone.

### 2. No token: passed

**Control first:** with a valid token, both calls return **200**, and both downstream services log the request (`gateway`: `HTTP GET /api/genre responded 200`, `quality`: `HTTP GET /api/qc/releases responded 200`). So the services do log every request they get.

**Steps:** the same two calls without an `Authorization` header.

**Result:** both **401 Unauthorized**. Gateway log:
```
[20:36:51 WRN] Client has NOT been authenticated for path '/api/genre' and pipeline error set.
               UnauthenticatedError: Request for authenticated route '/api/genre' was unauthenticated!
[20:36:51 INF] HTTP GET /api/genre responded 401 in 10.3552 ms
[20:36:51 WRN] Client has NOT been authenticated for path '/api/qc/releases' ...
[20:36:51 INF] HTTP GET /api/qc/releases responded 401 in 0.8056 ms
```
- The `gateway` and `quality` logs have **no** lines from that time: Ocelot stopped the requests before routing.

### 3. Invalid token: passed

**Steps:** a script (HS256, `JWT_KEY` from `apps/.env`) builds variants of the real login token's payload. As a control, it also re-signs the unchanged payload with the right key, so a 401 can only come from the changed claim, not from a signing bug.

**Result:**

| Token | `/api/genre` | `/api/qc/releases` |
|---|---|---|
| Control (re-signed, unchanged) | 200 | 200 |
| Signature changed by one bit | 401 | 401 |
| Right key, `iss` = `SomeoneElse` | 401 | 401 |
| Right key, `exp` 1 hour ago | 401 | 401 |
| Signed with another key | 401 | 401 |

- The gateway logged `UnauthenticatedError` for all 8 rejected calls.
- Since the test started, `gateway` and `quality` each logged exactly **one** request: the control (200). None of the bad tokens reached a service.

### 4. Services not reachable from the host: partly passed

**Steps:**
```
curl -m 5 localhost:8081/api/qc/releases          # exit 7, connection refused
docker port breakingthebeat-gateway-1             # (empty)
docker port breakingthebeat-quality-1             # (empty)
docker compose -f apps/compose.dev.yaml ps        # gateway: 8080/tcp, quality: 8081/tcp (not published)
```
Only `api-gateway` (8080), `frontend-wasm` (8000) and `rabbitmq` (5672, 15672) publish ports.

**But:** on a Linux host, Docker's bridge network is routed from the host itself, so the container IPs answer:
```
curl http://172.22.0.4:8080/api/genre             # 401 (gateway, the monolith)
curl http://172.22.0.7:8081/api/qc/releases       # 401 (quality)
```
- From **other machines**, the services can't be reached: no published ports. That is the isolation the gateway relies on.
- From the **Docker host itself**, they can. The services then answer with their **own** 401, because they validate the JWT too ("auth both places"). That second check is what protects this path.
- If the host must not reach them either, a separate `internal: true` network between the gateway and the services would close it. Not done: it's outside this test.

### 5. East–west bypasses the gateway: passed

**Steps:** after startup, read the QC queue through the gateway, then compare all requests in the gateway log with the requests made by these tests.

**Result:**
- QC queue: **3** items: *Gold & Gravel* (5700000000006), *Signal* (5700000000008), *Efterår* (5700000000007). These are the 3 seeded `ReadyForQc` releases.
- All 3 `OutboxMessage` rows have `ProcessedOnUtc` 20:36:32. RabbitMQ: `quality-service.music-catalog` 0 messages, 1 consumer. DLQ empty.
- The gateway log has 16 requests, which are exactly the ones these tests sent:

  | Request | Count |
  |---|---|
  | `POST /api/auth/login` 200 | 1 |
  | `GET /api/genre` 200 / 401 | 2 / 5 |
  | `GET /api/qc/releases` 200 / 401 | 3 / 5 |

  There is no `POST /api/qc/releases` or other worker traffic. The releases went worker → RabbitMQ → QualityService.

## Observations

- **Worker starts before RabbitMQ:** the outbox worker started 1 s before RabbitMQ (`outbox-worker` has no `depends_on` in the compose file). The first publish attempts failed with `BrokerUnreachableException`. The rows stayed pending, and all 3 were sent once the broker was up, so the outbox handles this. `depends_on: rabbitmq: condition: service_healthy` would avoid the noise.
- **Rejection reason is not logged:** for an invalid token the gateway logs only `UnauthenticatedError`, not why (signature, issuer or lifetime). Fine for the client, but harder to debug. A `JwtBearerEvents.OnAuthenticationFailed` log would show it.
- **No `X-Correlation-Id` in responses:** Ocelot's `RequestIdKey` forwards the ID downstream, but the response to the client doesn't carry it, not even when the client sends one. The log shows Ocelot's own `RequestId` (e.g. `0HNQQ47PU39H3:00000001`).
