using FarmaciaSmart.Web.Models.ViewModels.Home;

namespace FarmaciaSmart.Web.Services.Interfaces;

public interface IStaffHomeService
{
    Task<StaffHomeViewModel> GetSummaryAsync(
        bool isOwner, bool isCashier, bool isInventoryOfficer, bool isPharmacist,
        int? branchId, bool isBranchManager = false, bool isSuperAdmin = false, CancellationToken cancellationToken = default);
}
