CREATE TABLE IF NOT EXISTS `Pesajes` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    `Fecha` DATE NOT NULL,
    `PesoKg` DECIMAL(5,2) NOT NULL,
    `Nota` VARCHAR(500) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Pesajes_Fecha` (`Fecha`),
    KEY `IX_Pesajes_FechaHora` (`FechaHora`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Pesajes' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Pesajes` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `Pesajes` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Pesajes' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Pesajes` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Pesajes' AND INDEX_NAME = 'IX_Pesajes_UsuarioId_Fecha');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Pesajes` ADD KEY `IX_Pesajes_UsuarioId_Fecha` (`UsuarioId`, `Fecha`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Pesajes' AND CONSTRAINT_NAME = 'FK_Pesajes_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Pesajes` ADD CONSTRAINT `FK_Pesajes_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
