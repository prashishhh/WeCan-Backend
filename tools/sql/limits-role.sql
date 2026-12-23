-- Least-privilege role for the shared rate limits. It can only count requests in rate_limit_counters, which holds
-- keyed verifiers and numbers, never addresses or ids. Shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.
CREATE ROLE wecan_limits LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_limits;
GRANT SELECT, INSERT, UPDATE ON wecan.rate_limit_counters TO wecan_limits;
