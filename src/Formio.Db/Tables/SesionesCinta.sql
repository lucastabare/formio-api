CREATE TABLE IF NOT EXISTS `SesionesCinta` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `FechaHoraInicio` DATETIME(6) NOT NULL,
    `Minutos` INT NOT NULL,
    `VelocidadKmh` DECIMAL(3,1) NOT NULL,
    `InclinacionPct` DECIMAL(3,1) NOT NULL,
    `PesoKgUsado` DECIMAL(5,2) NOT NULL,
    `KcalEstimadas` DECIMAL(6,1) NOT NULL,
    `Nota` VARCHAR(500) NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_SesionesCinta_Fecha` (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
