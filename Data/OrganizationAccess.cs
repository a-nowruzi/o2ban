using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Data;

public static class OrganizationAccess
{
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
