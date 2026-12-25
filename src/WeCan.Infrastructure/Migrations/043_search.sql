-- Search across activities, events, communities, places and opportunities (step D15). Each record keeps the words it is
-- found by. What people search for is not kept anywhere.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The words of a text in one form: lowercase, without accents and joiners, and with the Nepali letters that are often
-- written for each other made equal, as in fold_area_name. The nasal letter before a consonant counts as the dot that many
-- write for it, so both spellings of "music" are one word. The function names every character itself, so the result does
-- not depend on the locale of the database. A word is cut after 50 characters.
CREATE FUNCTION wecan.words_in(says text)
RETURNS text[]
LANGUAGE sql IMMUTABLE STRICT
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT ARRAY(
        SELECT DISTINCT left(w, 50)
        FROM regexp_split_to_table(
            translate(regexp_replace(regexp_replace(lower(normalize(says, NFKD)),
                          '[\u0300-\u036F\u093C\u200B-\u200D\u2060\uFEFF]', '', 'g'),
                          '[\u0919\u091E\u0923\u0928\u092E]\u094D(?=[\u0915-\u092E])', U&'\0902', 'g'),
                      U&'\0901\0935\0940\0942\0908\090A\0936\0937',
                      U&'\0902\092C\093F\0941\0907\0909\0938\0938'),
            '[\u0001-\u002F\u003A-\u0040\u005B-\u0060\u007B-\u00BF\u0964\u0965\u0970\u2000-\u2BFF\u3000-\u303F]+') w
        WHERE w <> '')
$$;
REVOKE ALL ON FUNCTION wecan.words_in(text) FROM PUBLIC;

