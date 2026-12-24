CREATE TABLE IF NOT EXISTS members (
    id text PRIMARY KEY, name text NOT NULL, phone text NOT NULL,
    born date NOT NULL, registered date NOT NULL CHECK (registered >= born)
);
CREATE TABLE IF NOT EXISTS cards (
    id text PRIMARY KEY, member text NOT NULL REFERENCES members,
    kind text NOT NULL CHECK(kind IN ('8 визитов','Разовый','Безлимит утро','Безлимит полный')),
    starts date NOT NULL, ends date NOT NULL CHECK (ends >= starts),
    balance int CHECK (balance >= 0),
    price numeric(12,2) NOT NULL CHECK (price > 0),
    CHECK (balance IS NOT NULL OR kind LIKE 'Безлимит%')
);
CREATE TABLE IF NOT EXISTS visits (
    id text PRIMARY KEY, card text NOT NULL REFERENCES cards,
    entered timestamp NOT NULL, zone text NOT NULL, attended boolean NOT NULL
);
CREATE INDEX IF NOT EXISTS visits_card_time ON visits(card,entered DESC);
CREATE TABLE IF NOT EXISTS devices (
    ip text PRIMARY KEY, member text REFERENCES members, label text NOT NULL,
    expires timestamptz, blocked boolean NOT NULL DEFAULT false,
    CHECK (blocked OR (member IS NOT NULL AND expires IS NOT NULL))
);
CREATE TABLE IF NOT EXISTS imports (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    created timestamptz DEFAULT now(), filename text NOT NULL, report jsonb NOT NULL
);

-- Строки из Excel сами по себе не дают доступ. CHECK и PRIMARY KEY
-- оставляют место ровно для одной подтверждённой сессии.
CREATE TABLE IF NOT EXISTS phone_access (
    singleton boolean PRIMARY KEY CHECK(singleton),
    ip text NOT NULL REFERENCES devices(ip) ON DELETE CASCADE,
    digest text NOT NULL
);
CREATE TABLE IF NOT EXISTS phone_requests (
    ip text NOT NULL, digest text NOT NULL, code text NOT NULL,
    valid_until timestamptz NOT NULL, PRIMARY KEY(ip,digest)
);
