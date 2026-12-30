CREATE TABLE IF NOT EXISTS `SesionesCinta` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fecha` DATE NOT NULL,
    `FechaHoraInicio` DATETIME(6) NOT NULL,
    `Minutos` INT NOT NULL,
    `VelocidadKmh` DECIMAL(3,1) NOT NULL,
    `InclinacionPct` DECIMAL(3,1) NOT NULL,
    `PesoKgUsado` DECIMAL(5,2) NOT NULL,
    `KcalEstimadas` DECIMAL(6,1) NOT NULL,
    `Nota` VARCHAR(500) NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_SesionesCinta_Fecha` (`Fecha`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: dueño de cada fila. Las filas anteriores quedan del usuario más antiguo (el dueño).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesCinta' AND COLUMN_NAME = 'UsuarioId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesCinta` ADD COLUMN `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Id`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

UPDATE `SesionesCinta` SET `UsuarioId` = (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) WHERE `UsuarioId` IS NULL;

SET @aplicar = (SELECT COUNT(*) > 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesCinta' AND COLUMN_NAME = 'UsuarioId' AND IS_NULLABLE = 'YES');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesCinta` MODIFY `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesCinta' AND INDEX_NAME = 'IX_SesionesCinta_UsuarioId_Fecha');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesCinta` ADD KEY `IX_SesionesCinta_UsuarioId_Fecha` (`UsuarioId`, `Fecha`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SesionesCinta' AND CONSTRAINT_NAME = 'FK_SesionesCinta_Usuarios');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `SesionesCinta` ADD CONSTRAINT `FK_SesionesCinta_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
