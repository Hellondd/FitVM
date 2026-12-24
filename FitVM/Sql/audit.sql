CREATE TABLE IF NOT EXISTS audit (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    at timestamptz NOT NULL DEFAULT clock_timestamp(),
    ip text NOT NULL, actor text NOT NULL, action text NOT NULL,
    status int NOT NULL, result text NOT NULL
);
CREATE INDEX IF NOT EXISTS audit_by_ip ON audit(ip,id DESC);
ALTER TABLE audit ADD COLUMN IF NOT EXISTS client text NOT NULL DEFAULT '—';
