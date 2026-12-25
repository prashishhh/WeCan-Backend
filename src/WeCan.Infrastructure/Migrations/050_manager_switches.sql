-- Managers switch features on and off, and every invitation says whether the person has a WeCan account (corrections of
-- Module 2, step 7, findings R13 and R19, decision C46).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- kind: 33 a feature was opened, 34 it was closed. Both name the feature, with the numbers of wecan.feature_switches.
ALTER TABLE wecan.staff_actions
    ADD COLUMN feature smallint REFERENCES wecan.feature_switches ON DELETE RESTRICT,
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 34),
    ADD CONSTRAINT staff_actions_feature CHECK ((kind BETWEEN 33 AND 34) = (feature IS NOT NULL)),
    ADD CONSTRAINT staff_actions_feature_reason CHECK (feature IS NULL OR (reason IS NOT NULL AND staff_id IS NOT NULL));
CREATE INDEX staff_actions_feature_idx ON wecan.staff_actions(feature, created_at DESC) WHERE feature IS NOT NULL;

-- Whoever invited said that the person has no WeCan account of their own. False without a linked account means that
-- nobody has answered yet, as for everybody who was invited before.
ALTER TABLE wecan.staff_accounts
    ADD COLUMN has_no_app_account boolean NOT NULL DEFAULT false,
    ADD CONSTRAINT staff_accounts_one_answer CHECK (NOT has_no_app_account OR app_user_id IS NULL);

COMMIT;
