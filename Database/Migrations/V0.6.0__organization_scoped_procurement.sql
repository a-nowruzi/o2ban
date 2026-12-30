-- Additive tenant boundary for private procurement, feedback and purchase history.
-- Existing records are retained and assigned to the existing PILOT-DEFAULT organization.
ALTER TABLE `Requirements` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;
ALTER TABLE `Rfqs` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;
ALTER TABLE `Offers` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;
ALTER TABLE `PurchaseHistory` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;
ALTER TABLE `Feedback` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;
ALTER TABLE `Evidence` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;

UPDATE `Requirements` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;
UPDATE `Rfqs` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;
UPDATE `Offers` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;
UPDATE `PurchaseHistory` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;
UPDATE `Feedback` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;
UPDATE `Evidence` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;

CREATE INDEX IF NOT EXISTS `IX_Requirements_OrganizationId_CreatedAt` ON `Requirements` (`OrganizationId`,`CreatedAt`);
CREATE INDEX IF NOT EXISTS `IX_Rfqs_OrganizationId_CreatedAt` ON `Rfqs` (`OrganizationId`,`CreatedAt`);
CREATE INDEX IF NOT EXISTS `IX_Offers_OrganizationId_CreatedAt` ON `Offers` (`OrganizationId`,`CreatedAt`);
CREATE INDEX IF NOT EXISTS `IX_PurchaseHistory_OrganizationId_ProductId_PurchasedAt` ON `PurchaseHistory` (`OrganizationId`,`ProductId`,`PurchasedAt`);
CREATE INDEX IF NOT EXISTS `IX_Feedback_OrganizationId_CreatedAt` ON `Feedback` (`OrganizationId`,`CreatedAt`);
CREATE INDEX IF NOT EXISTS `IX_Evidence_OrganizationId_CreatedAt` ON `Evidence` (`OrganizationId`,`CreatedAt`);
CREATE INDEX IF NOT EXISTS `IX_AuditEvents_OrganizationCode_OccurredAt` ON `AuditEvents` (`OrganizationCode`,`OccurredAt`);

SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='Requirements' AND constraint_name='FK_Requirements_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `Requirements` ADD CONSTRAINT `FK_Requirements_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;
SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='Rfqs' AND constraint_name='FK_Rfqs_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `Rfqs` ADD CONSTRAINT `FK_Rfqs_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;
SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='Offers' AND constraint_name='FK_Offers_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `Offers` ADD CONSTRAINT `FK_Offers_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;
SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='PurchaseHistory' AND constraint_name='FK_PurchaseHistory_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `PurchaseHistory` ADD CONSTRAINT `FK_PurchaseHistory_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;
SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='Feedback' AND constraint_name='FK_Feedback_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `Feedback` ADD CONSTRAINT `FK_Feedback_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;
SET @fk_exists=(SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name='Evidence' AND constraint_name='FK_Evidence_Organizations_OrganizationId');
SET @fk_sql=IF(@fk_exists=0,'ALTER TABLE `Evidence` ADD CONSTRAINT `FK_Evidence_Organizations_OrganizationId` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT','SELECT 1');
PREPARE add_fk FROM @fk_sql; EXECUTE add_fk; DEALLOCATE PREPARE add_fk;

INSERT IGNORE INTO `SchemaVersions` (`Version`,`AppliedAt`) VALUES ('0.6.0',UTC_TIMESTAMP(6));
