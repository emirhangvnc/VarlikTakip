CREATE TABLE IF NOT EXISTS WatchedStocks (
    Id             INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Code           TEXT    NOT NULL,
    Title          TEXT    NOT NULL,
    MemberOid      TEXT    NOT NULL,
    NewsName       TEXT    NOT NULL,
    KapCheckedAt   TEXT    NULL,
    NewsCheckedAt  TEXT    NULL,
    CreatedAt      TEXT    NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_WatchedStocks_Code ON WatchedStocks (Code);

CREATE TABLE IF NOT EXISTS WatchItems (
    Id           INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    StockId      INTEGER NOT NULL REFERENCES WatchedStocks (Id) ON DELETE CASCADE,
    Source       INTEGER NOT NULL,
    ExternalId   TEXT    NOT NULL,
    Title        TEXT    NOT NULL,
    Publisher    TEXT    NOT NULL,
    Detail       TEXT    NULL,
    Url          TEXT    NOT NULL,
    PublishedAt  TEXT    NOT NULL,
    IsNew        INTEGER NOT NULL DEFAULT 0
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_WatchItems_Stock_Source_External ON WatchItems (StockId, Source, ExternalId);
CREATE INDEX IF NOT EXISTS IX_WatchItems_Source_Published ON WatchItems (Source, PublishedAt);
