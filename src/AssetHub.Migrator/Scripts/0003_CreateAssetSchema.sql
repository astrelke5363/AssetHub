/*
    0003 - Reference Data and Asset schemas.

    Conventions used throughout:
      * DATETIME2(3) for UTC instants; the column name ends in "Utc" so there is no ambiguity
        about what is stored.
      * Enums persist as TINYINT. The CHECK constraints below are the database's copy of the
        valid range, so a bad value cannot arrive through a manual UPDATE.
      * Reference data is deactivated (IsActive = 0), not deleted, once assets point at it.
*/


-- ---------------------------------------------------------------------------------------
-- Reference data
-- ---------------------------------------------------------------------------------------

CREATE TABLE dbo.Categories
(
    Id  INT IDENTITY(1,1) NOT NULL,
    Name    NVARCHAR(100)   NOT NULL,
    Description NVARCHAR(500)   NULL,
    DefaultUsefulLifeMonths INT NULL,
    IsActive    BIT NOT NULL CONSTRAINT DF_Categories_IsActive DEFAULT (1),
    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_Categories_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedUtc  DATETIME2(3)    NULL,

    CONSTRAINT PK_Categories PRIMARY KEY (Id),
    CONSTRAINT CK_Categories_UsefulLife CHECK (DefaultUsefulLifeMonths IS NULL OR DefaultUsefulLifeMonths BETWEEN 1 AND 600)
);

CREATE UNIQUE INDEX UX_Categories_Name ON dbo.Categories (Name);
GO

CREATE TABLE dbo.Locations (
    Id  INT IDENTITY(1,1) NOT NULL,
    Name    NVARCHAR(100)   NOT NULL,
    Building    NVARCHAR(100)   NULL,
    Floor   NVARCHAR(50)    NULL,
    Room    NVARCHAR(50)    NULL,
    IsActive    BIT NOT NULL CONSTRAINT DF_Locations_IsActive DEFAULT (1),
    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_Locations_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedUtc  DATETIME2(3)    NULL,

    CONSTRAINT PK_Locations PRIMARY KEY (Id)
);

CREATE UNIQUE INDEX UX_Locations_Name ON dbo.Locations (Name);
GO

CREATE TABLE dbo.Manufacturers
(
    Id  INT IDENTITY(1,1) NOT NULL,
    Name    NVARCHAR(100)   NOT NULL,
    SupportPhone    NVARCHAR(50)    NULL,
    SupportEmail    NVARCHAR(200)   NULL,
    WebsiteUrl  NVARCHAR(300)   NULL,
    IsActive    BIT NOT NULL CONSTRAINT DF_Manufacturers_IsActive DEFAULT (1),
    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_Manufacturers_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedUtc  DATETIME2(3)    NULL,

    CONSTRAINT PK_Manufacturers PRIMARY KEY (Id)
);

CREATE UNIQUE INDEX UX_Manufacturers_Name ON dbo.Manufacturers (Name);
GO

-- ------------------------------------------------------------------------------
-- Assets
-- ------------------------------------------------------------------------------

