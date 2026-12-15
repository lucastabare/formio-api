CREATE TABLE IF NOT EXISTS `Comidas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `Tipo` INT NOT NULL,
    `Hora` TIME(6) NULL,
    `Nota` VARCHAR(500) NULL,
    `KcalTotal` DECIMAL(7,2) NOT NULL,
    `ProteinaG` DECIMAL(7,2) NOT NULL,
    `CarbohidratosG` DECIMAL(7,2) NOT NULL,
    `GrasaG` DECIMAL(7,2) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Comidas_Fecha` (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
