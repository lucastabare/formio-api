CREATE TABLE IF NOT EXISTS `PlantillaSemanas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `PlantillaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Numero` INT NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_PlantillaSemanas_PlantillaId_Numero` (`PlantillaId`, `Numero`),
    CONSTRAINT `FK_PlantillaSemanas_Plantillas` FOREIGN KEY (`PlantillaId`) REFERENCES `Plantillas` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
