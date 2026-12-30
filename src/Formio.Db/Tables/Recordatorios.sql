CREATE TABLE IF NOT EXISTS `Recordatorios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `Tipo` INT NOT NULL,
    `FechaHoraProgramada` DATETIME(6) NOT NULL,
    `Estado` INT NOT NULL,
    `FechaCumplido` DATETIME(6) NULL,
    `FechaNotificado` DATETIME(6) NULL,
    `NotificacionId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `Entregado` TINYINT(1) NOT NULL,
    `FechaEntregado` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Recordatorios_Notificaciones` FOREIGN KEY (`NotificacionId`) REFERENCES `Notificaciones` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Recordatorios' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Recordatorios` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `Recordatorios` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Recordatorios' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Recordatorios` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Recordatorios' AND INDEX_NAME = 'UX_Recordatorios_UsuarioId_Fecha_Tipo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Recordatorios` ADD UNIQUE KEY `UX_Recordatorios_UsuarioId_Fecha_Tipo` (`UsuarioId`, `Fecha`, `Tipo`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Recordatorios' AND CONSTRAINT_NAME = 'FK_Recordatorios_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Recordatorios` ADD CONSTRAINT `FK_Recordatorios_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Recordatorios' AND INDEX_NAME = 'UX_Recordatorios_Fecha_Tipo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Recordatorios` DROP INDEX `UX_Recordatorios_Fecha_Tipo`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
