BEGIN;
SET LOCAL lock_timeout = '5s';

-- One fixed-window counter per limit and partition, shared by every API server. The partition (a client address
-- or an installation id) is stored only as a keyed verifier. A window starts with its first counted request.
CREATE TABLE wecan.rate_limit_counters (
    key_verifier bytea PRIMARY KEY CHECK (length(key_verifier) = 32),
    window_start timestamptz NOT NULL,
    window_end timestamptz NOT NULL CHECK (window_end > window_start AND window_end <= window_start + interval '1 day'),
    hits integer NOT NULL CHECK (hits >= 1)
);
CREATE INDEX rate_limit_counters_expiry_idx ON wecan.rate_limit_counters(window_end);
COMMIT;
