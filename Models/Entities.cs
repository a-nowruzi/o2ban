namespace O2Ban.ValidationWorkspace.Models;

public class AppUser { public int Id { get; set; } public string Username { get; set; } = ""; public string FullName { get; set; } = ""; public string Role { get; set; } = "کارشناس خرید"; public string OrganizationName { get; set; } = "محیط آزمایشی مستقل"; public string PasswordHash { get; set; } = ""; public bool IsActive { get; set; } = true; }
public class Company { public int Id { get; set; } public string Name { get; set; } = ""; public string Tier { get; set; } = "Tier 1"; public string City { get; set; } = ""; public string Industry { get; set; } = "قطعه‌سازی خودرو"; public string ContactName { get; set; } = ""; public string ContactRole { get; set; } = ""; public string Phone { get; set; } = ""; public string Email { get; set; } = ""; public string RelationshipStatus { get; set; } = "شناسایی‌شده"; public string Notes { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Supplier { public int Id { get; set; } public string? NationalId { get; set; } public string Name { get; set; } = ""; public string City { get; set; } = ""; public string Capabilities { get; set; } = ""; public string Products { get; set; } = ""; public string ContactName { get; set; } = ""; public string Phone { get; set; } = ""; public string PaymentTerms { get; set; } = ""; public int LeadTimeDays { get; set; } public string EvidenceStatus { get; set; } = "اعلام‌شده"; public int InitialScore { get; set; } = 50; public string Notes { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Product { public int Id { get; set; } public string Code { get; set; } = ""; public string Name { get; set; } = ""; public string Category { get; set; } = ""; public string Unit { get; set; } = "عدد"; public string TechnicalDescription { get; set; } = ""; public string Brand { get; set; } = ""; }
public class PurchaseRequirement { public int Id { get; set; } public int OrganizationId { get; set; } public DateTime RequestedDate { get; set; } public DateTime? RequiredDeliveryDate { get; set; } public string Brand { get; set; } = ""; public string Title { get; set; } = ""; public string Category { get; set; } = ""; public string Description { get; set; } = ""; public decimal Quantity { get; set; } public string Unit { get; set; } = "عدد"; public string DeliveryLocation { get; set; } = ""; public int RequiredWithinDays { get; set; } public string PaymentTerms { get; set; } = ""; public string Priority { get; set; } = "عادی"; public string Status { get; set; } = "جدید"; public string CreatedBy { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Rfq { public int Id { get; set; } public int OrganizationId { get; set; } public int? RequirementId { get; set; } public string Code { get; set; } = ""; public string Title { get; set; } = ""; public string RequirementTitle { get; set; } = ""; public string InvitedSuppliers { get; set; } = ""; [System.ComponentModel.DataAnnotations.Schema.NotMapped] public int[]? InvitedSupplierIds { get; set; } public DateTime Deadline { get; set; } public string Status { get; set; } = "در انتظار پیشنهاد"; public string CreatedBy { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Offer { public int Id { get; set; } public int OrganizationId { get; set; } public int? RfqId { get; set; } public int? SupplierId { get; set; } public string RfqCode { get; set; } = ""; public string SupplierName { get; set; } = ""; public int ProductId { get; set; } public string ProductDescription { get; set; } = ""; public string Unit { get; set; } = "عدد"; public decimal UnitPrice { get; set; } public decimal Quantity { get; set; } public int DeliveryDays { get; set; } public string PaymentTerms { get; set; } = ""; public string TechnicalFit { get; set; } = "نیازمند بررسی"; public DateTime ValidUntil { get; set; } public string Notes { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Evidence { public int Id { get; set; } public int OrganizationId { get; set; } public string SupplierName { get; set; } = ""; public string Claim { get; set; } = ""; public string Source { get; set; } = "اظهار شرکت"; public string Status { get; set; } = "اعلام‌شده"; public DateTime? ReviewDate { get; set; } public string Notes { get; set; } = ""; public DateTime CreatedAt { get; set; } }
public class Feedback { public int Id { get; set; } public int OrganizationId { get; set; } public string Type { get; set; } = "پیشنهاد"; public string Module { get; set; } = "عمومی"; public int Rating { get; set; } = 3; public string Description { get; set; } = ""; public string UserName { get; set; } = ""; public DateTime CreatedAt { get; set; } }

public class LookupOption { public int Id { get; set; } public string Group { get; set; } = ""; public string Value { get; set; } = ""; public int SortOrder { get; set; } public bool IsActive { get; set; } = true; }

// v0.5 additive architecture foundation. Existing v0.4 entities and API contracts remain intact.
public class Organization
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string OrganizationType { get; set; } = "Buyer";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class UserOrganizationMembership
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int OrganizationId { get; set; }
    public string RoleCode { get; set; } = "Buyer";
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SupplierProduct
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public int ProductId { get; set; }
    public string RelationshipType { get; set; } = "CanSupply";
    public string Notes { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Current capacity reports and lead time are scoped to the buyer organization.
// Each report is retained so stale or superseded declarations remain auditable.
public class SupplierProductCapability
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int SupplierId { get; set; }
    public int ProductId { get; set; }
    public decimal AvailableQuantity { get; set; }
    public string Unit { get; set; } = "عدد";
    public int LeadTimeDays { get; set; }
    public string SourceReference { get; set; } = "";
    public string Status { get; set; } = "Declared";
    public string ReportedBy { get; set; } = "";
    public DateTime ReportedAt { get; set; } = DateTime.UtcNow;
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewScope { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SupplierCapability
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public string CapabilityType { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Value { get; set; }
    public string? Unit { get; set; }
    public string? Notes { get; set; }
    public DateTime? ValidUntil { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class EvidenceClaim
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public int? OrganizationId { get; set; }
    public int? LegacyEvidenceId { get; set; }
    public string ClaimType { get; set; } = "Capability";
    public string Subject { get; set; } = "";
    public string Value { get; set; } = "";
    public string? Unit { get; set; }
    public string SourceType { get; set; } = "SelfDeclared";
    public string? SourceName { get; set; }
    public string? SourceReference { get; set; }
    public string Status { get; set; } = "Submitted";
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidUntil { get; set; }
    public int RevisionNumber { get; set; } = 1;
    public int? PreviousClaimId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class EvidenceDocument
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public string OriginalFileName { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string MediaType { get; set; } = "application/octet-stream";
    public long FileSizeBytes { get; set; }
    public string? Issuer { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string Status { get; set; } = "MetadataOnly";
    public byte[]? FileContent { get; set; }
    public string UploadedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class VerificationReview
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public string Decision { get; set; } = "NeedsMoreInformation";
    public string VerificationScope { get; set; } = "";
    public string Reviewer { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime ReviewedAt { get; set; } = DateTime.UtcNow;
}

public class AuditEvent
{
    public long Id { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Actor { get; set; } = "";
    public string? OrganizationCode { get; set; }
    public string? DetailsJson { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}


// Only completed and confirmed purchases are stored here; offers never become purchase history implicitly.
public class PurchaseHistory
{
    public long Id { get; set; }
    public int OrganizationId { get; set; }
    public int ProductId { get; set; }
    public int SupplierId { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "عدد";
    public string Currency { get; set; } = "IRR";
    public DateTime PurchasedAt { get; set; }
    public string ConfirmationReference { get; set; } = "";
    public string ConfirmedBy { get; set; } = "";
    public DateTime ConfirmedAt { get; set; } = DateTime.UtcNow;
    public int? PurchaseOrderId { get; set; }
    public int? DeliveryReceiptId { get; set; }
}

// Transaction lineage is explicit from the requirement through RFQ, offer, order,
// delivery inspection and invoice matching. Legacy records keep nullable links.
public class PurchaseOrder
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int RequirementId { get; set; }
    public int RfqId { get; set; }
    public int OfferId { get; set; }
    public int SupplierId { get; set; }
    public string Code { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "عدد";
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "IRR";
    public DateTime? ExpectedDeliveryAt { get; set; }
    public string Status { get; set; } = "Issued";
    public string SelectionReason { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class DeliveryReceipt
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int PurchaseOrderId { get; set; }
    public string Reference { get; set; } = "";
    public decimal DeliveredQuantity { get; set; }
    public decimal AcceptedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public string InspectionStatus { get; set; } = "PendingInspection";
    public DateTime ReceivedAt { get; set; }
    public string Notes { get; set; } = "";
    public string RecordedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class PurchaseInvoice
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int PurchaseOrderId { get; set; }
    public int SupplierId { get; set; }
    public int DeliveryReceiptId { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public DateTime InvoiceDate { get; set; }
    public decimal InvoicedQuantity { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string Currency { get; set; } = "IRR";
    public string MatchStatus { get; set; } = "NeedsReview";
    public string Notes { get; set; } = "";
    public string RecordedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Inventory is a time-stamped report, never a timeless fact. Source and reporter
// are retained; snapshots remain scoped to the organization that obtained them.
public class InventorySnapshot
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int SupplierId { get; set; }
    public int ProductId { get; set; }
    public decimal QuantityOnHand { get; set; }
    public decimal QuantityReserved { get; set; }
    public decimal QuantityBlocked { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal AvailableQuantity => Math.Max(0, QuantityOnHand - QuantityReserved - QuantityBlocked);
    public DateTime ReportedAt { get; set; }
    public string SourceType { get; set; } = "SupplierReported";
    public string SourceReference { get; set; } = "";
    public string VerificationStatus { get; set; } = "Declared";
    public string ReportedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Relationships are evidence-bearing and tenant-scoped. Only an explicit review
// can change a declared relationship into a verified one.
public class SupplierRelationship
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int FromSupplierId { get; set; }
    public int ToSupplierId { get; set; }
    public int? ProductId { get; set; }
    public string RelationshipType { get; set; } = "UpstreamSupplier";
    public string SourceType { get; set; } = "BuyerReported";
    public string SourceReference { get; set; } = "";
    public int ConfidencePercent { get; set; } = 50;
    public string Status { get; set; } = "Declared";
    public string? ReviewScope { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class RfqInvitation
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int RfqId { get; set; }
    public int SupplierId { get; set; }
    public string Status { get; set; } = "Invited";
    public DateTime InvitedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAt { get; set; }
}
