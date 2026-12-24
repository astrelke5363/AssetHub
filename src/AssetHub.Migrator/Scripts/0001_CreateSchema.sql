/*
    0001 - Initial schema.

    Conventions used throughout:
    * DATETIME2(3) for UTC instants; the column name ends in "Utc" so there is no
    ambiguity about what is stored. DATETIMEOFFSET is used only where Identity's API demands it.
    * Enums persist as TINYINT.
*/


-- ---------------------------------------------------------------------------------------
-- Identity
-- ---------------------------------------------------------------------------------------

CREATE TABLE dbo.Users
(
    Id  UNIQUEIDENTIFIER    NOT NULL,
    UserName    NVARCHAR(256)   NOT NULL,
    NormalizedUserName  NVARCHAR(256)   NOT NULL,
    Email   NVARCHAR(256)   NOT NULL,
    NormalizedEmail NVARCHAR(256)   NOT NULL,
    EmailConfirmed  BIT NOT NULL CONSTRAINT DF_Users_EmailConfirmed DEFAULT (0),
    PasswordHash    NVARCHAR(MAX)   NULL,
    SecurityStamp   NVARCHAR(64)    NOT NULL,
    ConcurrencyStamp    NVARCHAR(64)    NOT NULL,
    FullName    NVARCHAR(200)   NOT NULL,
    Department  NVARCHAR(100)   NULL,
    IsActive    BIT NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
    LockoutEnd  DATETIMEOFFSET(3)   NULL,
    LockoutEnabled  BIT NOT NULL CONSTRAINT DF_Users_LockoutEnabled DEFAULT (1),
    AccessFailedCount   INT NOT NULL CONSTRAINT DF_Users_AccessFailedCount DEFAULT (0),
    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_Users_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    LastLoginUtc    DATETIME2(3)    NULL,

    /*
        NONCLUSTERED on purpose. A clustered index on a random GUID scatters inserts
        across the B-tree, causing page splits, heavy fragmenation, and poor write
        performance; clustering on CreatedUtc keeps new rows appending.
    */
    CONSTRAINT PK_Users PRIMARY KEY NONCLUSTERED (Id)
);

CREATE CLUSTERED INDEX IX_Users_CreatedUtc ON dbo.Users (CreatedUtc, Id);
CREATE UNIQUE INDEX UX_Users_NormalizedUserName ON dbo.Users (NormalizedUserName);
CREATE UNIQUE INDEX UX_Users_NormalizedEmail ON dbo.Users (NormalizedEmail);
GO

CREATE TABLE dbo.Roles
(
    Id  UNIQUEIDENTIFIER NOT NULL,
    Name    NVARCHAR(100)   NOT NULL,
    NormalizedName  NVARCHAR(100)   NOT NULL,
    ConcurrencyStamp    NVARCHAR(64)    NOT NULL,
    Description NVARCHAR(300)   NULL,

    CONSTRAINT PK_Roles PRIMARY KEY (Id)
);

CREATE UNIQUE INDEX UX_Roles_NormalizedName ON dbo.Roles (NormalizedName);
GO

CREATE TABLE dbo.UserRoles
(
    UserId  UNIQUEIDENTIFIER NOT NULL,
    RoleId  UNIQUEIDENTIFIER NOT NULL,

    CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, RoleId),
    /*
        Deleting a user takes their role memberships with them; deleting a role in use is
        blocked, because a role disappearing silently would be a privlege change.
    */
    CONSTRAINT FK_UserRoles_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE,
    CONSTRAINT FK_UserRoles_Roles FOREIGN KEY (RoleId) REFERENCES dbo.Roles (Id)
);

CREATE INDEX IX_UserRoles_RoleId ON dbo.UserRoles (RoleId);
GO

CREATE TABLE dbo.RefreshTokens
(
    Id  BIGINT  IDENTITY(1,1)   NOT NULL,
    UserId  UNIQUEIDENTIFIER    NOT NULL,
    -- SHA-256 of the token, base64. The token itself is never stored.
    TokenHash   CHAR(44)    NOT NULL,
    ExpiresUtc  DATETIME2(3)    NOT NULL,
    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_RefreshTokens_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    CreatedByIp NVARCHAR(45)    NULL, --45 chars covers IPv6
    RevokedUtc  DATETIME2(3)    NULL,
    ReplacedByTokenHash CHAR(44)    NULL,

    CONSTRAINT PK_RefreshTokens PRIMARY KEY (Id),
    CONSTRAINT FK_RefreshTokens_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON dbo.RefreshTokens (TokenHash);
CREATE INDEX IX_RefreshTokens_UserId ON dbo.RefreshTokens (UserId) INCLUDE (RevokedUtc, ExpiresUtc);
GO

-- ------------------------------------------------------------------------------
-- Audit
-- ------------------------------------------------------------------------------

CREATE TABLE dbo.AuditLog
(
    Id  BIGINT  IDENTITY(1,1)   NOT NULL,
    EntityType  NVARCHAR(100)   NOT NULL,

    --Stringified so one table can cover both the INT-keyed assets and GUID-keyed users.
    EntityId    NVARCHAR(50)    NOT NULL,
    Action  TINYINT NOT NULL,
    Summary NVARCHAR(500)   NOT NULL,
    Changes NVARCHAR(MAX)   NULL, --JSON diff
    PerformedByUserId   UNIQUEIDENTIFIER    NULL,
    PerformedByUserName NVARCHAR(200)   NOT NULL,
    CorrelationId   NVARCHAR(64)    NULL,
    OccurredUtc DATETIME2(3)    NOT NULL CONSTRAINT DF_AuditLog_OccurredUtc DEFAULT (SYSUTCDATETIME()),

    CONSTRAINT PK_AuditLog PRIMARY KEY (Id)

    -- Deliberately no FK to Users: the audit trail has to survive a user being deleted.
);

CREATE INDEX IX_AuditLog_Entity ON dbo.AuditLog (EntityType, EntityId, OccurredUtc DESC);
CREATE INDEX IX_AuditLog_OccurredUtc ON dbo.AuditLog (OccurredUtc DESC);
CREATE INDEX IX_AuditLog_PerformedBy ON dbo.AuditLog (PerformedByUserId, OccurredUtc DESC)
    WHERE PerformedByUserId IS NOT NULL;

GO
