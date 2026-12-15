CREATE TABLE IF NOT EXISTS `RutinaEjercicios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `RutinaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Clave` VARCHAR(60) NOT NULL,
    `Nombre` VARCHAR(120) NOT NULL,
    `EjercicioId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `Tipo` INT NOT NULL,
    `Orden` INT NOT NULL,
    `IncrementoKg` DECIMAL(5,2) NOT NULL,
    `DuracionMinBase` INT NULL,
    `EsCalentamiento` TINYINT(1) NOT NULL,
    `Notas` VARCHAR(300) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_RutinaEjercicios_RutinaId` (`RutinaId`),
    KEY `IX_RutinaEjercicios_EjercicioId` (`EjercicioId`),
    CONSTRAINT `FK_RutinaEjercicios_Rutinas` FOREIGN KEY (`RutinaId`) REFERENCES `RutinasPlan` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_RutinaEjercicios_Ejercicios` FOREIGN KEY (`EjercicioId`) REFERENCES `Ejercicios` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
