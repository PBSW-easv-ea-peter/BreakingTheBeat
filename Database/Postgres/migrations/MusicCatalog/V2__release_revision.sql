-- #20: Revision counts the submissions of a release to QC. It goes up by one in the same
-- transaction as the submission, and QC's decisions refer to it (docs/Event_kontrakt.md, ADR 0003).
ALTER TABLE "Release" ADD COLUMN "Revision" integer NOT NULL DEFAULT 0;
