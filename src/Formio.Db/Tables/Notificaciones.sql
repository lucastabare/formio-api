CREATE TABLE IF NOT EXISTS `Notificaciones` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Tipo` INT NOT NULL,
    `Titulo` VARCHAR(120) NOT NULL,
    `Mensaje` VARCHAR(500) NOT NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    `Leida` TINYINT(1) NOT NULL,
    `FechaLectura` DATETIME(6) NULL,
    `RecordatorioId` CHAR(36) COLLATE utf8mb4_bin NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Notificaciones_Leida` (`Leida`, `FechaHora`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Notificaciones' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Notificaciones` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `Notificaciones` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Notificaciones' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Notificaciones` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Notificaciones' AND INDEX_NAME = 'IX_Notificaciones_UsuarioId_FechaHora');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Notificaciones` ADD KEY `IX_Notificaciones_UsuarioId_FechaHora` (`UsuarioId`, `FechaHora`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Notificaciones' AND CONSTRAINT_NAME = 'FK_Notificaciones_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Notificaciones` ADD CONSTRAINT `FK_Notificaciones_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
