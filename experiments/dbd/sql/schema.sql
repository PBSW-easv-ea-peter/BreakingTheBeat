-- Relational QC model for the DBD experiment (#24).
-- Same logical model as the MongoDB document: a release, the history of each property and
-- the return events. The document's nested arrays become rows in property_entries.

-- One row per release. status and latest_comment are derived values, stored here as in the
-- document, so both models can answer the queue (A1) from an index.
CREATE TABLE releases (
    release_id        uuid        PRIMARY KEY,  -- ReleaseId from MusicCatalog, so a redelivered event hits the same row
    submitted_at      timestamptz NOT NULL,
    current_revision  integer     NOT NULL CHECK (current_revision > 0),
    approved_revision integer,
    status            text        NOT NULL
        CHECK (status IN ('AwaitingQc', 'ReadyForRecheck', 'ReturnedForFixes', 'Approved', 'Withdrawn')),
    latest_comment    text,
    latest_comment_at timestamptz,
    withdrawn_at      timestamptz
);

-- One row per property per submission where it had to be reviewed. This is the audit log.
CREATE TABLE property_entries (
    release_id   uuid    NOT NULL REFERENCES releases (release_id),
    property     text    NOT NULL CHECK (property IN ('title', 'version', 'ean')),
    revision     integer NOT NULL CHECK (revision > 0),
    content      text,
    reviewed_at  timestamptz,
    approved     boolean,
    comment      text,
    withdrawn_at timestamptz,

    -- Rule 1. The column order also serves the reads: all history of a release (A6), and the
    -- latest entry of one property by scanning backwards (A1). No extra index is needed.
    PRIMARY KEY (release_id, property, revision),

    -- Rule 2. COALESCE is needed because a CHECK passes when the result is NULL.
    CONSTRAINT rejection_has_comment CHECK (approved IS NOT FALSE OR COALESCE(trim(comment), '') <> ''),

    -- A decision and its time belong together, and a withdrawn entry was never reviewed.
    CONSTRAINT decision_has_time CHECK ((approved IS NULL) = (reviewed_at IS NULL)),
    CONSTRAINT reviewed_or_withdrawn CHECK (reviewed_at IS NULL OR withdrawn_at IS NULL)
);

-- Rule 3. A partial unique index: only pending entries are in it.
CREATE UNIQUE INDEX one_pending_entry ON property_entries (release_id, property)
    WHERE reviewed_at IS NULL AND withdrawn_at IS NULL;

-- Return events waiting to be published. Written in the same transaction as the decision.
CREATE TABLE outbox (
    event_id    uuid        PRIMARY KEY,
    release_id  uuid        NOT NULL REFERENCES releases (release_id),
    type        text        NOT NULL CHECK (type IN ('ReleaseApproved', 'ReleaseReturnedForFixes')),
    revision    integer     NOT NULL,
    occurred_at timestamptz NOT NULL
);
