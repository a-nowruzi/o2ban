using Microsoft.EntityFrameworkCore;

namespace O2Ban.ValidationWorkspace.Data;

/// <summary>Organization-scopes private procurement, feedback and purchase history records.</summary>
public static class V06SchemaInitializer
{
    public static async Task EnsureAsync(AppDb db, CancellationToken cancellationToken = default)
    {
        var statements = new[]
        {
            "ALTER TABLE `Requirements` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "ALTER TABLE `Rfqs` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "ALTER TABLE `Offers` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "ALTER TABLE `PurchaseHistory` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "ALTER TABLE `Feedback` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "ALTER TABLE `Evidence` ADD COLUMN IF NOT EXISTS `OrganizationId` int NOT NULL DEFAULT 0;",
            "UPDATE `Requirements` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "UPDATE `Rfqs` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "UPDATE `Offers` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "UPDATE `PurchaseHistory` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "UPDATE `Feedback` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "UPDATE `Evidence` SET `OrganizationId`=(SELECT `Id` FROM `Organizations` WHERE `Code`='PILOT-DEFAULT' LIMIT 1) WHERE `OrganizationId`=0;",
            "CREATE INDEX IF NOT EXISTS `IX_Requirements_OrganizationId_CreatedAt` ON `Requirements` (`OrganizationId`,`CreatedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_Rfqs_OrganizationId_CreatedAt` ON `Rfqs` (`OrganizationId`,`CreatedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_Offers_OrganizationId_CreatedAt` ON `Offers` (`OrganizationId`,`CreatedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_PurchaseHistory_OrganizationId_ProductId_PurchasedAt` ON `PurchaseHistory` (`OrganizationId`,`ProductId`,`PurchasedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_Feedback_OrganizationId_CreatedAt` ON `Feedback` (`OrganizationId`,`CreatedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_Evidence_OrganizationId_CreatedAt` ON `Evidence` (`OrganizationId`,`CreatedAt`);",
            "CREATE INDEX IF NOT EXISTS `IX_AuditEvents_OrganizationCode_OccurredAt` ON `AuditEvents` (`OrganizationCode`,`OccurredAt`);",
            "INSERT IGNORE INTO `SchemaVersions` (`Version`,`AppliedAt`) VALUES ('0.6.0',UTC_TIMESTAMP(6));"
        };

        foreach (var statement in statements)
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);

        await EnsureForeignKeyAsync(db, "Requirements", "FK_Requirements_Organizations_OrganizationId", cancellationToken);
        await EnsureForeignKeyAsync(db, "Rfqs", "FK_Rfqs_Organizations_OrganizationId", cancellationToken);
        await EnsureForeignKeyAsync(db, "Offers", "FK_Offers_Organizations_OrganizationId", cancellationToken);
        await EnsureForeignKeyAsync(db, "PurchaseHistory", "FK_PurchaseHistory_Organizations_OrganizationId", cancellationToken);
        await EnsureForeignKeyAsync(db, "Feedback", "FK_Feedback_Organizations_OrganizationId", cancellationToken);
        await EnsureForeignKeyAsync(db, "Evidence", "FK_Evidence_Organizations_OrganizationId", cancellationToken);
    }

    private static async Task EnsureForeignKeyAsync(AppDb db, string table, string constraint, CancellationToken cancellationToken)
    {
        var exists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS `Value` FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name={0} AND constraint_name={1}",
            table, constraint).SingleAsync(cancellationToken);
        if (exists == 0)
            await db.Database.ExecuteSqlRawAsync(
                $"ALTER TABLE `{table}` ADD CONSTRAINT `{constraint}` FOREIGN KEY (`OrganizationId`) REFERENCES `Organizations` (`Id`) ON DELETE RESTRICT;",
                cancellationToken);
    }
}
