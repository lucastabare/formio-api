CREATE TABLE IF NOT EXISTS `AlimentosNoConsumidos` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Nombre` VARCHAR(100) NOT NULL,
    `ExcepcionesTexto` VARCHAR(500) NULL,
    `Orden` INT NOT NULL,
    PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'AlimentosNoConsumidos' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `AlimentosNoConsumidos` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `AlimentosNoConsumidos` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'AlimentosNoConsumidos' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `AlimentosNoConsumidos` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'AlimentosNoConsumidos' AND INDEX_NAME = 'IX_AlimentosNoConsumidos_UsuarioId_Orden');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `AlimentosNoConsumidos` ADD KEY `IX_AlimentosNoConsumidos_UsuarioId_Orden` (`UsuarioId`, `Orden`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'AlimentosNoConsumidos' AND CONSTRAINT_NAME = 'FK_AlimentosNoConsumidos_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `AlimentosNoConsumidos` ADD CONSTRAINT `FK_AlimentosNoConsumidos_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
