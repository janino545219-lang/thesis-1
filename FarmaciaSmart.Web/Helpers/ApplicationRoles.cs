namespace FarmaciaSmart.Web.Helpers;

/// <summary>
/// The seven official Farmacia Smart use-case roles.
/// Internal role identifiers are paired with human-readable display names via <see cref="GetDisplayName"/>.
/// </summary>
public static class ApplicationRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Owner = "Owner";
    public const string BranchManager = "BranchManager";
    public const string InventoryOfficer = "InventoryOfficer";
    public const string Pharmacist = "Pharmacist";
    public const string Cashier = "Cashier";
    public const string Customer = "Customer";

    public const string OwnerOrSuper = $"{SuperAdmin},{Owner}";

    public static readonly string[] StaffRoles =
    [
        SuperAdmin, Owner, BranchManager, InventoryOfficer, Pharmacist, Cashier
    ];

    public static readonly string[] All = [.. StaffRoles, Customer];

    public static string GetDisplayName(string? role) => role switch
    {
        SuperAdmin => "Super Admin",
        Owner => "Owner (Operations Manager)",
        BranchManager => "Branch Manager",
        InventoryOfficer => "Inventory Officer",
        Pharmacist => "Pharmacist",
        Cashier => "Cashier",
        Customer => "Customer",
        _ => string.IsNullOrWhiteSpace(role) ? "Unassigned (Needs Review)" : role
    };

    public static bool IsOfficialRole(string? role) =>
        !string.IsNullOrWhiteSpace(role) && All.Contains(role, StringComparer.Ordinal);
}
