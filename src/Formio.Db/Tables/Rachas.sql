CREATE TABLE IF NOT EXISTS `Rachas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Tipo` INT NOT NULL,
    `Actual` INT NOT NULL,
    `Mejor` INT NOT NULL,
    `UltimaFecha` DATE NULL,
    `FechaCalculo` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Rachas_Tipo` (`Tipo`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
