CREATE TABLE IF NOT EXISTS `Mediciones` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `CinturaCm` DECIMAL(5,1) NOT NULL,
    `CuelloCm` DECIMAL(5,1) NOT NULL,
    `CaderaCm` DECIMAL(5,1) NULL,
    `PechoCm` DECIMAL(5,1) NULL,
    `BrazoCm` DECIMAL(5,1) NULL,
    `MusloCm` DECIMAL(5,1) NULL,
    `PorcentajeGrasa` DECIMAL(4,1) NULL,
    `Nota` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Mediciones_Fecha` (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
