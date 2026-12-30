CREATE TABLE IF NOT EXISTS `RutinaEjercicios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `RutinaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Clave` VARCHAR(60) NOT NULL,
    `Nombre` VARCHAR(120) NOT NULL,
    `EjercicioId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `Tipo` INT NOT NULL,
    `Orden` INT NOT NULL,
    `IncrementoKg` DECIMAL(5,2) NOT NULL,
    `DuracionMinBase` INT NULL,
    `EsCalentamiento` TINYINT(1) NOT NULL,
    `Notas` VARCHAR(300) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_RutinaEjercicios_RutinaId` (`RutinaId`),
    KEY `IX_RutinaEjercicios_EjercicioId` (`EjercicioId`),
    CONSTRAINT `FK_RutinaEjercicios_Rutinas` FOREIGN KEY (`RutinaId`) REFERENCES `RutinasPlan` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_RutinaEjercicios_Ejercicios` FOREIGN KEY (`EjercicioId`) REFERENCES `Ejercicios` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Planes asignados: prescripción explícita (en los generados queda NULL y se usa la progresión por fase).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'Series');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `Series` INT NULL AFTER `Notas`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'RepsMin');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `RepsMin` INT NULL AFTER `Series`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'RepsMax');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `RepsMax` INT NULL AFTER `RepsMin`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'DuracionMin');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `DuracionMin` INT NULL AFTER `RepsMax`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'DuracionSeg');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `DuracionSeg` INT NULL AFTER `DuracionMin`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'DescansoSeg');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `DescansoSeg` INT NULL AFTER `DuracionSeg`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinaEjercicios' AND COLUMN_NAME = 'Indicacion');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinaEjercicios` ADD COLUMN `Indicacion` VARCHAR(200) NULL AFTER `DescansoSeg`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
