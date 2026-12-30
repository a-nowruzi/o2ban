using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Data;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Api;

public static class ProcurementLifecycleEndpoints
{
    private static readonly string[] ProcurementWriters = ["OrgAdmin", "ProcurementManager", "ProcurementExpert"];
    private const decimal MaximumDatabaseDecimal = 9999999999999999.99m;

    public static IEndpointRouteBuilder MapProcurementLifecycleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").RequireAuthorization();

        api.MapGet("/orders", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var orders = await db.PurchaseOrders.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderByDescending(x => x.CreatedAt).Take(500).ToListAsync();
            var ids = orders.Select(x => x.Id).ToArray();
            var receipts = await db.DeliveryReceipts.AsNoTracking().Where(x => x.OrganizationId == organizationId && ids.Contains(x.PurchaseOrderId))
                .OrderByDescending(x => x.ReceivedAt).ToListAsync();
            var invoices = await db.PurchaseInvoices.AsNoTracking().Where(x => x.OrganizationId == organizationId && ids.Contains(x.PurchaseOrderId))
                .OrderByDescending(x => x.InvoiceDate).ToListAsync();
            var supplierIds = orders.Select(x => x.SupplierId).Distinct().ToArray();
            var suppliers = await db.Suppliers.AsNoTracking().Where(x => supplierIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            return (IResult)Results.Ok(orders.Select(order => new
            {
                order.Id, order.Code, order.RequirementId, order.RfqId, order.OfferId, order.SupplierId,
                supplierName = suppliers.GetValueOrDefault(order.SupplierId), order.Quantity, order.Unit,
                order.UnitPrice, order.Currency, order.ExpectedDeliveryAt, order.Status, order.SelectionReason,
                order.CreatedBy, order.CreatedAt,
                deliveries = receipts.Where(x => x.PurchaseOrderId == order.Id),
                invoices = invoices.Where(x => x.PurchaseOrderId == order.Id)
            }));
        });

        api.MapGet("/supplier-performance", async (ClaimsPrincipal principal, AppDb db) =>
        {
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var orders = await db.PurchaseOrders.AsNoTracking().Where(x => x.OrganizationId == organizationId).ToListAsync();
            var orderIds = orders.Select(x => x.Id).ToArray();
            var receipts = await db.DeliveryReceipts.AsNoTracking().Where(x => x.OrganizationId == organizationId && orderIds.Contains(x.PurchaseOrderId)).ToListAsync();
            var invoices = await db.PurchaseInvoices.AsNoTracking().Where(x => x.OrganizationId == organizationId && orderIds.Contains(x.PurchaseOrderId)).ToListAsync();
            var invitations = await db.RfqInvitations.AsNoTracking().Where(x => x.OrganizationId == organizationId).ToListAsync();
            var supplierIds = orders.Select(x => x.SupplierId).Concat(invitations.Select(x => x.SupplierId)).Distinct().ToArray();
            var suppliers = await db.Suppliers.AsNoTracking().Where(x => supplierIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);
            var result = supplierIds.Select(supplierId =>
            {
                var supplierOrders = orders.Where(x => x.SupplierId == supplierId).ToList();
                var completed = supplierOrders.Select(order => new
                    {
                        Order = order,
                        Accepted = receipts.Where(x => x.PurchaseOrderId == order.Id).Sum(x => x.AcceptedQuantity),
                        AcceptedAt = receipts.Where(x => x.PurchaseOrderId == order.Id && x.AcceptedQuantity > 0).Select(x => (DateTime?)x.ReceivedAt).Max()
                    })
                    .Where(x => x.Accepted >= x.Order.Quantity && x.AcceptedAt.HasValue).ToList();
                var dueOrders = completed.Where(x => x.Order.ExpectedDeliveryAt.HasValue).ToList();
                var supplierInvitations = invitations.Where(x => x.SupplierId == supplierId).ToList();
                var supplierOrderIds = supplierOrders.Select(x => x.Id).ToArray();
                return new
                {
                    supplierId,
                    supplierName = suppliers.GetValueOrDefault(supplierId),
                    orderCount = supplierOrders.Count,
                    completedOrders = completed.Count,
                    acceptedQuantity = supplierOrders.Sum(order => receipts.Where(x => x.PurchaseOrderId == order.Id).Sum(x => x.AcceptedQuantity)),
                    acceptedPurchaseValue = supplierOrders.Sum(order => receipts.Where(x => x.PurchaseOrderId == order.Id).Sum(x => x.AcceptedQuantity) * order.UnitPrice),
                    onTimeCompletedOrders = dueOrders.Count(x => x.AcceptedAt!.Value <= x.Order.ExpectedDeliveryAt!.Value),
                    onTimeRate = dueOrders.Count == 0 ? (decimal?)null : Math.Round(dueOrders.Count(x => x.AcceptedAt!.Value <= x.Order.ExpectedDeliveryAt!.Value) * 100m / dueOrders.Count, 1),
                    averageOrderToAcceptedDays = completed.Count == 0 ? (double?)null : Math.Round(completed.Average(x => (x.AcceptedAt!.Value - x.Order.CreatedAt).TotalDays), 1),
                    rfqInvitations = supplierInvitations.Count,
                    rfqResponses = supplierInvitations.Count(x => x.Status == "Responded"),
                    invoiceMismatches = invoices.Count(x => supplierOrderIds.Contains(x.PurchaseOrderId) && x.MatchStatus == "Mismatch")
                };
            }).OrderByDescending(x => x.orderCount).ToList();
            return (IResult)Results.Ok(new { scope = "OrganizationObservedTransactions", supplierCount = result.Count, suppliers = result });
        });

