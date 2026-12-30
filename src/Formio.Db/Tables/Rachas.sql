CREATE TABLE IF NOT EXISTS `Rachas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Tipo` INT NOT NULL,
    `Actual` INT NOT NULL,
    `Mejor` INT NOT NULL,
    `UltimaFecha` DATE NULL,
    `FechaCalculo` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Rachas' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Rachas` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `Rachas` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Rachas' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Rachas` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Rachas' AND INDEX_NAME = 'UX_Rachas_UsuarioId_Tipo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Rachas` ADD UNIQUE KEY `UX_Rachas_UsuarioId_Tipo` (`UsuarioId`, `Tipo`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Rachas' AND CONSTRAINT_NAME = 'FK_Rachas_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Rachas` ADD CONSTRAINT `FK_Rachas_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Rachas' AND INDEX_NAME = 'UX_Rachas_Tipo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Rachas` DROP INDEX `UX_Rachas_Tipo`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
