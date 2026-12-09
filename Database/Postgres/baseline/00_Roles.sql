-- Baseline: roller (cluster-niveau, køres mod postgres-databasen)
-- Udledt af koden, da de oprindelige rolle-skemaer ikke er fundet:
--   apps/gateway_service/src/Gateway/Infrastructure/Auth/PostgresRoleService.cs vælger rollen ud fra brugerens JWT-rolle,
--   og PostgresRoleInterceptor kører SET ROLE på hver forbindelse.
-- Rettighederne pr. database ligger i bunden af hver baseline-fil.

BEGIN;

-- Gruppe-roller. Kan ikke logge ind, men bærer rettighederne.
CREATE ROLE app_anon NOLOGIN;                -- ikke logget ind (login-flowet)
CREATE ROLE app_admin NOLOGIN;               -- Identity-rollen "Admin"
CREATE ROLE app_content_creator NOLOGIN;     -- Identity-rollen "Content creator"
CREATE ROLE app_quality_controller NOLOGIN;  -- Identity-rollen "Quality controller"
CREATE ROLE app_background_worker NOLOGIN;   -- OutboxWorker og kald med X-Worker-Key

-- Gateway logger ind som app_gateway. Den arver INGEN rettigheder (INHERIT FALSE)
-- og skal derfor altid skifte rolle med SET ROLE. Glemmer interceptoren det, fejler forespørgslen.
CREATE ROLE app_gateway LOGIN;
GRANT app_anon, app_admin, app_content_creator, app_quality_controller, app_background_worker
    TO app_gateway WITH INHERIT FALSE, SET TRUE;

-- OutboxWorker forbinder direkte til MusicCatalog uden interceptor og arver derfor rettighederne.
CREATE ROLE app_outbox_worker LOGIN;
GRANT app_background_worker TO app_outbox_worker WITH INHERIT TRUE;

-- Passwords sættes af init/00_init.sh ud fra APP_DB_PASSWORD, så de ikke ligger i repoet.

COMMIT;
