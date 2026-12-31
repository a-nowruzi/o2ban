using Microsoft.EntityFrameworkCore;

namespace O2Ban.ValidationWorkspace.Data;

/// <summary>Idempotent additive schema upgrade for traceable procurement, inventory and network evidence.</summary>
public static class V07SchemaInitializer
{
    public const string Version = "0.7.0";

    public static async Task EnsureAsync(AppDb db, CancellationToken cancellationToken = default)
    {
        var statements = new[]
        {
            "ALTER TABLE `Rfqs` ADD COLUMN IF NOT EXISTS `RequirementId` int NULL;",
            "ALTER TABLE `Offers` ADD COLUMN IF NOT EXISTS `RfqId` int NULL;",
            "ALTER TABLE `Offers` ADD COLUMN IF NOT EXISTS `SupplierId` int NULL;",
            "ALTER TABLE `PurchaseHistory` ADD COLUMN IF NOT EXISTS `PurchaseOrderId` int NULL;",
            "ALTER TABLE `PurchaseHistory` ADD COLUMN IF NOT EXISTS `DeliveryReceiptId` int NULL;",
            "ALTER TABLE `EvidenceDocuments` ADD COLUMN IF NOT EXISTS `FileContent` mediumblob NULL;",
            "CREATE INDEX IF NOT EXISTS `IX_Rfqs_RequirementId` ON `Rfqs` (`RequirementId`);",
            "CREATE INDEX IF NOT EXISTS `IX_Offers_RfqId_SupplierId` ON `Offers` (`RfqId`,`SupplierId`);",
            "CREATE INDEX IF NOT EXISTS `IX_PurchaseHistory_PurchaseOrderId` ON `PurchaseHistory` (`PurchaseOrderId`);",
            "CREATE UNIQUE INDEX IF NOT EXISTS `IX_PurchaseHistory_DeliveryReceiptId` ON `PurchaseHistory` (`DeliveryReceiptId`);",
            "UPDATE `Rfqs` r JOIN (SELECT `OrganizationId`,`Title`,MIN(`Id`) AS `Id` FROM `Requirements` GROUP BY `OrganizationId`,`Title` HAVING COUNT(*)=1) q ON q.`OrganizationId`=r.`OrganizationId` AND q.`Title`=r.`RequirementTitle` SET r.`RequirementId`=q.`Id` WHERE r.`RequirementId` IS NULL;",
            "UPDATE `Offers` o LEFT JOIN `Rfqs` r ON r.`Code`=o.`RfqCode` AND r.`OrganizationId`=o.`OrganizationId` LEFT JOIN (SELECT `Name`,MIN(`Id`) AS `Id` FROM `Suppliers` GROUP BY `Name` HAVING COUNT(*)=1) s ON s.`Name`=o.`SupplierName` SET o.`RfqId`=COALESCE(o.`RfqId`,r.`Id`),o.`SupplierId`=COALESCE(o.`SupplierId`,s.`Id`) WHERE o.`RfqId` IS NULL OR o.`SupplierId` IS NULL;",
            "CREATE TABLE IF NOT EXISTS `PurchaseOrders` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`RequirementId` int NOT NULL,`RfqId` int NOT NULL,`OfferId` int NOT NULL,`SupplierId` int NOT NULL,`Code` varchar(60) NOT NULL,`Quantity` decimal(18,2) NOT NULL,`Unit` varchar(60) NOT NULL,`UnitPrice` decimal(18,2) NOT NULL,`Currency` varchar(12) NOT NULL,`ExpectedDeliveryAt` datetime(6) NULL,`Status` varchar(40) NOT NULL,`SelectionReason` varchar(2000) NOT NULL,`CreatedBy` varchar(180) NOT NULL,`CreatedAt` datetime(6) NOT NULL,PRIMARY KEY (`Id`),UNIQUE KEY `IX_PurchaseOrders_OrganizationId_Code` (`OrganizationId`,`Code`),KEY `IX_PurchaseOrders_OrganizationId_CreatedAt` (`OrganizationId`,`CreatedAt`),KEY `IX_PurchaseOrders_OfferId` (`OfferId`),CONSTRAINT `FK_PurchaseOrders_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseOrders_Requirements_RequirementId` FOREIGN KEY (`RequirementId`) REFERENCES `Requirements` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseOrders_Rfqs_RfqId` FOREIGN KEY (`RfqId`) REFERENCES `Rfqs` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseOrders_Offers_OfferId` FOREIGN KEY (`OfferId`) REFERENCES `Offers` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseOrders_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "CREATE TABLE IF NOT EXISTS `DeliveryReceipts` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`PurchaseOrderId` int NOT NULL,`Reference` varchar(180) NOT NULL,`DeliveredQuantity` decimal(18,2) NOT NULL,`AcceptedQuantity` decimal(18,2) NOT NULL DEFAULT 0,`RejectedQuantity` decimal(18,2) NOT NULL DEFAULT 0,`InspectionStatus` varchar(40) NOT NULL,`ReceivedAt` datetime(6) NOT NULL,`Notes` varchar(2000) NOT NULL,`RecordedBy` varchar(180) NOT NULL,`CreatedAt` datetime(6) NOT NULL,PRIMARY KEY (`Id`),KEY `IX_DeliveryReceipts_OrganizationId_PurchaseOrderId_ReceivedAt` (`OrganizationId`,`PurchaseOrderId`,`ReceivedAt`),CONSTRAINT `FK_DeliveryReceipts_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_DeliveryReceipts_PurchaseOrders_PurchaseOrderId` FOREIGN KEY (`PurchaseOrderId`) REFERENCES `PurchaseOrders` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "CREATE TABLE IF NOT EXISTS `PurchaseInvoices` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`PurchaseOrderId` int NOT NULL,`SupplierId` int NOT NULL,`DeliveryReceiptId` int NOT NULL,`InvoiceNumber` varchar(120) NOT NULL,`InvoiceDate` datetime(6) NOT NULL,`InvoicedQuantity` decimal(18,2) NOT NULL,`NetAmount` decimal(18,2) NOT NULL,`TaxAmount` decimal(18,2) NOT NULL,`TotalAmount` decimal(18,2) NOT NULL,`Currency` varchar(12) NOT NULL,`MatchStatus` varchar(40) NOT NULL,`Notes` varchar(2000) NOT NULL,`RecordedBy` varchar(180) NOT NULL,`CreatedAt` datetime(6) NOT NULL,PRIMARY KEY (`Id`),UNIQUE KEY `IX_PurchaseInvoices_OrganizationId_SupplierId_InvoiceNumber` (`OrganizationId`,`SupplierId`,`InvoiceNumber`),CONSTRAINT `FK_PurchaseInvoices_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseInvoices_PurchaseOrders_PurchaseOrderId` FOREIGN KEY (`PurchaseOrderId`) REFERENCES `PurchaseOrders` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseInvoices_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_PurchaseInvoices_DeliveryReceipts_DeliveryReceiptId` FOREIGN KEY (`DeliveryReceiptId`) REFERENCES `DeliveryReceipts` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "CREATE TABLE IF NOT EXISTS `InventorySnapshots` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`SupplierId` int NOT NULL,`ProductId` int NOT NULL,`QuantityOnHand` decimal(18,2) NOT NULL,`QuantityReserved` decimal(18,2) NOT NULL,`QuantityBlocked` decimal(18,2) NOT NULL,`ReportedAt` datetime(6) NOT NULL,`SourceType` varchar(60) NOT NULL,`SourceReference` varchar(500) NOT NULL,`VerificationStatus` varchar(40) NOT NULL,`ReportedBy` varchar(180) NOT NULL,`CreatedAt` datetime(6) NOT NULL,PRIMARY KEY (`Id`),KEY `IX_InvSnap_Org_Supplier_Product_Reported` (`OrganizationId`,`SupplierId`,`ProductId`,`ReportedAt`),CONSTRAINT `FK_InventorySnapshots_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_InventorySnapshots_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_InventorySnapshots_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "CREATE TABLE IF NOT EXISTS `SupplierRelationships` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`FromSupplierId` int NOT NULL,`ToSupplierId` int NOT NULL,`ProductId` int NULL,`RelationshipType` varchar(60) NOT NULL,`SourceType` varchar(60) NOT NULL,`SourceReference` varchar(500) NOT NULL,`ConfidencePercent` int NOT NULL,`Status` varchar(40) NOT NULL,`ReviewScope` varchar(500) NULL,`ReviewedBy` varchar(180) NULL,`ReviewedAt` datetime(6) NULL,`ValidUntil` datetime(6) NULL,`CreatedBy` varchar(180) NOT NULL,`CreatedAt` datetime(6) NOT NULL,PRIMARY KEY (`Id`),KEY `IX_SuppRel_Org_From_To_Product` (`OrganizationId`,`FromSupplierId`,`ToSupplierId`,`ProductId`),CONSTRAINT `FK_SupplierRelationships_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_SupplierRelationships_Suppliers_FromSupplierId` FOREIGN KEY (`FromSupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_SupplierRelationships_Suppliers_ToSupplierId` FOREIGN KEY (`ToSupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_SupplierRelationships_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "CREATE INDEX IF NOT EXISTS `IX_InvSnap_Org_Supplier_Product_Reported` ON `InventorySnapshots` (`OrganizationId`,`SupplierId`,`ProductId`,`ReportedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_SuppRel_Org_From_To_Product` ON `SupplierRelationships` (`OrganizationId`,`FromSupplierId`,`ToSupplierId`,`ProductId`);",
            "CREATE TABLE IF NOT EXISTS `RfqInvitations` (`Id` int NOT NULL AUTO_INCREMENT,`OrganizationId` int NOT NULL,`RfqId` int NOT NULL,`SupplierId` int NOT NULL,`Status` varchar(40) NOT NULL,`InvitedAt` datetime(6) NOT NULL,`RespondedAt` datetime(6) NULL,PRIMARY KEY (`Id`),UNIQUE KEY `IX_RfqInvitations_RfqId_SupplierId` (`RfqId`,`SupplierId`),KEY `IX_RfqInvitations_OrganizationId_Status_InvitedAt` (`OrganizationId`,`Status`,`InvitedAt`),CONSTRAINT `FK_RfqInvitations_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_RfqInvitations_Rfqs_RfqId` FOREIGN KEY (`RfqId`) REFERENCES `Rfqs` (`Id`) ON DELETE RESTRICT,CONSTRAINT `FK_RfqInvitations_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
            "INSERT IGNORE INTO `SchemaVersions` (`Version`,`AppliedAt`) VALUES ('0.7.0',UTC_TIMESTAMP(6));"
        };

        foreach (var statement in statements)
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);

