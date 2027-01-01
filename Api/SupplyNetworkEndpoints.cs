using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Data;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Api;

public static class SupplyNetworkEndpoints
{
    private static readonly string[] ProcurementWriters = ["OrgAdmin", "ProcurementManager", "ProcurementExpert"];

    public static IEndpointRouteBuilder MapSupplyNetworkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").RequireAuthorization();
        api.MapGet("/supplier-product-capabilities", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var rows = await db.SupplierProductCapabilities.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderByDescending(x => x.ReportedAt).Take(1000).ToListAsync();
            var supplierIds = rows.Select(x => x.SupplierId).Distinct().ToArray();
            var productIds = rows.Select(x => x.ProductId).Distinct().ToArray();
            var suppliers = await db.Suppliers.AsNoTracking().Where(x => supplierIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            var products = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.Name, x.Unit });
            return (IResult)Results.Ok(rows.Select(x => new
            {
                x.Id, x.SupplierId, supplierName = suppliers.GetValueOrDefault(x.SupplierId), x.ProductId,
                productName = products.GetValueOrDefault(x.ProductId)?.Name, productUnit = products.GetValueOrDefault(x.ProductId)?.Unit,
                x.AvailableQuantity, x.Unit, x.LeadTimeDays, x.SourceReference, x.Status, x.ReportedBy, x.ReportedAt,
                x.ReviewedBy, x.ReviewedAt, x.ReviewScope
            }));
        });

        api.MapPost("/supplier-product-capabilities", async (CreateSupplierProductCapabilityRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, ProcurementWriters)) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            if (request.SupplierId <= 0 || request.ProductId <= 0 || request.AvailableQuantity < 0 ||
                decimal.Round(request.AvailableQuantity, 2) != request.AvailableQuantity || request.LeadTimeDays is < 1 or > 3650 ||
                string.IsNullOrWhiteSpace(request.Unit) || string.IsNullOrWhiteSpace(request.SourceReference) || request.SourceReference.Trim().Length > 500)
                return (IResult)Results.BadRequest(new { message = "مقدار ظرفیت، زمان تحویل و مرجع گزارش معتبر نیست." });
            var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.ProductId);
            if (product is null || !await db.Suppliers.AnyAsync(x => x.Id == request.SupplierId))
                return (IResult)Results.BadRequest(new { message = "تأمین‌کننده یا کالای انتخاب‌شده وجود ندارد." });
            if (!string.Equals(product.Unit.Trim(), request.Unit.Trim(), StringComparison.OrdinalIgnoreCase))
                return (IResult)Results.BadRequest(new { message = $"واحد ظرفیت باید با واحد کاتالوگ کالا ({product.Unit}) یکسان باشد." });

            var actor = principal.Identity?.Name ?? "unknown";
            var row = new SupplierProductCapability
            {
                OrganizationId = organizationId.Value, SupplierId = request.SupplierId, ProductId = request.ProductId,
                AvailableQuantity = request.AvailableQuantity, Unit = product.Unit, LeadTimeDays = request.LeadTimeDays,
                SourceReference = request.SourceReference.Trim(), Status = "Declared", ReportedBy = actor,
                ReportedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow
            };
            var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.SupplierProductCapabilities.Add(row);
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("SupplierProductCapability", row.Id.ToString(), "Reported", actor,
                    JsonSerializer.Serialize(new { row.SupplierId, row.ProductId, row.AvailableQuantity, row.Unit, row.LeadTimeDays, row.SourceReference }), organizationCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/supplier-product-capabilities/{row.Id}", new { row.Id, row.Status, row.ReportedAt });
        });

        api.MapPost("/supplier-product-capabilities/{id:int}/review", async (int id, ReviewSupplierProductCapabilityRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "TechnicalReviewer", "Auditor")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var row = await db.SupplierProductCapabilities.FirstOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId);
            if (row is null) return (IResult)Results.NotFound();
            if (string.Equals(row.ReportedBy, principal.Identity?.Name, StringComparison.OrdinalIgnoreCase)) return (IResult)Results.Forbid();
            if (request.Decision is not ("VerifiedByBuyer" or "Rejected") || string.IsNullOrWhiteSpace(request.Scope) || request.Scope.Trim().Length > 500)
                return (IResult)Results.BadRequest(new { message = "تصمیم و محدودهٔ دقیق بازبینی معتبر الزامی است." });
            row.Status = request.Decision;
            row.ReviewedBy = principal.Identity?.Name ?? "unknown";
            row.ReviewedAt = DateTime.UtcNow;
            row.ReviewScope = request.Scope.Trim();
            var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("SupplierProductCapability", row.Id.ToString(), "Reviewed", row.ReviewedBy,
                    JsonSerializer.Serialize(new { row.Status, row.ReviewScope }), organizationCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Ok(new { row.Id, row.Status, row.ReviewedBy, row.ReviewedAt, row.ReviewScope });
        });

        api.MapGet("/inventory-snapshots", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var latest = await db.InventorySnapshots.AsNoTracking().Where(x => x.OrganizationId == organizationId &&
                !db.InventorySnapshots.Any(newer => newer.OrganizationId == organizationId && newer.SupplierId == x.SupplierId &&
                    newer.ProductId == x.ProductId && (newer.ReportedAt > x.ReportedAt ||
                        (newer.ReportedAt == x.ReportedAt && newer.Id > x.Id))))
                .OrderByDescending(x => x.ReportedAt).ToListAsync();
            var supplierIds = latest.Select(x => x.SupplierId).Distinct().ToArray();
            var productIds = latest.Select(x => x.ProductId).Distinct().ToArray();
            var suppliers = await db.Suppliers.AsNoTracking().Where(x => supplierIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            var products = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            return (IResult)Results.Ok(latest.Select(x => new
            {
                x.Id, x.SupplierId, supplierName = suppliers.GetValueOrDefault(x.SupplierId),
                x.ProductId, productName = products.GetValueOrDefault(x.ProductId),
                x.QuantityOnHand, x.QuantityReserved, x.QuantityBlocked, x.AvailableQuantity,
                x.ReportedAt, ageDays = Math.Max(0, (int)(DateTime.UtcNow - x.ReportedAt).TotalDays),
                x.SourceType, x.SourceReference, x.VerificationStatus, x.ReportedBy
            }));
        });

        api.MapPost("/inventory-snapshots", async (CreateInventorySnapshotRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, ProcurementWriters)) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            if (request.SupplierId <= 0 || request.ProductId <= 0 || request.QuantityOnHand < 0 || request.QuantityReserved < 0 ||
                decimal.Round(request.QuantityOnHand, 2) != request.QuantityOnHand || decimal.Round(request.QuantityReserved, 2) != request.QuantityReserved || decimal.Round(request.QuantityBlocked, 2) != request.QuantityBlocked ||
                request.QuantityBlocked < 0 || request.QuantityReserved + request.QuantityBlocked > request.QuantityOnHand ||
                request.ReportedAt == default || request.ReportedAt > DateTime.UtcNow.AddMinutes(5) ||
                !new[] { "SupplierReported", "PhoneConfirmed", "DocumentChecked", "SiteInspection" }.Contains(request.SourceType) ||
                string.IsNullOrWhiteSpace(request.SourceReference) || request.SourceReference.Trim().Length > 500)
                return (IResult)Results.BadRequest(new { message = "مقدار موجودی، تاریخ، منبع و مرجع گزارش معتبر نیست." });
            if (!await db.Suppliers.AnyAsync(x => x.Id == request.SupplierId) || !await db.Products.AnyAsync(x => x.Id == request.ProductId))
                return (IResult)Results.BadRequest(new { message = "کالا یا تأمین‌کننده انتخاب‌شده وجود ندارد." });

            var snapshot = new InventorySnapshot
            {
                OrganizationId = organizationId.Value, SupplierId = request.SupplierId, ProductId = request.ProductId,
                QuantityOnHand = request.QuantityOnHand, QuantityReserved = request.QuantityReserved,
                QuantityBlocked = request.QuantityBlocked, ReportedAt = request.ReportedAt,
                SourceType = request.SourceType, SourceReference = request.SourceReference.Trim(),
                VerificationStatus = "Declared", ReportedBy = principal.Identity?.Name ?? "unknown", CreatedAt = DateTime.UtcNow
            };
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.InventorySnapshots.Add(snapshot);
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("InventorySnapshot", snapshot.Id.ToString(), "Reported", snapshot.ReportedBy,
                    JsonSerializer.Serialize(new { snapshot.SupplierId, snapshot.ProductId, snapshot.AvailableQuantity, snapshot.ReportedAt, snapshot.SourceType }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/inventory-snapshots/{snapshot.Id}", new { snapshot.Id, snapshot.VerificationStatus, snapshot.AvailableQuantity });
        });

        api.MapGet("/supplier-relationships", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var rows = await db.SupplierRelationships.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderByDescending(x => x.CreatedAt).Take(1000).ToListAsync();
            var ids = rows.SelectMany(x => new[] { x.FromSupplierId, x.ToSupplierId }).Distinct().ToArray();
            var names = await db.Suppliers.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            return (IResult)Results.Ok(rows.Select(x => new
            {
                x.Id, x.FromSupplierId, fromSupplierName = names.GetValueOrDefault(x.FromSupplierId),
                x.ToSupplierId, toSupplierName = names.GetValueOrDefault(x.ToSupplierId),
                x.ProductId, x.RelationshipType, x.SourceType, x.SourceReference, x.ConfidencePercent,
                x.Status, x.ReviewScope, x.ReviewedBy, x.ReviewedAt, x.ValidUntil, x.CreatedBy, x.CreatedAt
            }));
        });

        api.MapPost("/supplier-relationships", async (CreateSupplierRelationshipRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, ProcurementWriters)) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var types = new[] { "UpstreamSupplier", "Manufacturer", "Distributor", "Customer", "Subcontractor" };
            if (request.FromSupplierId <= 0 || request.ToSupplierId <= 0 || request.FromSupplierId == request.ToSupplierId ||
                !types.Contains(request.RelationshipType) || request.ConfidencePercent is < 0 or > 100 ||
                string.IsNullOrWhiteSpace(request.SourceReference) || request.SourceReference.Trim().Length > 500 ||
                (request.ValidUntil.HasValue && request.ValidUntil <= DateTime.UtcNow))
                return (IResult)Results.BadRequest(new { message = "نوع رابطه، منبع، درجه اطمینان یا بازه اعتبار معتبر نیست." });
            var supplierCount = await db.Suppliers.CountAsync(x => x.Id == request.FromSupplierId || x.Id == request.ToSupplierId);
            if (supplierCount != 2) return (IResult)Results.BadRequest(new { message = "هر دو تأمین‌کننده باید در شبکه ثبت شده باشند." });
            if (request.ProductId.HasValue && !await db.Products.AnyAsync(x => x.Id == request.ProductId.Value))
                return (IResult)Results.BadRequest(new { message = "کالای مرتبط پیدا نشد." });

            var relationship = new SupplierRelationship
            {
                OrganizationId = organizationId.Value, FromSupplierId = request.FromSupplierId, ToSupplierId = request.ToSupplierId,
                ProductId = request.ProductId, RelationshipType = request.RelationshipType, SourceType = "BuyerReported",
                SourceReference = request.SourceReference.Trim(), ConfidencePercent = request.ConfidencePercent,
                Status = "Declared", ValidUntil = request.ValidUntil, CreatedBy = principal.Identity?.Name ?? "unknown", CreatedAt = DateTime.UtcNow
            };
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.SupplierRelationships.Add(relationship);
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("SupplierRelationship", relationship.Id.ToString(), "Declared", relationship.CreatedBy,
                    JsonSerializer.Serialize(new { relationship.FromSupplierId, relationship.ToSupplierId, relationship.ProductId, relationship.SourceReference }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/supplier-relationships/{relationship.Id}", new { relationship.Id, relationship.Status });
        });

        api.MapPost("/supplier-relationships/{id:int}/review", async (int id, ReviewSupplierRelationshipRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "TechnicalReviewer", "Auditor")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var row = await db.SupplierRelationships.FirstOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId);
            if (row is null) return (IResult)Results.NotFound();
            if (string.Equals(row.CreatedBy, principal.Identity?.Name, StringComparison.OrdinalIgnoreCase))
                return (IResult)Results.Forbid();
            if (!new[] { "VerifiedByBuyer", "Disputed", "Rejected" }.Contains(request.Decision) || string.IsNullOrWhiteSpace(request.Scope) || request.Scope.Trim().Length > 500)
                return (IResult)Results.BadRequest(new { message = "تصمیم و محدوده بررسی معتبر الزامی است." });
            row.Status = request.Decision;
            row.ReviewScope = request.Scope.Trim();
            row.ReviewedBy = principal.Identity?.Name ?? "unknown";
            row.ReviewedAt = DateTime.UtcNow;
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("SupplierRelationship", row.Id.ToString(), "Reviewed", row.ReviewedBy,
                    JsonSerializer.Serialize(new { row.Status, row.ReviewScope }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Ok(new { row.Id, row.Status, row.ReviewedBy, row.ReviewedAt });
        });

        return endpoints;
    }
}

public sealed record CreateInventorySnapshotRequest(int SupplierId, int ProductId, decimal QuantityOnHand,
    decimal QuantityReserved, decimal QuantityBlocked, DateTime ReportedAt, string SourceType, string SourceReference);
public sealed record CreateSupplierProductCapabilityRequest(int SupplierId, int ProductId, decimal AvailableQuantity,
    string Unit, int LeadTimeDays, string SourceReference);
public sealed record ReviewSupplierProductCapabilityRequest(string Decision, string Scope);
public sealed record CreateSupplierRelationshipRequest(int FromSupplierId, int ToSupplierId, int? ProductId,
    string RelationshipType, string SourceReference, int ConfidencePercent = 50, DateTime? ValidUntil = null);
public sealed record ReviewSupplierRelationshipRequest(string Decision, string Scope);
