CREATE TABLE IF NOT EXISTS `SesionesEntrenamiento` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `RutinaId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `CodigoRutina` VARCHAR(20) NOT NULL,
    `Semana` INT NOT NULL,
    `FechaHoraInicio` DATETIME(6) NOT NULL,
    `FechaHoraFin` DATETIME(6) NULL,
    `Estado` INT NOT NULL,
    `Nota` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_SesionesEntrenamiento_Fecha` (`Fecha`, `Estado`),
    KEY `IX_SesionesEntrenamiento_RutinaId` (`RutinaId`),
    CONSTRAINT `FK_SesionesEntrenamiento_Rutinas` FOREIGN KEY (`RutinaId`) REFERENCES `RutinasPlan` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesEntrenamiento' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesEntrenamiento` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `SesionesEntrenamiento` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesEntrenamiento' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesEntrenamiento` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesEntrenamiento' AND INDEX_NAME = 'IX_SesionesEntrenamiento_UsuarioId_Fecha');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesEntrenamiento` ADD KEY `IX_SesionesEntrenamiento_UsuarioId_Fecha` (`UsuarioId`, `Fecha`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesEntrenamiento' AND CONSTRAINT_NAME = 'FK_SesionesEntrenamiento_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesEntrenamiento` ADD CONSTRAINT `FK_SesionesEntrenamiento_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
