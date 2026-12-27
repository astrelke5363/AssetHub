/*
    0004 - Baseline reference data.

    Categories, locations and manufacturers a new deployment needs before anyone can add their
    first asset. Kept generic so it suits any organisation; an operator edits or deactivates
    what does not apply rather than starting from an empty select list.

    Every insert is guarded by NOT EXISTS on the natural key, so re-running is safe.
*/

INSERT INTO dbo.Categories (Name, Description, DefaultUsefulLifeMonths)
SELECT v.Name, v.Description, v.DefaultUsefulLifeMonths
FROM (VALUES
    ('Laptop',  'Portable computers issued to staff.',   36),
    ('Desktop', 'Fixed workstations.',   60),
    ('Monitor', 'External displays.',    60),
    ('Mobile Device',   'Phones and tablets.',  24),
    ('Networking',  'Switches, routers and access points.', 84),
    ('Printer', 'Printers, scanners and multifunction devices.', 60),
    ('Laboratory', 'Bench and analytical laboratory equipment.',    120),
    ('Power Tool', 'Handheld and bench power tools.',   60),
    ('Vehicle', 'Fleet vehicles.',  120),
    ('Furniture',   'Desks, chairs and storage.',    120)
) AS v (Name, Description, DefaultUsefulLifeMonths)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Categories c WHERE c.Name = v.Name);
GO

INSERT INTO dbo.Locations (Name, Building, Floor, Room)
SELECT v.Name, v.Building, v.Floor, v.Room
FROM (VALUES
    ('HQ - Reception',       'Headquarters', 'Ground', 'Reception'),
    ('HQ - Open Plan',       'Headquarters', '1',      'Open Plan'),
    ('HQ - Server Room',     'Headquarters', 'Ground', 'SR-01'),
    ('HQ - Meeting Rooms',   'Headquarters', '2',      'Meeting Suite'),
    ('Warehouse - Floor',    'Warehouse',    'Ground', 'Main Floor'),
    ('Warehouse - Office',   'Warehouse',    '1',      'Office'),
    ('Laboratory - Wet Lab', 'Science Block','1',      'Lab A'),
    ('Laboratory - Dry Lab', 'Science Block','1',      'Lab B'),
    ('Remote / Field',       NULL,           NULL,     NULL),
    ('IT Store',             'Headquarters', 'Ground', 'Store 3')
) AS v (Name, Building, Floor, Room)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Locations l WHERE l.Name = v.Name);
GO

INSERT INTO dbo.Manufacturers (Name, SupportPhone, SupportEmail, WebsiteUrl)
SELECT v.Name, v.SupportPhone, v.SupportEmail, v.WebsiteUrl
FROM (VALUES
    ('Dell',        '+1-800-555-0101', 'support@example-dell.test',    'https://www.dell.com'),
    ('HP',          '+1-800-555-0102', 'support@example-hp.test',      'https://www.hp.com'),
    ('Lenovo',      '+1-800-555-0103', 'support@example-lenovo.test',  'https://www.lenovo.com'),
    ('Apple',       '+1-800-555-0104', 'support@example-apple.test',   'https://www.apple.com'),
    ('Cisco',       '+1-800-555-0105', 'support@example-cisco.test',   'https://www.cisco.com'),
    ('Bosch',       '+1-800-555-0106', 'support@example-bosch.test',   'https://www.bosch.com'),
    ('Thermo Fisher','+1-800-555-0107','support@example-thermo.test',  'https://www.thermofisher.com'),
    ('Generic',     NULL,              NULL,                           NULL)
) AS v (Name, SupportPhone, SupportEmail, WebsiteUrl)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Manufacturers m WHERE m.Name = v.Name);
GO