        api.MapPost("/orders", async (CreatePurchaseOrderRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, ProcurementWriters)) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            if (request.OfferId <= 0 || request.Quantity <= 0 || request.Quantity > MaximumDatabaseDecimal || !HasTwoDecimalPlaces(request.Quantity) ||
                string.IsNullOrWhiteSpace(request.SelectionReason) || request.SelectionReason.Trim().Length < 10 || request.SelectionReason.Trim().Length > 2000 ||
                (request.ExpectedDeliveryAt.HasValue && request.ExpectedDeliveryAt.Value.Date < DateTime.UtcNow.Date))
                return (IResult)Results.BadRequest(new { message = "پیشنهاد، مقدار سفارش و دلیل انتخاب معتبر الزامی است." });

            var offer = await db.Offers.FirstOrDefaultAsync(x => x.Id == request.OfferId && x.OrganizationId == organizationId);
            if (offer is null || offer.RfqId is null || offer.SupplierId is null)
                return (IResult)Results.BadRequest(new { message = "پیشنهاد به RFQ یا تأمین‌کنندهٔ شناسه‌دار متصل نیست؛ آن را بررسی و دوباره ثبت کنید." });
            if (offer.ValidUntil <= DateTime.UtcNow || offer.TechnicalFit == "عدم تطابق")
                return (IResult)Results.BadRequest(new { message = "پیشنهاد منقضی یا از نظر فنی مردود است." });
            var rfq = await db.Rfqs.FirstOrDefaultAsync(x => x.Id == offer.RfqId && x.OrganizationId == organizationId && x.RequirementId != null);
            if (rfq?.RequirementId is null)
                return (IResult)Results.BadRequest(new { message = "RFQ به درخواست خرید مشخص و معتبر وصل نیست." });
            var requirement = await db.Requirements.FirstOrDefaultAsync(x => x.Id == rfq.RequirementId && x.OrganizationId == organizationId);
            if (requirement is null) return (IResult)Results.BadRequest(new { message = "درخواست خرید مرتبط پیدا نشد." });
            if (request.Quantity > offer.Quantity)
                return (IResult)Results.BadRequest(new { message = "مقدار سفارش از مقدار پیشنهاد بیشتر است." });

            var alreadyOrdered = await db.PurchaseOrders.Where(x => x.OrganizationId == organizationId && x.OfferId == offer.Id)
                .SumAsync(x => (decimal?)x.Quantity) ?? 0m;
            if (alreadyOrdered + request.Quantity > offer.Quantity)
                return (IResult)Results.Conflict(new { message = "مقدار سفارش تجمعی از ظرفیت پیشنهاد بیشتر می‌شود." });

