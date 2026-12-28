-- One cover image for a place, which only the team adds (Discovery requirements section 10, decision C50).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The picture people see with a listed place. It is no media file of a person: it belongs to the place, and nobody else on
-- the team checks it again. The files are in the photo storage under the key. A refresh of OpenStreetMap never touches it.
-- origin: 1 the team took it, 2 its owner allowed WeCan to use it, 3 it has an open licence, which always asks for a credit.
-- origin_note: who took it or allowed it, or where it was found, for the team only. The credit is a text with a link, or
-- neither.
CREATE TABLE wecan.place_covers (
    place_id uuid PRIMARY KEY REFERENCES wecan.places ON DELETE CASCADE,
    storage_key text NOT NULL UNIQUE CHECK (storage_key ~ '^[0-9a-f]{32}$'),
    origin smallint NOT NULL CHECK (origin BETWEEN 1 AND 3),
    origin_note text NOT NULL CHECK (origin_note ~ '[^[:space:]]' AND length(origin_note) <= 300),
    credit_text text CHECK (credit_text ~ '[^[:space:]]' AND length(credit_text) <= 200),
    credit_url text CHECK (credit_url ~ '^https://[^[:space:]]+$' AND length(credit_url) <= 500),
    added_by uuid NOT NULL REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    added_at timestamptz NOT NULL,
    CONSTRAINT place_covers_credit CHECK ((credit_text IS NULL) = (credit_url IS NULL)),
    CONSTRAINT place_covers_licence CHECK (origin <> 3 OR credit_text IS NOT NULL)
);
CREATE INDEX place_covers_staff_idx ON wecan.place_covers(added_by);

-- The files of a cover are noted for deletion before they are stored. Saving the cover takes the note away, and an upload
-- whose files were given up already cannot be saved.
CREATE FUNCTION wecan.keep_place_cover_files()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    DELETE FROM wecan.media_removals WHERE storage_key = NEW.storage_key;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'the stored files were already given up';
    END IF;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.keep_place_cover_files() FROM PUBLIC;
CREATE TRIGGER keep_place_cover_files AFTER INSERT ON wecan.place_covers
    FOR EACH ROW EXECUTE FUNCTION wecan.keep_place_cover_files();
CREATE TRIGGER remove_media_files AFTER DELETE ON wecan.place_covers
    FOR EACH ROW EXECUTE FUNCTION wecan.remove_media_files();

-- As before, with the cover. A place that is not listed has no row, so its cover is not shown either.
CREATE OR REPLACE VIEW wecan.listed_places AS
SELECT p.id, p.source, p.name, p.category_code, p.address, p.area_code, p.latitude, p.longitude, p.opening_hours,
       p.facilities, e.external_id,
       greatest(p.checked_at, CASE WHEN e.place_id IS NOT NULL AND e.missing_since IS NULL THEN r.done_at END,
                e.changed_at) AS checked_at,
       p.search_words, v.storage_key AS cover_key, v.credit_text AS cover_credit_text, v.credit_url AS cover_credit_url
FROM wecan.places p
LEFT JOIN wecan.place_source_entries e ON e.place_id = p.id
LEFT JOIN wecan.place_covers v ON v.place_id = p.id
LEFT JOIN (SELECT max(started_at) AS done_at FROM wecan.place_refreshes WHERE outcome = 1) r ON true
WHERE p.state = 2;

-- kind: 35 a place got a cover, 36 its cover was removed. Both name the place and need no reason.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 36),
    DROP CONSTRAINT staff_actions_decision,
    ADD CONSTRAINT staff_actions_decision
        CHECK (kind < 6 OR kind IN (14, 15, 17, 20, 21, 22, 24, 25, 26, 35, 36) OR reason IS NOT NULL),
    DROP CONSTRAINT staff_actions_record,
    ADD CONSTRAINT staff_actions_record
        CHECK ((kind BETWEEN 17 AND 24 OR kind IN (35, 36)) = (record_id IS NOT NULL)
               AND (record_id IS NULL) = (record_type IS NULL));

COMMIT;