CREATE TABLE dbo.Assets
(
    Id  INT IDENTITY(1,1) NOT NULL,
    AssetTag    NVARCHAR(50) NOT NULL,
    Name    NVARCHAR(200) NOT NULL,
    SerialNumber    NVARCHAR(100) NULL,
    Model   NVARCHAR(100)   NULL,
    CategoryId  INT NOT NULL,
    LocationId  INT NOT NULL,
    ManufacturerId  INT NULL,

    -- AssetStatus: 1 Available, 2 Assigned, 3 UnderMaintenance, 4 Lost, 5 Disposed
    Status  TINYINT NOT NULL CONSTRAINT DF_Assets_Status DEFAULT (1),
    -- AssetCondition: 1 New, 2 Good, 3 Fair, 4 Poor, 5 Unserviceable
    Condition   TINYINT NOT NULL CONSTRAINT DF_Assets_Condition DEFAULT (2),

    PurchaseDate    DATE    NULL,
    PurchaseCost    DECIMAL(18, 2)  NULL,
    WarrantyExpiresOn   DATE    NULL,
    Notes   NVARCHAR(1000)  NULL,
    DisposedOn  DATE    NULL,
    DisposalReason  NVARCHAR(500)   NULL,

    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_Assets_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    CreatedBy   NVARCHAR(200)   NOT NULL,
    UpdatedUtc  DATETIME2(3)    NULL,
    UpdatedBy   NVARCHAR(200)   NULL,

    -- Maintained by SQL Server on every UPDATE; the application compares it to decide
    -- concurrent edit rather than last-write-wins.
    RowVersion  ROWVERSION  NOT NULL,

    CONSTRAINT PK_Assets PRIMARY KEY (Id),
    CONSTRAINT FK_Assets_Categories FOREIGN KEY (CategoryId) REFERENCES dbo.Categories (Id),
    CONSTRAINT FK_Assets_Locations FOREIGN KEY (LocationId) REFERENCES dbo.Locations (Id),
    CONSTRAINT FK_Assets_Manufacturers FOREIGN KEY (ManufacturerId) REFERENCES dbo.Manufacturers (Id),

    CONSTRAINT CK_Assets_Status CHECK (Status BETWEEN 1 AND 5),
    CONSTRAINT CK_Assets_Condition CHECK (Condition BETWEEN 1 AND 5),
    CONSTRAINT CK_Assets_PurchaseCost CHECK (PurchaseCost IS NULL OR PurchaseCost >= 0),
    CONSTRAINT CK_Assets_WarrantyAfterPurchase CHECK (
        WarrantyExpiresOn IS NULL OR PurchaseDate IS NULL OR WarrantyExpiresOn >= PurchaseDate),

    -- Status 5 is Disposed. The two disposal columns and the status must agree; this is
    -- the database's guarantee that a disposal always carries its date and reason.
    CONSTRAINT CK_Assets_DisposalConsistency CHECK (
        (Status = 5 AND DisposedOn IS NOT NULL AND DisposalReason IS NOT NULL)
        OR (Status <> 5 AND DisposedOn IS NULL AND DisposalReason IS NULL))
);

CREATE UNIQUE INDEX UX_Assets_AssetTag ON dbo.Assets (AssetTag);
CREATE INDEX IX_Assets_CategoryId ON dbo.Assets (CategoryId);
CREATE INDEX IX_Assets_LocationId ON dbo.Assets (LocationId);
CREATE INDEX IX_Assets_ManufacturerId ON dbo.Assets (ManufacturerId) WHERE ManufacturerId IS NOT NULL;

--The grid's default view is "not disposed, filtered by status". INCLUDE carries the
-- columns the list projection needs so the common query is covered.
CREATE INDEX IX_Assets_Status ON dbo.Assets (Status)
    INCLUDE (AssetTag, Name, CategoryId, LocationId, Condition, PurchaseCost, WarrantyExpiresOn);

CREATE INDEX IX_Assets_WarrantyExpiresOn ON dbo.Assets (WarrantyExpiresOn) WHERE WarrantyExpiresOn IS NOT NULL;
GO

CREATE TABLE dbo.AssetAssignments
(
    Id  INT IDENTITY(1,1) NOT NULL,
    AssetId INT NOT NULL,
    AssignedToUserId    UNIQUEIDENTIFIER NOT NULL,
    AssignedOnUtc   DATETIME2(3)    NOT NULL,
    DueBackOnUtc    DATETIME2(3)    NULL,
    ReturnedOnUtc   DATETIME2(3)    NULL,
    ReturnedCondition   TINYINT NULL,
    CheckedOutByUserId  UNIQUEIDENTIFIER    NOT NULL,
    CheckedInByUserId   UNIQUEIDENTIFIER    NULL,
    Notes   NVARCHAR(500)   NULL,

    CONSTRAINT PK_AssetAssignments PRIMARY KEY (Id),
    CONSTRAINT FK_AssetAssignments_Assets FOREIGN KEY (AssetId) REFERENCES dbo.Assets (Id),
    CONSTRAINT FK_AssetAssignments_AssignedTo FOREIGN KEY (AssignedToUserId) REFERENCES dbo.Users (Id),
    CONSTRAINT FK_AssetAssignments_CheckedOutBy FOREIGN KEY (CheckedOutByUserId) REFERENCES dbo.Users (Id),
    CONSTRAINT FK_AssetAssignments_CheckedInBy FOREIGN KEY (CheckedInByUserId) REFERENCES dbo.Users (Id),

    CONSTRAINT CK_AssetAssignments_ReturnAfterCheckout CHECK (ReturnedOnUtc IS NULL OR ReturnedOnUtc >= AssignedOnUtc),

    -- A closed assignment always records the condition it came back in.
    CONSTRAINT CK_AssetAssignments_ReturnedCondition CHECK (
    (ReturnedOnUtc IS NULL AND ReturnedCondition IS NULL)
    OR (ReturnedOnUtc IS NOT NULL AND ReturnedCondition BETWEEN 1 AND 5))
);

