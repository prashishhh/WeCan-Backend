BEGIN;
SET LOCAL lock_timeout = '5s';

-- Event types are short dotted names. Free text, which could carry personal data, is refused.
ALTER TABLE wecan.user_security_events
    ADD CONSTRAINT user_security_events_type_check CHECK (event_type ~ '^[a-z]+(\.[a-z_]+)*$' AND length(event_type) <= 64)
    NOT VALID;
COMMIT;
