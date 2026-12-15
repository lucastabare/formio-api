CREATE TABLE IF NOT EXISTS `ComidaItems` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `ComidaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `AlimentoId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `Descripcion` VARCHAR(200) NOT NULL,
    `Gramos` DECIMAL(7,2) NOT NULL,
    `Kcal` DECIMAL(7,2) NOT NULL,
    `ProteinaG` DECIMAL(7,2) NOT NULL,
    `CarbohidratosG` DECIMAL(7,2) NOT NULL,
    `GrasaG` DECIMAL(7,2) NOT NULL,
    `Origen` INT NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_ComidaItems_ComidaId` (`ComidaId`),
    KEY `IX_ComidaItems_AlimentoId` (`AlimentoId`),
    CONSTRAINT `FK_ComidaItems_Comidas` FOREIGN KEY (`ComidaId`) REFERENCES `Comidas` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_ComidaItems_Alimentos` FOREIGN KEY (`AlimentoId`) REFERENCES `Alimentos` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
