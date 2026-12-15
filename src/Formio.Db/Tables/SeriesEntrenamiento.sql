CREATE TABLE IF NOT EXISTS `SeriesEntrenamiento` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `SesionId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `RutinaEjercicioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Clave` VARCHAR(60) NOT NULL,
    `EjercicioId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `NumeroSerie` INT NOT NULL,
    `PesoKg` DECIMAL(5,2) NULL,
    `Reps` INT NULL,
    `DuracionSeg` INT NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_SeriesEntrenamiento_SesionId` (`SesionId`),
    KEY `IX_SeriesEntrenamiento_Clave` (`Clave`),
    KEY `IX_SeriesEntrenamiento_EjercicioId` (`EjercicioId`),
    CONSTRAINT `FK_SeriesEntrenamiento_Sesiones` FOREIGN KEY (`SesionId`) REFERENCES `SesionesEntrenamiento` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
