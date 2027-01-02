-- Index for A1: the 20 oldest releases with a given status.
-- Kept out of schema.sql, because A1 is measured before and after it exists.
--
-- The equality column comes first and the sort column second. All rows with one status then lie
-- together in submitted_at order, so PostgreSQL reads 20 and stops, without sorting.
-- Same columns as the MongoDB index { status: 1, submittedAt: 1 }.
CREATE INDEX releases_queue ON releases (status, submitted_at);
