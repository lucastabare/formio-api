CREATE TABLE IF NOT EXISTS `ConversacionesCoach` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Titulo` VARCHAR(60) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaUltimoMensaje` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_ConversacionesCoach_FechaUltimoMensaje` (`FechaUltimoMensaje`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ConversacionesCoach' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ConversacionesCoach` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `ConversacionesCoach` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ConversacionesCoach' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ConversacionesCoach` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ConversacionesCoach' AND INDEX_NAME = 'IX_ConversacionesCoach_UsuarioId_FechaUltimoMensaje');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ConversacionesCoach` ADD KEY `IX_ConversacionesCoach_UsuarioId_FechaUltimoMensaje` (`UsuarioId`, `FechaUltimoMensaje`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ConversacionesCoach' AND CONSTRAINT_NAME = 'FK_ConversacionesCoach_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `ConversacionesCoach` ADD CONSTRAINT `FK_ConversacionesCoach_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
