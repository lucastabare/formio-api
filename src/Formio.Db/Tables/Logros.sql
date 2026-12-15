CREATE TABLE IF NOT EXISTS `Logros` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Tipo` INT NOT NULL,
    `Titulo` VARCHAR(120) NOT NULL,
    `Descripcion` VARCHAR(500) NOT NULL,
    `Valor` DECIMAL(5,2) NOT NULL,
    `Fecha` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Logros_Tipo` (`Tipo`, `Valor`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
