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

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ResumenesDiarios` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL FIRST', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `ResumenesDiarios` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ResumenesDiarios` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 1 FROM information_schema.KEY_COLUMN_USAGE
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND CONSTRAINT_NAME = 'PRIMARY');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ResumenesDiarios` DROP PRIMARY KEY, ADD PRIMARY KEY (`UsuarioId`, `Fecha`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ResumenesDiarios' AND CONSTRAINT_NAME = 'FK_ResumenesDiarios_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ResumenesDiarios` ADD CONSTRAINT `FK_ResumenesDiarios_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
