CREATE TABLE IF NOT EXISTS `RutinasPlan` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `PlanId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Codigo` VARCHAR(20) NOT NULL,
    `Nombre` VARCHAR(100) NOT NULL,
    `Orden` INT NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_RutinasPlan_PlanId` (`PlanId`),
    CONSTRAINT `FK_RutinasPlan_Planes` FOREIGN KEY (`PlanId`) REFERENCES `PlanesEntrenamiento` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
