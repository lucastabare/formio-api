CREATE TABLE IF NOT EXISTS `PlanesEntrenamiento` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `FechaInicio` DATE NOT NULL,
    `Activo` TINYINT(1) NOT NULL,
    `Descripcion` VARCHAR(500) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_PlanesEntrenamiento_Activo` (`Activo`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
