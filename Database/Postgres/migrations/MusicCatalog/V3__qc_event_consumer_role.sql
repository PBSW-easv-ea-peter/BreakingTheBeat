-- #20: Own role for the consumer of QC's return events in Gateway (least privilege).
-- It runs without an HTTP request, so it has no user. It may only read releases and change
-- their status. See ROLES.md.

-- Roles are cluster-wide. Only create it if it does not exist yet.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app_qc_event_consumer') THEN
        CREATE ROLE app_qc_event_consumer NOLOGIN;
    END IF;
END
$$;

-- Like the other group roles: Gateway may SET ROLE to it, but does not inherit its rights.
GRANT app_qc_event_consumer TO app_gateway WITH INHERIT FALSE, SET TRUE;

GRANT SELECT ON "Release" TO app_qc_event_consumer;
GRANT UPDATE ("Status") ON "Release" TO app_qc_event_consumer;
