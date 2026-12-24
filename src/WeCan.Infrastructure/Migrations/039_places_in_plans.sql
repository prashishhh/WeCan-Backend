-- Activities and events at a place (step D13, second part; Discovery requirements sections 7, 8, 10 and 15).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The place that a host chose from the list. The text beside it stays what people read when the place leaves the list.
ALTER TABLE wecan.activities ADD COLUMN place_id uuid REFERENCES wecan.places ON DELETE SET NULL;
ALTER TABLE wecan.events ADD COLUMN place_id uuid REFERENCES wecan.places ON DELETE SET NULL;
CREATE INDEX activities_place_idx ON wecan.activities(place_id, starts_at, id) WHERE place_id IS NOT NULL;
CREATE INDEX events_place_idx ON wecan.events(place_id, starts_at, id) WHERE place_id IS NOT NULL;

-- A listed place for a plan that is being saved: its area, and the text that names it. It stays as it is until the plan
-- is saved, so a place that staff hide at the same moment is either refused here, or its host is told below.
CREATE FUNCTION wecan.plan_place(place uuid)
RETURNS TABLE (area_code text, label text)
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT p.area_code, CASE WHEN length(concat_ws(', ', p.name, p.address)) <= 200
                             THEN concat_ws(', ', p.name, p.address) ELSE p.name END
    FROM wecan.places p WHERE p.id = place AND p.state = 2 FOR SHARE
$$;
REVOKE ALL ON FUNCTION wecan.plan_place(uuid) FROM PUBLIC;

-- The place itself while it is listed, or null, so a plan never leads to a page that is gone.
CREATE FUNCTION wecan.shown_place(place uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT id FROM wecan.places WHERE id = place AND state = 2
$$;
REVOKE ALL ON FUNCTION wecan.shown_place(uuid) FROM PUBLIC;

-- kind 39: staff took the place of the recipient's coming activity off the list, 40: the same for an event. The subject
-- is the activity or the event.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 40);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 40);

-- A trigger tells the hosts, so no way of hiding a place can forget them. Their plans stay as they are.
CREATE FUNCTION wecan.tell_hosts_of_hidden_place()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, created_at)
    SELECT 39, host_id, id, NEW.updated_at FROM wecan.activities
    WHERE place_id = NEW.id AND state = 2 AND starts_at > NEW.updated_at
    UNION ALL
    SELECT 40, organizer_id, id, NEW.updated_at FROM wecan.events
    WHERE place_id = NEW.id AND state IN (2, 3) AND starts_at > NEW.updated_at;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.tell_hosts_of_hidden_place() FROM PUBLIC;
CREATE TRIGGER tell_hosts_of_hidden_place AFTER UPDATE OF state ON wecan.places
    FOR EACH ROW WHEN (OLD.state <> 4 AND NEW.state = 4) EXECUTE FUNCTION wecan.tell_hosts_of_hidden_place();

-- As before. A place that the source lost waits for staff also while a published plan takes place there.
CREATE OR REPLACE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since
FROM wecan.report_cases WHERE closed_at IS NULL AND target_type <> 12
UNION ALL
SELECT 2::smallint, m.id, NULL::smallint, m.owner_id, false, m.uploaded_at
FROM wecan.media_files m JOIN wecan.users u ON u.id = m.owner_id AND u.status = 1
WHERE m.state = 1
UNION ALL
SELECT 3::smallint, k.id, k.target_type, k.owner_id, false, k.sent_at
FROM wecan.content_checks k JOIN wecan.users u ON u.id = k.owner_id AND u.status = 1
WHERE k.decided_at IS NULL
UNION ALL
SELECT 4::smallint, c.id, 8::smallint, c.former_owner_id, false, c.read_only_at
FROM wecan.communities c WHERE c.state = 4
UNION ALL
SELECT 5::smallint, w.place_id, 12::smallint, NULL::uuid, bool_or(w.is_urgent), min(w.since)
FROM (SELECT target_id AS place_id, is_urgent, opened_at AS since
      FROM wecan.report_cases WHERE closed_at IS NULL AND target_type = 12
      UNION ALL
      SELECT place_id, false, news_since FROM wecan.place_corrections WHERE news_since IS NOT NULL
      UNION ALL
      SELECT e.place_id, false, e.missing_since
      FROM wecan.place_source_entries e JOIN wecan.places p ON p.id = e.place_id AND p.state = 3
      WHERE e.missing_since IS NOT NULL
        AND (EXISTS (SELECT FROM wecan.place_corrections c WHERE c.place_id = e.place_id)
             OR EXISTS (SELECT FROM wecan.saved_items s WHERE s.item_type = 4 AND s.item_id = e.place_id)
             OR EXISTS (SELECT FROM wecan.activities a WHERE a.place_id = e.place_id AND a.state = 2)
             OR EXISTS (SELECT FROM wecan.events v WHERE v.place_id = e.place_id AND v.state IN (2, 3)))) w
GROUP BY w.place_id;

COMMIT;
