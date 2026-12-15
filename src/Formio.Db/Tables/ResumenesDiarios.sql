CREATE TABLE IF NOT EXISTS `ResumenesDiarios` (
    `Fecha` DATE NOT NULL,
    `KcalConsumidas` DECIMAL(7,2) NOT NULL,
    `ProteinaG` DECIMAL(7,2) NOT NULL,
    `CarbohidratosG` DECIMAL(7,2) NOT NULL,
    `GrasaG` DECIMAL(7,2) NOT NULL,
    `CantidadComidas` INT NOT NULL,
    `KcalObjetivo` INT NULL,
    `ProteinaObjetivoG` INT NULL,
    `FechaCalculo` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
