CREATE TABLE IF NOT EXISTS `PlanesEntrenamiento` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `FechaInicio` DATE NOT NULL,
    `Activo` TINYINT(1) NOT NULL,
    `Descripcion` VARCHAR(500) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_PlanesEntrenamiento_Activo` (`Activo`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `PlanesEntrenamiento` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND INDEX_NAME = 'IX_PlanesEntrenamiento_UsuarioId_Activo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD KEY `IX_PlanesEntrenamiento_UsuarioId_Activo` (`UsuarioId`, `Activo`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND CONSTRAINT_NAME = 'FK_PlanesEntrenamiento_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD CONSTRAINT `FK_PlanesEntrenamiento_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

-- Planes asignados (copia de una plantilla por semanas). Los existentes quedan como generados (Origen = 1).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'Origen');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `Origen` INT NOT NULL DEFAULT 1 AFTER `FechaCreacion`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'PlantillaId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `PlantillaId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Origen`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'Nombre');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `Nombre` VARCHAR(100) NULL AFTER `PlantillaId`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'CantidadSemanas');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `CantidadSemanas` INT NULL AFTER `Nombre`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'AsignadoPorId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `AsignadoPorId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `CantidadSemanas`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'FechaFin');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `FechaFin` DATE NULL AFTER `AsignadoPorId`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND COLUMN_NAME = 'FechaModificacion');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD COLUMN `FechaModificacion` DATETIME(6) NULL AFTER `FechaFin`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PlanesEntrenamiento' AND INDEX_NAME = 'IX_PlanesEntrenamiento_PlantillaId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `PlanesEntrenamiento` ADD KEY `IX_PlanesEntrenamiento_PlantillaId` (`PlantillaId`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
