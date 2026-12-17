using Microsoft.AspNetCore.Identity;

namespace FarmaciaSmart.Web.Models.Entities;

public class ApplicationUser : IdentityUser
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Flagged when an account was migrated from a legacy role and awaits Super Admin confirmation.</summary>
    public bool RequiresRoleReview { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Home branch for branch-scoped staff. Null for customers and branch-unrestricted admins.</summary>
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }
}
