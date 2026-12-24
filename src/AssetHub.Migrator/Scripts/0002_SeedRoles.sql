MERGE dbo.Roles as target
USING (Values
    ('11111111-1111-1111-1111-111111111111', 'Administrator', 'ADMINISTRATOR', 'Full control, including user administration.'),
    ('22222222-2222-2222-2222-222222222222', 'AssetManager', 'ASSETMANAGER', 'Creates, edits and disposes of assets, and manages reference data.'),
    ('33333333-3333-3333-3333-333333333333', 'Technician', 'TECHNICIAN', 'Checks equipment in and out and performs maintenance.'),
    ('44444444-4444-4444-4444-444444444444', 'Viewer', 'VIEWER', 'Read-only access to assets, maintenance and dashboards.')
) AS source (Id, Name, NormalizedName, Description)
ON target.Id = CAST(source.Id AS UNIQUEIDENTIFIER)

WHEN MATCHED THEN
    UPDATE SET
        Name = source.Name,
        NormalizedName = source.NormalizedName,
        Description = source.Description

WHEN NOT MATCHED BY TARGET THEN
    INSERT (Id, Name, NormalizedName, ConcurrencyStamp, Description)
    VALUES (CAST(source.Id AS UNIQUEIDENTIFIER), source.Name, source.NormalizedName,
        LOWER(REPLACE(CAST(NEWID() AS NVARCHAR(64)), '-', '')), source.Description);
GO
