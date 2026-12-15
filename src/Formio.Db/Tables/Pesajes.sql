CREATE TABLE IF NOT EXISTS `Pesajes` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    `Fecha` DATE NOT NULL,
    `PesoKg` DECIMAL(5,2) NOT NULL,
    `Nota` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Pesajes_Fecha` (`Fecha`),
    KEY `IX_Pesajes_FechaHora` (`FechaHora`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
