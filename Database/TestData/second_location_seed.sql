USE [CARDIS_test];
GO

/*
    second_location_seed.sql

    A second warehouse in the Praha branch. The test database had only SKLAD1, which is enough
    to run the application but not to see what a user with several locations looks like - the
    user card asks for one of them to be the default, and that choice has nothing to show
    with a single location.

    Idempotent: the location is added only when its code is free.
*/

INSERT INTO dbo.Location (BranchID, Code, Description)
SELECT TOP 1 l.BranchID, N'SKLAD2', N'Sklad 2 (náhradní díly)'
FROM dbo.Location l
WHERE l.Code = N'SKLAD1'
  AND NOT EXISTS (SELECT 1 FROM dbo.Location existing WHERE existing.Code = N'SKLAD2');
GO

SELECT Code, Description FROM dbo.Location ORDER BY Code;
GO