-- What a person looks for: every word they typed, each as the start of a word. The words hold no punctuation, so none of
-- them can be read as an operator.
CREATE FUNCTION wecan.search_query(typed text)
RETURNS tsquery
LANGUAGE sql IMMUTABLE STRICT SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT string_agg('''' || w || ''':*', ' & ')::tsquery FROM unnest(wecan.words_in(typed)) w
$$;
REVOKE ALL ON FUNCTION wecan.search_query(text) FROM PUBLIC;

-- The words a record is found by: what it says, and the English and Nepali names of its category, municipality and
-- district. categories names the table its category is in.
CREATE FUNCTION wecan.search_words(categories text, category text, area text, VARIADIC says text[])
RETURNS tsvector
LANGUAGE sql STABLE
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT array_to_tsvector(wecan.words_in(concat_ws(' ', array_to_string(says, ' '), (
        SELECT concat_ws(' ', c.name_en, c.name_ne)
        FROM (SELECT 'activity_categories' AS kind, code, name_en, name_ne FROM wecan.activity_categories
              UNION ALL SELECT 'place_categories', code, name_en, name_ne FROM wecan.place_categories
              UNION ALL SELECT 'opportunity_categories', code, name_en, name_ne FROM wecan.opportunity_categories) c
        WHERE c.kind = categories AND c.code = category), (
        SELECT concat_ws(' ', a.name_en, a.name_ne, d.name_en, d.name_ne)
        FROM wecan.areas a JOIN wecan.areas d ON d.code = a.parent_code
        WHERE a.code = area))))
$$;
REVOKE ALL ON FUNCTION wecan.search_words(text, text, text, text[]) FROM PUBLIC;

ALTER TABLE wecan.activities ADD COLUMN search_words tsvector NOT NULL DEFAULT '';
ALTER TABLE wecan.events ADD COLUMN search_words tsvector NOT NULL DEFAULT '';
ALTER TABLE wecan.communities ADD COLUMN search_words tsvector NOT NULL DEFAULT '';
ALTER TABLE wecan.places ADD COLUMN search_words tsvector NOT NULL DEFAULT '';
ALTER TABLE wecan.opportunities ADD COLUMN search_words tsvector NOT NULL DEFAULT '';

-- Only what everybody who finds the record may read counts. A meeting place that only members see, the rules of a
-- community and the name of a host do not.
UPDATE wecan.activities
SET search_words = wecan.search_words('activity_categories', category_code, area_code, title, description);
UPDATE wecan.events
SET search_words = wecan.search_words('activity_categories', category_code, area_code, title, description, venue);
UPDATE wecan.communities
SET search_words = wecan.search_words('activity_categories', category_code, area_code, name, description);
UPDATE wecan.places SET search_words = wecan.search_words('place_categories', category_code, area_code, name, address);
UPDATE wecan.opportunities
SET search_words = wecan.search_words('opportunity_categories', category_code, area_code, title, description);

-- Keeps the words right with every change of what they come from, whoever makes it.
CREATE FUNCTION wecan.keep_search_words()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    record jsonb := to_jsonb(NEW);
BEGIN
    NEW.search_words := wecan.search_words(TG_ARGV[0], NEW.category_code, NEW.area_code,
        VARIADIC ARRAY(SELECT record->>TG_ARGV[i] FROM generate_series(1, TG_NARGS - 1) i));
    RETURN NEW;
END
$$;
REVOKE ALL ON FUNCTION wecan.keep_search_words() FROM PUBLIC;

CREATE TRIGGER keep_search_words BEFORE INSERT OR UPDATE OF title, description, category_code, area_code
    ON wecan.activities FOR EACH ROW
    EXECUTE FUNCTION wecan.keep_search_words('activity_categories', 'title', 'description');
CREATE TRIGGER keep_search_words BEFORE INSERT OR UPDATE OF title, description, venue, category_code, area_code
    ON wecan.events FOR EACH ROW
    EXECUTE FUNCTION wecan.keep_search_words('activity_categories', 'title', 'description', 'venue');
CREATE TRIGGER keep_search_words BEFORE INSERT OR UPDATE OF name, description, category_code, area_code
    ON wecan.communities FOR EACH ROW
    EXECUTE FUNCTION wecan.keep_search_words('activity_categories', 'name', 'description');
CREATE TRIGGER keep_search_words BEFORE INSERT OR UPDATE OF name, address, category_code, area_code
    ON wecan.places FOR EACH ROW
    EXECUTE FUNCTION wecan.keep_search_words('place_categories', 'name', 'address');
CREATE TRIGGER keep_search_words BEFORE INSERT OR UPDATE OF title, description, category_code, area_code
    ON wecan.opportunities FOR EACH ROW
    EXECUTE FUNCTION wecan.keep_search_words('opportunity_categories', 'title', 'description');

-- Only what a list can show is in an index.
CREATE INDEX activities_search_idx ON wecan.activities USING gin (search_words) WHERE state = 2 AND visibility = 1;
CREATE INDEX events_search_idx ON wecan.events USING gin (search_words) WHERE state = 3 AND visibility = 1;
CREATE INDEX communities_search_idx ON wecan.communities USING gin (search_words) WHERE state = 3 AND visibility < 3;
CREATE INDEX places_search_idx ON wecan.places USING gin (search_words) WHERE state = 2;
CREATE INDEX opportunities_search_idx ON wecan.opportunities USING gin (search_words) WHERE state = 3;

-- As before, with the words a place is found by.
CREATE OR REPLACE VIEW wecan.listed_places AS
SELECT p.id, p.source, p.name, p.category_code, p.address, p.area_code, p.latitude, p.longitude, p.opening_hours,
       p.facilities, e.external_id,
       greatest(p.checked_at, CASE WHEN e.place_id IS NOT NULL AND e.missing_since IS NULL THEN r.done_at END,
                e.changed_at) AS checked_at,
       p.search_words
FROM wecan.places p
LEFT JOIN wecan.place_source_entries e ON e.place_id = p.id
LEFT JOIN (SELECT max(started_at) AS done_at FROM wecan.place_refreshes WHERE outcome = 1) r ON true
WHERE p.state = 2;
COMMIT;
