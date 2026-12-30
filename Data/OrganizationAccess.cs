using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Data;

public static class OrganizationAccess
{
    public static readonly string[] AssignableRoleCodes =
    [
        "OrgAdmin", "ProcurementManager", "ProcurementExpert", "TechnicalReviewer",
        "FinanceManager", "Auditor", "SupplierAdmin", "SupplierUser", "ReadOnly"
    ];

    public static async Task<int?> GetDefaultOrganizationIdAsync(ClaimsPrincipal principal, AppDb db)
    {
        var userIdText = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(userIdText, out var userId)) return null;

        return await db.UserOrganizationMemberships
            .Where(x => x.UserId == userId && x.IsActive && x.IsDefault)
            .Join(db.Organizations.Where(x => x.IsActive), membership => membership.OrganizationId,
                organization => organization.Id, (membership, organization) => (int?)organization.Id)
            .FirstOrDefaultAsync();
    }

    public static Task<string?> GetOrganizationCodeAsync(int organizationId, AppDb db) =>
        db.Organizations.Where(x => x.Id == organizationId && x.IsActive)
            .Select(x => x.Code).FirstOrDefaultAsync();

    public static async Task<bool> HasAnyRoleAsync(ClaimsPrincipal principal, AppDb db, params string[] allowedRoles)
    {
        var userIdText = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var organizationId = await GetDefaultOrganizationIdAsync(principal, db);
        if (!int.TryParse(userIdText, out var userId) || organizationId is null) return false;

        var roleCode = await db.UserOrganizationMemberships
            .Where(x => x.UserId == userId && x.OrganizationId == organizationId && x.IsActive)
            .Select(x => x.RoleCode).SingleOrDefaultAsync();
        if (roleCode is null) return false;
        var normalized = NormalizeRoleCode(roleCode);
        return allowedRoles.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    public static string NormalizeRoleCode(string roleCode)
    {
        var value = roleCode.Trim();
        if (value.Equals("OrgAdmin", StringComparison.OrdinalIgnoreCase) || value.Contains("مدیر سامانه")) return "OrgAdmin";
        if (value.Equals("ProcurementManager", StringComparison.OrdinalIgnoreCase) || value.Contains("مدیر خرید") || value.Contains("مدیر بازرگانی")) return "ProcurementManager";
        if (value.Equals("ProcurementExpert", StringComparison.OrdinalIgnoreCase) || value.Contains("کارشناس خرید") || value.Contains("کارشناس بازرگانی")) return "ProcurementExpert";
        if (value.Equals("TechnicalReviewer", StringComparison.OrdinalIgnoreCase) || value.Contains("بازبین فنی") || value.Contains("ناظر فنی")) return "TechnicalReviewer";
        if (value.Equals("FinanceManager", StringComparison.OrdinalIgnoreCase) || value.Contains("مدیر مالی") || value.Contains("کارشناس مالی")) return "FinanceManager";
        if (value.Equals("Auditor", StringComparison.OrdinalIgnoreCase) || value.Contains("حسابرس")) return "Auditor";
        if (value.Equals("SupplierAdmin", StringComparison.OrdinalIgnoreCase) || value.Contains("مدیر تأمین‌کننده")) return "SupplierAdmin";
        if (value.Equals("SupplierUser", StringComparison.OrdinalIgnoreCase) || value.Contains("کاربر تأمین‌کننده")) return "SupplierUser";
        if (value.Equals("ReadOnly", StringComparison.OrdinalIgnoreCase) || value.Contains("فقط مشاهده")) return "ReadOnly";
        return "ReadOnly";
    }

    public static Task ExecuteInTransactionAsync(AppDb db, Func<Task> operation)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await operation();
            await transaction.CommitAsync();
        });
    }

    public static AuditEvent CreateAuditEvent(string entityType, string entityId,
        string action, string actor, string? detailsJson = null, string? organizationCode = null) => new()
    {
        EntityType = entityType,
        EntityId = entityId,
        Action = action,
        Actor = actor,
        OrganizationCode = organizationCode,
        DetailsJson = detailsJson,
        OccurredAt = DateTime.UtcNow
    };
}
