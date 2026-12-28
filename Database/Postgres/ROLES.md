# Database roles

Defined in `baseline/00_Roles.sql`; the grants are at the bottom of each `baseline/NN_<Database>.sql`.

## How it works

The apps never connect as `postgres`. There are two **login roles** (they can connect) and six **group roles** (they hold the rights):

- **Gateway** connects as `app_gateway`, which has *no rights of its own* (`INHERIT FALSE`). On every connection, `PostgresRoleInterceptor` runs `SET ROLE` to the role picked by `PostgresRoleService` from the JWT. If the switch is skipped, the query fails, so the database is a second line of defence behind `[Authorize]`.
- **OutboxWorker** connects as `app_outbox_worker` and inherits `app_background_worker` directly (no interceptor).

## Roles

| Role | Type | Who / when | Access |
|---|---|---|---|
| `app_gateway` | LOGIN | The Gateway's connection | Nothing directly; may only `SET ROLE` to the six group roles |
| `app_outbox_worker` | LOGIN | The OutboxWorker's connection | Inherits `app_background_worker` |
| `app_anon` | group | Gateway requests without a token (the login flow) | **UserManagement:** read all tables, update `AspNetUsers` (failed-login counter, password re-hash) |
| `app_admin` | group | Users with the Identity role **Admin** | **MusicCatalog, PodcastCatalog, UserManagement:** full read/write. **MusicQualityControl:** read the QC queue only |
| `app_content_creator` | group | Users with the role **Content creator** (artists/labels) | **MusicCatalog, PodcastCatalog:** full read/write |
| `app_quality_controller` | group | Users with the role **Quality controller** | **MusicCatalog, PodcastCatalog:** read. **PodcastCatalog:** insert into `Contributor`. **MusicQualityControl:** read the QC queue |
| `app_background_worker` | group | OutboxWorker (via `app_outbox_worker`) and QualityService's RabbitMQ consumer | **MusicCatalog:** read/update `OutboxMessage`. **MusicQualityControl:** read, insert and delete in `ReleaseQcQueueItem` |
| `app_qc_event_consumer` | group | Gateway's consumer of QC's return events (#20). Set explicitly with `DatabaseRoleOverride`, since it runs without an HTTP request. Created in `migrations/MusicCatalog/V3__qc_event_consumer_role.sql` | **MusicCatalog:** read `Release`, update only its `Status` column |

## Access matrix

R = SELECT, W = INSERT/UPDATE/DELETE, — = no access

| Role | MusicCatalog | PodcastCatalog | UserManagement | MusicQualityControl |
|---|---|---|---|---|
| `app_anon` | — | — | R, update `AspNetUsers` | — |
| `app_admin` | R W | R W | R W | R |
| `app_content_creator` | R W | R W | — | — |
| `app_quality_controller` | R | R, insert `Contributor` | — | R |
| `app_background_worker` | R + update `OutboxMessage` only | — | — | R, insert, delete |
| `app_qc_event_consumer` | R `Release`, update `Release.Status` | — | — | — |

The Gateway picks the role in this order: no valid token (or no HTTP request) → `app_anon`, then Admin → Content creator → Quality controller. A user with several roles gets the first match. Request headers never select the role. QualityService gives `app_background_worker` to work without an HTTP request (its RabbitMQ consumer).
