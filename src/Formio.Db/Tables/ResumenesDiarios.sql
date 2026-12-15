CREATE TABLE IF NOT EXISTS `ResumenesDiarios` (
    `Fecha` DATE NOT NULL,
    `KcalConsumidas` DECIMAL(7,2) NOT NULL,
    `ProteinaG` DECIMAL(7,2) NOT NULL,
    `CarbohidratosG` DECIMAL(7,2) NOT NULL,
    `GrasaG` DECIMAL(7,2) NOT NULL,
    `CantidadComidas` INT NOT NULL,
    `KcalObjetivo` INT NULL,
    `ProteinaObjetivoG` INT NULL,
    `KcalQuemadasCinta` DECIMAL(7,2) NOT NULL DEFAULT 0,
    `KcalQuemadasGym` DECIMAL(7,2) NOT NULL DEFAULT 0,
    `FechaCalculo` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Kcal quemadas en actividad (cinta y gym). Se agregan en bases creadas antes de las columnas.

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND COLUMN_NAME = 'KcalQuemadasCinta');
SET @sentencia = IF(@falta, 'ALTER TABLE `ResumenesDiarios` ADD COLUMN `KcalQuemadasCinta` DECIMAL(7,2) NOT NULL DEFAULT 0 AFTER `ProteinaObjetivoG`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND COLUMN_NAME = 'KcalQuemadasGym');
SET @sentencia = IF(@falta, 'ALTER TABLE `ResumenesDiarios` ADD COLUMN `KcalQuemadasGym` DECIMAL(7,2) NOT NULL DEFAULT 0 AFTER `KcalQuemadasCinta`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