        await EnsureForeignKeyAsync(db, "Rfqs", "FK_Rfqs_Requirements_RequirementId", "RequirementId", "Requirements", "Id", cancellationToken);
        await EnsureForeignKeyAsync(db, "Offers", "FK_Offers_Rfqs_RfqId", "RfqId", "Rfqs", "Id", cancellationToken);
        await EnsureForeignKeyAsync(db, "Offers", "FK_Offers_Suppliers_SupplierId", "SupplierId", "Suppliers", "Id", cancellationToken);
        await EnsureForeignKeyAsync(db, "PurchaseHistory", "FK_PurchaseHistory_PurchaseOrders_PurchaseOrderId", "PurchaseOrderId", "PurchaseOrders", "Id", cancellationToken);
        await EnsureForeignKeyAsync(db, "PurchaseHistory", "FK_PurchaseHistory_DeliveryReceipts_DeliveryReceiptId", "DeliveryReceiptId", "DeliveryReceipts", "Id", cancellationToken);
    }

    private static async Task EnsureForeignKeyAsync(AppDb db, string table, string constraint, string column,
        string principalTable, string principalColumn, CancellationToken cancellationToken)
    {
        var exists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS `Value` FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name={0} AND constraint_name={1}",
            table, constraint).SingleAsync(cancellationToken);
        if (exists == 0)
        {
            var statement = (table, constraint, column, principalTable, principalColumn) switch
            {
                ("Rfqs", "FK_Rfqs_Requirements_RequirementId", "RequirementId", "Requirements", "Id") => "ALTER TABLE `Rfqs` ADD CONSTRAINT `FK_Rfqs_Requirements_RequirementId` FOREIGN KEY (`RequirementId`) REFERENCES `Requirements` (`Id`) ON DELETE RESTRICT;",
                ("Offers", "FK_Offers_Rfqs_RfqId", "RfqId", "Rfqs", "Id") => "ALTER TABLE `Offers` ADD CONSTRAINT `FK_Offers_Rfqs_RfqId` FOREIGN KEY (`RfqId`) REFERENCES `Rfqs` (`Id`) ON DELETE RESTRICT;",
                ("Offers", "FK_Offers_Suppliers_SupplierId", "SupplierId", "Suppliers", "Id") => "ALTER TABLE `Offers` ADD CONSTRAINT `FK_Offers_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT;",
                ("PurchaseHistory", "FK_PurchaseHistory_PurchaseOrders_PurchaseOrderId", "PurchaseOrderId", "PurchaseOrders", "Id") => "ALTER TABLE `PurchaseHistory` ADD CONSTRAINT `FK_PurchaseHistory_PurchaseOrders_PurchaseOrderId` FOREIGN KEY (`PurchaseOrderId`) REFERENCES `PurchaseOrders` (`Id`) ON DELETE RESTRICT;",
                ("PurchaseHistory", "FK_PurchaseHistory_DeliveryReceipts_DeliveryReceiptId", "DeliveryReceiptId", "DeliveryReceipts", "Id") => "ALTER TABLE `PurchaseHistory` ADD CONSTRAINT `FK_PurchaseHistory_DeliveryReceipts_DeliveryReceiptId` FOREIGN KEY (`DeliveryReceiptId`) REFERENCES `DeliveryReceipts` (`Id`) ON DELETE RESTRICT;",
                _ => throw new InvalidOperationException("Unsupported v0.7 foreign-key definition.")
            };
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }
    }
}
