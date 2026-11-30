CREATE TABLE employees (
    id          TEXT PRIMARY KEY,
    name        TEXT NOT NULL,
    office      TEXT NOT NULL,
    department  TEXT NOT NULL,
    device_id   TEXT NOT NULL
);

CREATE TABLE devices (
    id                        TEXT PRIMARY KEY,
    model                     TEXT NOT NULL,
    operating_system          TEXT NOT NULL,
    office_build              TEXT NOT NULL,
    office_build_days_behind  INTEGER NOT NULL,
    days_since_last_patch     INTEGER NOT NULL,
    health                    TEXT NOT NULL
);

CREATE TABLE services (
    name  TEXT PRIMARY KEY
);

CREATE TABLE incidents (
    id                    TEXT PRIMARY KEY,
    service               TEXT NOT NULL REFERENCES services(name),
    office                TEXT NOT NULL,
    summary               TEXT NOT NULL,
    estimated_resolution  TEXT NOT NULL,
    status                TEXT NOT NULL CHECK (status IN ('active', 'resolved'))
);

CREATE VIRTUAL TABLE kb_articles USING fts5(
    id UNINDEXED,
    title,
    keywords,
    steps,
    tokenize = 'porter'
);

CREATE TABLE tickets (
    number          INTEGER PRIMARY KEY AUTOINCREMENT,
    employee_id     TEXT NOT NULL REFERENCES employees(id),
    summary         TEXT NOT NULL,
    priority        TEXT NOT NULL CHECK (priority IN ('P1', 'P2', 'P3', 'P4')),
    status          TEXT NOT NULL CHECK (status IN ('Open', 'Resolved')),
    kb_article_id   TEXT,
    created_at      TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%SZ', 'now'))
);
