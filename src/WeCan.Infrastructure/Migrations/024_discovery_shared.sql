-- The parts of Discovery that its seven features share (step D5): the switches that open each feature, and saved items.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- 1 people, 2 now, 3 activities, 4 communities, 5 events, 6 places, 7 opportunities. Every feature starts switched off
-- and is opened by an operator once it is finished.
CREATE TABLE wecan.feature_switches (
    feature smallint PRIMARY KEY CHECK (feature BETWEEN 1 AND 7),
    is_on boolean NOT NULL DEFAULT false,
    changed_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO wecan.feature_switches (feature) SELECT generate_series(1, 7);

-- 1 activity, 2 community, 3 event, 4 place, 5 opportunity. Only the reference is kept, never a copy. item_id has no
-- foreign key because each type lives in its own table; every read asks the owning feature again.
CREATE TABLE wecan.saved_items (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    item_type smallint NOT NULL CHECK (item_type BETWEEN 1 AND 5),
    item_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    UNIQUE (user_id, item_type, item_id)
);
CREATE INDEX saved_items_list_idx ON wecan.saved_items(user_id, created_at DESC, id DESC);
COMMIT;
