using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FarmaciaSmart.Web.Helpers;
using FarmaciaSmart.Web.Models.Entities;

namespace FarmaciaSmart.Web.Data.Seed;

public static class IdentitySeeder
{
    private static readonly (string Code, string Name, string Module)[] BasePermissions =
    [
        ("branches.view", "View Branches", "Branch"),
        ("branches.manage", "Manage Branches", "Branch"),
        ("users.view", "View Users", "Security"),
        ("users.manage", "Manage Users", "Security"),
    ];

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var context = services.GetRequiredService<ApplicationDbContext>();

        // 1. Ensure all seven official roles exist (idempotent, no duplicates).
        foreach (var roleName in ApplicationRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new ApplicationRole { Name = roleName });
            }
        }

        // 2. Safely migrate any remaining legacy role assignments and remove obsolete roles.
        await MigrateLegacyRolesAsync(roleManager, userManager, context);

        // 3. Seed permissions and link to SuperAdmin & Owner.
        await SeedPermissionsAsync(context);

        // 4. Ensure core accounts exist with official roles only.
        await SeedCoreAccountsAsync(userManager, context, configuration);
    }

    private static async Task MigrateLegacyRolesAsync(
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context)
    {
        var allRoles = await context.Roles.ToListAsync();
        var obsoleteRoles = allRoles
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && !ApplicationRoles.IsOfficialRole(r.Name))
            .ToList();

        if (obsoleteRoles.Count == 0)
        {
            return;
        }

        foreach (var legacyRole in obsoleteRoles)
        {
            var legacyName = legacyRole.Name!;
            var usersInLegacyRole = await userManager.GetUsersInRoleAsync(legacyName);

            foreach (var user in usersInLegacyRole)
            {
                var currentRoles = await userManager.GetRolesAsync(user);
                var hasOfficialRole = currentRoles.Any(ApplicationRoles.IsOfficialRole);

                if (!hasOfficialRole)
                {
                    if (string.Equals(legacyName, "Administrator", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(legacyName, "Admin", StringComparison.OrdinalIgnoreCase))
                    {
                        // Do not blindly promote old Admin accounts to SuperAdmin; assign Owner and flag for review.
                        await userManager.AddToRoleAsync(user, ApplicationRoles.Owner);
                        user.RequiresRoleReview = true;
                        await userManager.UpdateAsync(user);
                    }
                    else if (string.Equals(legacyName, "InventoryStaff", StringComparison.OrdinalIgnoreCase))
                    {
                        await userManager.AddToRoleAsync(user, ApplicationRoles.InventoryOfficer);
                    }
                    else if (string.Equals(legacyName, "Manager", StringComparison.OrdinalIgnoreCase))
                    {
                        await userManager.AddToRoleAsync(user, ApplicationRoles.BranchManager);
                        user.RequiresRoleReview = true;
                        await userManager.UpdateAsync(user);
                    }
                    else if (string.Equals(legacyName, "User", StringComparison.OrdinalIgnoreCase))
                    {
                        var isCustomerRecord = await context.Customers.AnyAsync(c => c.UserId == user.Id);
                        if (isCustomerRecord)
                        {
                            await userManager.AddToRoleAsync(user, ApplicationRoles.Customer);
                        }
                        else
                        {
                            user.RequiresRoleReview = true;
                            await userManager.UpdateAsync(user);
                        }
                    }
                    else
                    {
                        // Unknown or ambiguous legacy role (e.g., Staff, HrPayroll) -> flag for Super Admin review without elevating privileges.
                        user.RequiresRoleReview = true;
                        await userManager.UpdateAsync(user);
                    }
                }

                await userManager.RemoveFromRoleAsync(user, legacyName);
            }

            // Remove any RolePermissions linked to the obsolete role before deleting it.
            var legacyRolePermissions = await context.RolePermissions
                .Where(rp => rp.RoleId == legacyRole.Id)
                .ToListAsync();
            if (legacyRolePermissions.Count > 0)
            {
                context.RolePermissions.RemoveRange(legacyRolePermissions);
                await context.SaveChangesAsync();
            }

            // Delete obsolete role only after verifying no user-role links remain.
            var stillReferenced = await context.UserRoles.AnyAsync(ur => ur.RoleId == legacyRole.Id);
            if (!stillReferenced)
            {
                await roleManager.DeleteAsync(legacyRole);
            }
        }
    }

    private static async Task SeedPermissionsAsync(ApplicationDbContext context)
    {
        foreach (var (code, name, module) in BasePermissions)
        {
            if (!await context.Permissions.AnyAsync(p => p.Code == code))
            {
                context.Permissions.Add(new Permission { Code = code, Name = name, Module = module });
            }
        }

        await context.SaveChangesAsync();

        foreach (var rName in new[] { ApplicationRoles.SuperAdmin, ApplicationRoles.Owner })
        {
            var role = await context.Roles.FirstOrDefaultAsync(r => r.Name == rName);
            if (role is not null)
            {
                var allPermissionIds = await context.Permissions.Select(p => p.Id).ToListAsync();
                var alreadyLinked = await context.RolePermissions
                    .Where(rp => rp.RoleId == role.Id)
                    .Select(rp => rp.PermissionId)
                    .ToListAsync();

                foreach (var permissionId in allPermissionIds.Except(alreadyLinked))
                {
                    context.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
                }
            }
        }

        await context.SaveChangesAsync();
    }

    private static async Task SeedCoreAccountsAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext context,
        IConfiguration configuration)
    {
        var section = configuration.GetSection("SeedAdmin");
        var email = section["Email"];
        var password = section["Password"];

        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
        {
            if (await userManager.FindByEmailAsync(email) is null)
            {
                var ownerUser = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    FirstName = "System",
                    LastName = "Owner",
                    IsActive = true
                };

                var result = await userManager.CreateAsync(ownerUser, password);
                if (result.Succeeded)
                {
                    await userManager.AddToRoleAsync(ownerUser, ApplicationRoles.Owner);
                }
            }
        }

        // Ensure at least one authorized Super Admin account exists
        const string superAdminEmail = "superadmin@farmaciasanantonio.ph";
        var existingSuperAdmin = await userManager.FindByEmailAsync(superAdminEmail);
        if (existingSuperAdmin is null)
        {
            var superAdmin = new ApplicationUser
            {
                UserName = superAdminEmail,
                Email = superAdminEmail,
                EmailConfirmed = true,
                FirstName = "Super",
                LastName = "Admin",
                IsActive = true
            };

            var saResult = await userManager.CreateAsync(superAdmin, "SuperAdmin123!");
            if (saResult.Succeeded)
            {
                await userManager.AddToRoleAsync(superAdmin, ApplicationRoles.SuperAdmin);
            }
        }
        else if (!await userManager.IsInRoleAsync(existingSuperAdmin, ApplicationRoles.SuperAdmin))
        {
            await userManager.AddToRoleAsync(existingSuperAdmin, ApplicationRoles.SuperAdmin);
        }

        // Preserve Jerimie Anino as SuperAdmin
        const string jerimieEmail = "jerimieanino@gmail.com";
        var existingJerimie = await userManager.FindByEmailAsync(jerimieEmail);
        if (existingJerimie is null)
        {
            var jerimie = new ApplicationUser
            {
                UserName = jerimieEmail,
                Email = jerimieEmail,
                EmailConfirmed = true,
                FirstName = "Jerimie",
                LastName = "Anino",
                IsActive = true
            };

            var jResult = await userManager.CreateAsync(jerimie, "Admin123!");
            if (jResult.Succeeded)
            {
                await userManager.AddToRoleAsync(jerimie, ApplicationRoles.SuperAdmin);
            }
        }
        else if (!await userManager.IsInRoleAsync(existingJerimie, ApplicationRoles.SuperAdmin))
        {
            await userManager.AddToRoleAsync(existingJerimie, ApplicationRoles.SuperAdmin);
        }

        // Branch Manager account
        const string managerEmail = "manager.main@farmaciasanantonio.ph";
        if (await userManager.FindByEmailAsync(managerEmail) is null)
        {
            var mainBranch = await context.Branches.FirstOrDefaultAsync(b => b.Name.Contains("Main"));
            var manager = new ApplicationUser
            {
                UserName = managerEmail,
                Email = managerEmail,
                EmailConfirmed = true,
                FirstName = "Branch",
                LastName = "Manager",
                BranchId = mainBranch?.Id,
                IsActive = true
            };

            var mResult = await userManager.CreateAsync(manager, "Manager123!");
            if (mResult.Succeeded)
            {
                await userManager.AddToRoleAsync(manager, ApplicationRoles.BranchManager);
            }
        }

        // Pharmacist account
        const string pharmacistEmail = "pharmacist@farmaciasanantonio.ph";
        var existingPharmacist = await userManager.FindByEmailAsync(pharmacistEmail);
        if (existingPharmacist is null)
        {
            var mainBranch = await context.Branches.FirstOrDefaultAsync(b => b.Name.Contains("Main"));
            var pharmacist = new ApplicationUser
            {
                UserName = pharmacistEmail,
                Email = pharmacistEmail,
                EmailConfirmed = true,
                FirstName = "Licensed",
                LastName = "Pharmacist",
                BranchId = mainBranch?.Id,
                IsActive = true
            };

            var pResult = await userManager.CreateAsync(pharmacist, "Pharmacist123!");
            if (pResult.Succeeded)
            {
                await userManager.AddToRoleAsync(pharmacist, ApplicationRoles.Pharmacist);
            }
        }
        else if (!await userManager.IsInRoleAsync(existingPharmacist, ApplicationRoles.Pharmacist))
        {
            await userManager.AddToRoleAsync(existingPharmacist, ApplicationRoles.Pharmacist);
        }
    }
}
