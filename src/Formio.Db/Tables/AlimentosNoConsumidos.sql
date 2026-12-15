CREATE TABLE IF NOT EXISTS `AlimentosNoConsumidos` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Nombre` VARCHAR(100) NOT NULL,
    `ExcepcionesTexto` VARCHAR(500) NULL,
    `Orden` INT NOT NULL,
    PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
