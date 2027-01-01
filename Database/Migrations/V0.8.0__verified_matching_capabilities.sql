-- Additive, organization-scoped supplier capacity and lead-time reports.
CREATE TABLE IF NOT EXISTS `SupplierProductCapabilities` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `OrganizationId` int NOT NULL,
  `SupplierId` int NOT NULL,
  `ProductId` int NOT NULL,
  `AvailableQuantity` decimal(18,2) NOT NULL,
  `Unit` varchar(60) NOT NULL,
  `LeadTimeDays` int NOT NULL,
  `SourceReference` varchar(500) NOT NULL,
  `Status` varchar(40) NOT NULL,
  `ReportedBy` varchar(180) NOT NULL,
  `ReportedAt` datetime(6) NOT NULL,
  `ReviewedBy` varchar(180) NULL,
  `ReviewedAt` datetime(6) NULL,
  `ReviewScope` varchar(500) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_SuppProdCap_Org_Supplier_Product_Time` (`OrganizationId`,`SupplierId`,`ProductId`,`ReportedAt`),
  CONSTRAINT `FK_SuppProdCap_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_SuppProdCap_Suppliers_SupplierId` FOREIGN KEY (`SupplierId`) REFERENCES `Suppliers` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_SuppProdCap_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE RESTRICT
) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
INSERT IGNORE INTO `SchemaVersions` (`Version`,`AppliedAt`) VALUES ('0.8.0',UTC_TIMESTAMP(6));
