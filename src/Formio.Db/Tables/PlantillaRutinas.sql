CREATE TABLE IF NOT EXISTS `PlantillaRutinas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `SemanaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Letra` VARCHAR(2) NOT NULL,
    `Nombre` VARCHAR(80) NOT NULL,
    `DiaSugerido` INT NULL,
    `Orden` INT NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_PlantillaRutinas_SemanaId` (`SemanaId`),
    CONSTRAINT `FK_PlantillaRutinas_Semanas` FOREIGN KEY (`SemanaId`) REFERENCES `PlantillaSemanas` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
