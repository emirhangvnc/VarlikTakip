CREATE TABLE IF NOT EXISTS Assets (
    Id          INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Name        TEXT    NOT NULL,
    Kind        INTEGER NOT NULL,
    Unit        INTEGER NOT NULL,
    Note        TEXT    NULL,
    SortOrder   INTEGER NOT NULL DEFAULT 0,
    IsArchived  INTEGER NOT NULL DEFAULT 0,
    CreatedAt   TEXT    NOT NULL
);

CREATE TABLE IF NOT EXISTS Categories (
    Id            INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Name          TEXT    NOT NULL,
    Type          INTEGER NOT NULL,
    MonthlyBudget TEXT    NULL,
    IsArchived    INTEGER NOT NULL DEFAULT 0
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Categories_Type_Name ON Categories (Type, Name);

CREATE TABLE IF NOT EXISTS RecurringTemplates (
    Id          INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Name        TEXT    NOT NULL,
    Amount      TEXT    NOT NULL,
    DayOfMonth  INTEGER NOT NULL DEFAULT 1,
    AssetId     INTEGER NULL REFERENCES Assets (Id) ON DELETE SET NULL,
    CategoryId  INTEGER NULL REFERENCES Categories (Id) ON DELETE SET NULL,
    IsActive    INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS Movements (
    Id             INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Date           TEXT    NOT NULL,
    Type           INTEGER NOT NULL,
    SourceAssetId  INTEGER NULL REFERENCES Assets (Id) ON DELETE RESTRICT,
    TargetAssetId  INTEGER NULL REFERENCES Assets (Id) ON DELETE RESTRICT,
    Amount         TEXT    NOT NULL,
    TargetAmount   TEXT    NULL,
    CostTry        TEXT    NULL,
    CategoryId     INTEGER NULL REFERENCES Categories (Id) ON DELETE SET NULL,
    TemplateId     INTEGER NULL REFERENCES RecurringTemplates (Id) ON DELETE SET NULL,
    Note           TEXT    NULL,
    CreatedAt      TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Movements_Date ON Movements (Date);
CREATE INDEX IF NOT EXISTS IX_Movements_Source ON Movements (SourceAssetId);
CREATE INDEX IF NOT EXISTS IX_Movements_Target ON Movements (TargetAssetId);

CREATE TABLE IF NOT EXISTS Rates (
    Id         INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Unit       INTEGER NOT NULL,
    Date       TEXT    NOT NULL,
    TryValue   TEXT    NOT NULL,
    Source     INTEGER NOT NULL,
    UpdatedAt  TEXT    NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Rates_Unit_Date ON Rates (Unit, Date);
