using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Data;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Api;

public static class OrganizationAdminEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/organization").RequireAuthorization();
        api.MapGet("/members", async (ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var rows = await db.UserOrganizationMemberships.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .Join(db.Users, membership => membership.UserId, user => user.Id,
                    (membership, user) => new { membership.UserId, user.Username, user.FullName, membership.RoleCode, membership.IsActive, membership.IsDefault })
                .OrderBy(x => x.FullName).ToListAsync();
            return (IResult)Results.Ok(new { supportedRoles = OrganizationAccess.AssignableRoleCodes, members = rows.Select(x => new
            {
                x.UserId, x.Username, x.FullName, roleCode = OrganizationAccess.NormalizeRoleCode(x.RoleCode), x.IsActive, x.IsDefault
            }) });
        });

        api.MapPut("/members/{userId:int}", async (int userId, UpdateMemberRoleRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var roleCode = request.RoleCode?.Trim() ?? "";
            if (!OrganizationAccess.AssignableRoleCodes.Contains(roleCode, StringComparer.OrdinalIgnoreCase))
                return (IResult)Results.BadRequest(new { message = "نقش انتخاب‌شده پشتیبانی نمی‌شود." });
            var membership = await db.UserOrganizationMemberships.FirstOrDefaultAsync(x => x.UserId == userId && x.OrganizationId == organizationId);
            if (membership is null) return (IResult)Results.NotFound();
            var actorId = int.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var parsedActorId) ? parsedActorId : 0;
            if (userId == actorId && request.IsActive == false)
                return (IResult)Results.Conflict(new { message = "مدیر سازمان نمی‌تواند دسترسی حساب جاری خود را از این صفحه غیرفعال کند." });
            var normalizedNewRole = OrganizationAccess.NormalizeRoleCode(roleCode);
            var isRemovingAdmin = OrganizationAccess.NormalizeRoleCode(membership.RoleCode) == "OrgAdmin" && (normalizedNewRole != "OrgAdmin" || request.IsActive == false);
            if (isRemovingAdmin)
            {
                var activeAdmins = await db.UserOrganizationMemberships.Where(x => x.OrganizationId == organizationId && x.IsActive)
                    .Select(x => x.RoleCode).ToListAsync();
                if (activeAdmins.Count(x => OrganizationAccess.NormalizeRoleCode(x) == "OrgAdmin") <= 1)
                    return (IResult)Results.Conflict(new { message = "سازمان باید دست‌کم یک مدیر فعال داشته باشد." });
            }
            var previousRole = OrganizationAccess.NormalizeRoleCode(membership.RoleCode);
            membership.RoleCode = roleCode;
            if (request.IsActive.HasValue) membership.IsActive = request.IsActive.Value;
            var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("UserOrganizationMembership", membership.Id.ToString(), "RoleChanged",
                    principal.Identity?.Name ?? "unknown", JsonSerializer.Serialize(new { userId, previousRole, roleCode = normalizedNewRole, membership.IsActive }), organizationCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Ok(new { userId, roleCode = normalizedNewRole, membership.IsActive });
        });
        return endpoints;
    }
}

public sealed record UpdateMemberRoleRequest(string RoleCode, bool? IsActive = null);