            var order = new PurchaseOrder
            {
                OrganizationId = organizationId.Value, RequirementId = requirement.Id, RfqId = rfq.Id,
                OfferId = offer.Id, SupplierId = offer.SupplierId.Value,
                Code = $"PO-{DateTime.UtcNow:yyMMddHHmmss}-{Guid.NewGuid():N}".ToUpperInvariant(),
                Quantity = request.Quantity, Unit = offer.Unit, UnitPrice = offer.UnitPrice, Currency = "IRR",
                ExpectedDeliveryAt = request.ExpectedDeliveryAt, Status = "Issued",
                SelectionReason = request.SelectionReason.Trim(), CreatedBy = principal.Identity?.Name ?? "unknown",
                CreatedAt = DateTime.UtcNow
            };
            var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.PurchaseOrders.Add(order);
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("PurchaseOrder", order.Id.ToString(), "Issued", order.CreatedBy,
                    JsonSerializer.Serialize(new { order.OfferId, order.SupplierId, order.Quantity, order.UnitPrice, order.SelectionReason }), organizationCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/orders/{order.Id}", new { order.Id, order.Code, order.Status });
        });

        api.MapPost("/orders/{id:int}/deliveries", async (int id, CreateDeliveryReceiptRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, ProcurementWriters)) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var order = await db.PurchaseOrders.FirstOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId);
            if (order is null) return (IResult)Results.NotFound();
            if (request.DeliveredQuantity <= 0 || request.DeliveredQuantity > MaximumDatabaseDecimal || !HasTwoDecimalPlaces(request.DeliveredQuantity) ||
                request.ReceivedAt == default || request.ReceivedAt > DateTime.UtcNow.AddMinutes(5) || request.ReceivedAt < order.CreatedAt ||
                (request.Reference?.Length ?? 0) > 180 || (request.Notes?.Length ?? 0) > 2000)
                return (IResult)Results.BadRequest(new { message = "مقدار، تاریخ و مشخصات رسید تحویل معتبر نیست." });
            var acceptedSoFar = await db.DeliveryReceipts.Where(x => x.OrganizationId == organizationId && x.PurchaseOrderId == id)
                .SumAsync(x => (decimal?)x.AcceptedQuantity) ?? 0m;
            var pendingInspection = await db.DeliveryReceipts.Where(x => x.OrganizationId == organizationId && x.PurchaseOrderId == id && x.InspectionStatus == "PendingInspection")
                .SumAsync(x => (decimal?)x.DeliveredQuantity) ?? 0m;
            if (acceptedSoFar + pendingInspection + request.DeliveredQuantity > order.Quantity)
                return (IResult)Results.Conflict(new { message = "مقدار تحویلِ پذیرفته‌شده و در انتظار بازرسی از مقدار سفارش بیشتر می‌شود." });

            var receipt = new DeliveryReceipt
            {
                OrganizationId = organizationId.Value, PurchaseOrderId = order.Id,
                Reference = request.Reference?.Trim() ?? "", DeliveredQuantity = request.DeliveredQuantity,
                InspectionStatus = "PendingInspection", ReceivedAt = request.ReceivedAt,
                Notes = request.Notes?.Trim() ?? "", RecordedBy = principal.Identity?.Name ?? "unknown", CreatedAt = DateTime.UtcNow
            };
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.DeliveryReceipts.Add(receipt);
                order.Status = acceptedSoFar + pendingInspection + request.DeliveredQuantity >= order.Quantity ? "PendingInspection" : "PartiallyDelivered";
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("DeliveryReceipt", receipt.Id.ToString(), "Recorded", receipt.RecordedBy,
                    JsonSerializer.Serialize(new { receipt.PurchaseOrderId, receipt.DeliveredQuantity, receipt.Reference }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/deliveries/{receipt.Id}", receipt);
        });

        api.MapPost("/deliveries/{id:int}/inspection", async (int id, InspectDeliveryRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "TechnicalReviewer")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var receipt = await db.DeliveryReceipts.FirstOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId);
            if (receipt is null) return (IResult)Results.NotFound();
            if (receipt.InspectionStatus != "PendingInspection") return (IResult)Results.Conflict(new { message = "این رسید قبلاً تعیین تکلیف شده است." });
            if (request.AcceptedQuantity < 0 || request.RejectedQuantity < 0 || request.AcceptedQuantity > MaximumDatabaseDecimal || request.RejectedQuantity > MaximumDatabaseDecimal ||
                !HasTwoDecimalPlaces(request.AcceptedQuantity) || !HasTwoDecimalPlaces(request.RejectedQuantity) || request.AcceptedQuantity + request.RejectedQuantity != receipt.DeliveredQuantity)
                return (IResult)Results.BadRequest(new { message = "مقدار پذیرفته و مردود باید جمعاً برابر مقدار تحویل‌شده باشد." });

            var order = await db.PurchaseOrders.FirstAsync(x => x.Id == receipt.PurchaseOrderId && x.OrganizationId == organizationId);
            var offer = await db.Offers.FirstAsync(x => x.Id == order.OfferId);
            receipt.AcceptedQuantity = request.AcceptedQuantity;
            receipt.RejectedQuantity = request.RejectedQuantity;
            receipt.InspectionStatus = request.AcceptedQuantity == 0 ? "Rejected" : request.RejectedQuantity == 0 ? "Accepted" : "PartiallyAccepted";
            var acceptedOtherReceipts = await db.DeliveryReceipts.Where(x => x.PurchaseOrderId == order.Id && x.OrganizationId == organizationId && x.Id != receipt.Id)
                .SumAsync(x => (decimal?)x.AcceptedQuantity) ?? 0m;
            var pendingOtherReceipts = await db.DeliveryReceipts.Where(x => x.PurchaseOrderId == order.Id && x.OrganizationId == organizationId && x.Id != receipt.Id && x.InspectionStatus == "PendingInspection")
                .SumAsync(x => (decimal?)x.DeliveredQuantity) ?? 0m;
            order.Status = acceptedOtherReceipts + receipt.AcceptedQuantity + pendingOtherReceipts >= order.Quantity
                ? (pendingOtherReceipts > 0 ? "PendingInspection" : "Delivered")
                : (acceptedOtherReceipts + receipt.AcceptedQuantity > 0 ? "PartiallyDelivered" : "RequiresReplacement");
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                if (receipt.AcceptedQuantity > 0)
                    db.PurchaseHistory.Add(new PurchaseHistory
                    {
                        OrganizationId = organizationId.Value, ProductId = offer.ProductId, SupplierId = order.SupplierId,
                        UnitPrice = order.UnitPrice, Quantity = receipt.AcceptedQuantity, Unit = order.Unit, Currency = order.Currency,
                        PurchasedAt = receipt.ReceivedAt, ConfirmationReference = receipt.Reference,
                        ConfirmedBy = principal.Identity?.Name ?? "unknown", ConfirmedAt = DateTime.UtcNow,
                        PurchaseOrderId = order.Id, DeliveryReceiptId = receipt.Id
                    });
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("DeliveryReceipt", receipt.Id.ToString(), "Inspected", principal.Identity?.Name ?? "unknown",
                    JsonSerializer.Serialize(new { receipt.AcceptedQuantity, receipt.RejectedQuantity, receipt.InspectionStatus }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Ok(new { receipt.Id, receipt.InspectionStatus, receipt.AcceptedQuantity, receipt.RejectedQuantity });
        });

        api.MapPost("/orders/{id:int}/invoices", async (int id, CreatePurchaseInvoiceRequest request, ClaimsPrincipal principal, AppDb db) =>
        {
            if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "FinanceManager")) return (IResult)Results.Forbid();
            var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
            if (organizationId is null) return (IResult)Results.Forbid();
            var order = await db.PurchaseOrders.FirstOrDefaultAsync(x => x.Id == id && x.OrganizationId == organizationId);
            var receipt = await db.DeliveryReceipts.FirstOrDefaultAsync(x => x.Id == request.DeliveryReceiptId && x.PurchaseOrderId == id && x.OrganizationId == organizationId);
            if (order is null || receipt is null) return (IResult)Results.NotFound();
            if (receipt.InspectionStatus is not ("Accepted" or "PartiallyAccepted") || receipt.AcceptedQuantity <= 0)
                return (IResult)Results.BadRequest(new { message = "فاکتور فقط پس از پذیرش بخشی از تحویل قابل تطبیق است." });
            if (string.IsNullOrWhiteSpace(request.InvoiceNumber) || request.InvoiceNumber.Trim().Length > 120 || request.NetAmount < 0 || request.TaxAmount < 0 ||
                request.NetAmount > MaximumDatabaseDecimal || request.TaxAmount > MaximumDatabaseDecimal || request.NetAmount + request.TaxAmount > MaximumDatabaseDecimal ||
                !HasTwoDecimalPlaces(request.NetAmount) || !HasTwoDecimalPlaces(request.TaxAmount) || !HasTwoDecimalPlaces(request.InvoicedQuantity) ||
                request.InvoicedQuantity <= 0 || request.InvoicedQuantity > MaximumDatabaseDecimal || (request.Notes?.Length ?? 0) > 2000 ||
                request.InvoiceDate == default || request.InvoiceDate > DateTime.UtcNow.AddDays(1))
                return (IResult)Results.BadRequest(new { message = "شماره، تاریخ، مقدار و مبلغ فاکتور معتبر الزامی است." });
            var previouslyInvoiced = await db.PurchaseInvoices.Where(x => x.OrganizationId == organizationId && x.DeliveryReceiptId == receipt.Id)
                .SumAsync(x => (decimal?)x.InvoicedQuantity) ?? 0m;
            if (previouslyInvoiced + request.InvoicedQuantity > receipt.AcceptedQuantity)
                return (IResult)Results.Conflict(new { message = "مقدار فاکتورهای ثبت‌شده از مقدار پذیرفته‌شده بیشتر می‌شود." });
            var expectedNet = Math.Round(request.InvoicedQuantity * order.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var status = Math.Abs(request.NetAmount - expectedNet) <= 0.01m ? "Matched" : "Mismatch";
            var invoice = new PurchaseInvoice
            {
                OrganizationId = organizationId.Value, PurchaseOrderId = order.Id, SupplierId = order.SupplierId,
                DeliveryReceiptId = receipt.Id, InvoiceNumber = request.InvoiceNumber.Trim(), InvoiceDate = request.InvoiceDate,
                InvoicedQuantity = request.InvoicedQuantity, NetAmount = request.NetAmount, TaxAmount = request.TaxAmount,
                TotalAmount = request.NetAmount + request.TaxAmount, Currency = order.Currency, MatchStatus = status,
                Notes = request.Notes?.Trim() ?? "", RecordedBy = principal.Identity?.Name ?? "unknown", CreatedAt = DateTime.UtcNow
            };
            var orgCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
            await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
            {
                db.PurchaseInvoices.Add(invoice);
                await db.SaveChangesAsync();
                db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("PurchaseInvoice", invoice.Id.ToString(), status,
                    invoice.RecordedBy, JsonSerializer.Serialize(new { invoice.PurchaseOrderId, invoice.DeliveryReceiptId, invoice.InvoiceNumber, expectedNet, invoice.NetAmount, invoice.TotalAmount }), orgCode));
                await db.SaveChangesAsync();
            });
            return (IResult)Results.Created($"/api/invoices/{invoice.Id}", invoice);
        });

        return endpoints;
    }

    private static bool HasTwoDecimalPlaces(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero) == value;
}

public sealed record CreatePurchaseOrderRequest(int OfferId, decimal Quantity, DateTime? ExpectedDeliveryAt, string SelectionReason);
public sealed record CreateDeliveryReceiptRequest(decimal DeliveredQuantity, DateTime ReceivedAt, string? Reference = null, string? Notes = null);
public sealed record InspectDeliveryRequest(decimal AcceptedQuantity, decimal RejectedQuantity);
public sealed record CreatePurchaseInvoiceRequest(int DeliveryReceiptId, string InvoiceNumber, DateTime InvoiceDate,
    decimal InvoicedQuantity, decimal NetAmount, decimal TaxAmount, string? Notes = null);
