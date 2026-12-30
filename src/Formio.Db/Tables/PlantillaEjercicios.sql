CREATE TABLE IF NOT EXISTS `PlantillaEjercicios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `RutinaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `EjercicioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Orden` INT NOT NULL,
    `Series` INT NOT NULL,
    `RepsMin` INT NULL,
    `RepsMax` INT NULL,
    `DuracionMin` INT NULL,
    `DuracionSeg` INT NULL,
    `DescansoSeg` INT NOT NULL,
    `Indicacion` VARCHAR(200) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_PlantillaEjercicios_RutinaId` (`RutinaId`),
    KEY `IX_PlantillaEjercicios_EjercicioId` (`EjercicioId`),
    CONSTRAINT `FK_PlantillaEjercicios_Rutinas` FOREIGN KEY (`RutinaId`) REFERENCES `PlantillaRutinas` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_PlantillaEjercicios_Ejercicios` FOREIGN KEY (`EjercicioId`) REFERENCES `Ejercicios` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
