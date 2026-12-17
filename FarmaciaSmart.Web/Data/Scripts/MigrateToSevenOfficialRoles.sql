-- ============================================================================
-- Farmacia Smart: Safe Migration to the Seven Official Use-Case Roles
-- Target Database: FarmaciaSmartDb (ASP.NET Core Identity)
-- Backup created prior to execution: FarmaciaSmartDb_PreRoleMigration.bak
-- ============================================================================
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH('dbo.AspNetUsers', 'RequiresRoleReview') IS NULL
BEGIN
    ALTER TABLE dbo.AspNetUsers
    ADD RequiresRoleReview BIT NOT NULL CONSTRAINT DF_AspNetUsers_RequiresRoleReview DEFAULT 0;
END
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- 2. Ensure all seven official roles exist (idempotent)
DECLARE @OfficialRoles TABLE (Name NVARCHAR(256), NormalizedName NVARCHAR(256));
INSERT INTO @OfficialRoles (Name, NormalizedName)
VALUES
    ('SuperAdmin', 'SUPERADMIN'),
    ('Owner', 'OWNER'),
    ('BranchManager', 'BRANCHMANAGER'),
    ('InventoryOfficer', 'INVENTORYOFFICER'),
    ('Pharmacist', 'PHARMACIST'),
    ('Cashier', 'CASHIER'),
    ('Customer', 'CUSTOMER');

INSERT INTO dbo.AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
SELECT LOWER(CONVERT(NVARCHAR(36), NEWID())), o.Name, o.NormalizedName, LOWER(CONVERT(NVARCHAR(36), NEWID()))
FROM @OfficialRoles o
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetRoles r WHERE r.NormalizedName = o.NormalizedName);

-- 3. Migrate Administrator -> Owner (unless user already holds SuperAdmin), flagging non-SuperAdmin accounts for review
DECLARE @AdminRoleId NVARCHAR(450) = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = 'ADMINISTRATOR');
DECLARE @OwnerRoleId NVARCHAR(450) = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = 'OWNER');
DECLARE @SuperAdminRoleId NVARCHAR(450) = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = 'SUPERADMIN');

IF @AdminRoleId IS NOT NULL AND @OwnerRoleId IS NOT NULL
BEGIN
    -- Assign Owner to users who had Administrator and do NOT already have SuperAdmin
    INSERT INTO dbo.AspNetUserRoles (UserId, RoleId)
    SELECT ur.UserId, @OwnerRoleId
    FROM dbo.AspNetUserRoles ur
    WHERE ur.RoleId = @AdminRoleId
      AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles su WHERE su.UserId = ur.UserId AND su.RoleId = @SuperAdminRoleId)
      AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles ow WHERE ow.UserId = ur.UserId AND ow.RoleId = @OwnerRoleId);

    -- Flag migrated Admin->Owner accounts for Super Admin review
    UPDATE u
    SET u.RequiresRoleReview = 1
    FROM dbo.AspNetUsers u
    INNER JOIN dbo.AspNetUserRoles ur ON ur.UserId = u.Id
    WHERE ur.RoleId = @AdminRoleId
      AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles su WHERE su.UserId = u.Id AND su.RoleId = @SuperAdminRoleId);

    -- Migrate RolePermissions from Administrator -> Owner
    INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
    SELECT @OwnerRoleId, rp.PermissionId
    FROM dbo.RolePermissions rp
    WHERE rp.RoleId = @AdminRoleId
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions ex WHERE ex.RoleId = @OwnerRoleId AND ex.PermissionId = rp.PermissionId);

    DELETE FROM dbo.RolePermissions WHERE RoleId = @AdminRoleId;
    DELETE FROM dbo.AspNetUserRoles WHERE RoleId = @AdminRoleId;
END

-- 4. Migrate InventoryStaff -> InventoryOfficer
DECLARE @InvStaffRoleId NVARCHAR(450) = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = 'INVENTORYSTAFF');
DECLARE @InvOfficerRoleId NVARCHAR(450) = (SELECT Id FROM dbo.AspNetRoles WHERE NormalizedName = 'INVENTORYOFFICER');

IF @InvStaffRoleId IS NOT NULL AND @InvOfficerRoleId IS NOT NULL
BEGIN
    INSERT INTO dbo.AspNetUserRoles (UserId, RoleId)
    SELECT ur.UserId, @InvOfficerRoleId
    FROM dbo.AspNetUserRoles ur
    WHERE ur.RoleId = @InvStaffRoleId
      AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles ex WHERE ex.UserId = ur.UserId AND ex.RoleId = @InvOfficerRoleId);

    DELETE FROM dbo.RolePermissions WHERE RoleId = @InvStaffRoleId;
    DELETE FROM dbo.AspNetUserRoles WHERE RoleId = @InvStaffRoleId;
END

-- 5. Remove obsolete roles ONLY if zero user-role references remain
DELETE r
FROM dbo.AspNetRoles r
WHERE r.NormalizedName NOT IN ('SUPERADMIN', 'OWNER', 'BRANCHMANAGER', 'INVENTORYOFFICER', 'PHARMACIST', 'CASHIER', 'CUSTOMER')
  AND NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles ur WHERE ur.RoleId = r.Id);

COMMIT TRANSACTION;
GO

-- Verification
SELECT Name FROM dbo.AspNetRoles ORDER BY Name;
SELECT u.Email, u.RequiresRoleReview, r.Name AS AssignedRole
FROM dbo.AspNetUsers u
LEFT JOIN dbo.AspNetUserRoles ur ON u.Id = ur.UserId
LEFT JOIN dbo.AspNetRoles r ON ur.RoleId = r.Id
ORDER BY u.Email;
GO

/*
-- ============================================================================
-- ROLLBACK INSTRUCTIONS
-- To restore the pre-migration database state:
--   USE master;
--   ALTER DATABASE [FarmaciaSmartDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
--   RESTORE DATABASE [FarmaciaSmartDb]
--     FROM DISK = N'C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\FarmaciaSmartDb_PreRoleMigration.bak'
--     WITH REPLACE;
--   ALTER DATABASE [FarmaciaSmartDb] SET MULTI_USER;
-- ============================================================================
*/
