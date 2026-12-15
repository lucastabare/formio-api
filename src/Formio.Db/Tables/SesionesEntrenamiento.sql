CREATE TABLE IF NOT EXISTS `SesionesEntrenamiento` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `RutinaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `CodigoRutina` VARCHAR(20) NOT NULL,
    `Semana` INT NOT NULL,
    `FechaHoraInicio` DATETIME(6) NOT NULL,
    `FechaHoraFin` DATETIME(6) NULL,
    `Estado` INT NOT NULL,
    `Nota` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_SesionesEntrenamiento_Fecha` (`Fecha`, `Estado`),
    KEY `IX_SesionesEntrenamiento_RutinaId` (`RutinaId`),
    CONSTRAINT `FK_SesionesEntrenamiento_Rutinas` FOREIGN KEY (`RutinaId`) REFERENCES `RutinasPlan` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