-- The real guarantee that one asset cannot be checked out twice. The application checks
-- first for a good error message; this filtered unique index is what actually holds.
CREATE UNIQUE INDEX UX_AssetAssignments_OneOpenPerAsset
    ON dbo.AssetAssignments (AssetId)
    WHERE ReturnedOnUtc IS NULL;

CREATE INDEX IX_AssetAssignments_AssetId ON dbo.AssetAssignments (AssetId, AssignedOnUtc DESC);
CREATE INDEX IX_AssetAssignments_AssignedToUserId ON dbo.AssetAssignments (AssignedToUserId, AssignedOnUtc DESC);
CREATE INDEX IX_AssetAssignments_Overdue ON dbo.AssetAssignments (DueBackOnUtc)
    WHERE ReturnedOnUtc IS NULL AND DueBackOnUtc IS NOT NULL;
GO

CREATE TABLE dbo.MaintenanceRecords
(
    Id  INT IDENTITY(1,1) NOT NULL,
    AssetId INT NOT NULL,

    -- MaintenanceType: 1 Preventive, 2 Corrective, 3 Inspection, 4 Calibration
    Type    TINYINT NOT NULL,
    -- MaintenanceStatus: 1 Scheduled, 2 InProgress, 3 Completed, 4 Canceled
    Status  TINYINT NOT NULL CONSTRAINT DF_MaintenanceRecords_Status DEFAULT (1),

    Title   NVARCHAR(200)   NOT NULL,
    Description NVARCHAR(2000)  NULL,
    ScheduledForUtc DATETIME2(3)    NULL,
    StartedUtc  DATETIME2(3)    NULL,
    CompletedUtc    DATETIME2(3)    NULL,
    PerformedByUserId   UNIQUEIDENTIFIER    NULL,
    Cost    DECIMAL(18, 2)  NULL,
    Vendor  NVARCHAR(200)   NULL,
    Resolution  NVARCHAR(2000)  NULL,
    ResultingCondition  TINYINT NULL,

    CreatedUtc  DATETIME2(3)    NOT NULL CONSTRAINT DF_MaintenanceRecords_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    CreatedBy   NVARCHAR(200)   NOT NULL,
    UpdatedUtc  DATETIME2(3)    NULL,
    UpdatedBy   NVARCHAR(200)   NULL,

    CONSTRAINT PK_MaintenanceRecords PRIMARY KEY (Id),
    CONSTRAINT FK_MaintenanceRecords_Assets FOREIGN KEY (AssetId) REFERENCES dbo.Assets (Id),
    CONSTRAINT FK_MaintenanceRecords_PerformedBy FOREIGN KEY (PerformedByUserId) REFERENCES dbo.Users (Id),

    CONSTRAINT CK_MaintenanceRecords_Type CHECK (Type BETWEEN 1 AND 4),
    CONSTRAINT CK_MaintenanceRecords_Status CHECK (Status BETWEEN 1 AND 4),
    CONSTRAINT CK_MaintenanceRecords_Cost CHECK (Cost IS NULL OR Cost >= 0),
    CONSTRAINT CK_MaintenanceRecords_CompleteAfterStart CHECK (
        CompletedUtc IS NULL OR StartedUtc IS NULL OR CompletedUtc >= StartedUtc),

    -- Status 3 is Completed: it must carry a completion time and a resolution.
    CONSTRAINT CK_MaintenanceRecords_Completed CHECK (
        Status <> 3 OR (CompletedUtc IS NOT NULL AND Resolution IS NOT NULL))
);

-- Supports the "does this asset have open work" check, which runs on every check
-- every disposal. Filtered to the two open statuses so the index stays small.
CREATE INDEX IX_MaintenanceRecords_OpenByAsset ON dbo.MaintenanceRecords (AssetId)
    WHERE Status IN (1,2)

CREATE INDEX IX_MaintenanceRecords_AssetId ON dbo.MaintenanceRecords (AssetId, ScheduledForUtc DESC);
CREATE INDEX IX_MaintenanceRecords_Scheduled ON dbo.MaintenanceRecords (ScheduledForUtc)
    INCLUDE (AssetId, Status, Type, Title);
GO




