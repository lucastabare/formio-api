CREATE TABLE IF NOT EXISTS `Usuarios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Email` VARCHAR(256) NOT NULL,
    `PasswordHash` VARCHAR(100) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaUltimoLogin` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Usuarios_Email` (`Email`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: datos personales, estado y profe. Solo corren si faltan.

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'Nombre');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `Nombre` VARCHAR(60) NOT NULL DEFAULT '''' AFTER `PasswordHash`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'Apellido');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `Apellido` VARCHAR(60) NOT NULL DEFAULT '''' AFTER `Nombre`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'Telefono');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `Telefono` VARCHAR(30) NULL AFTER `Apellido`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'Activo');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `Activo` TINYINT(1) NOT NULL DEFAULT 1 AFTER `Telefono`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'DebeCambiarPassword');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `DebeCambiarPassword` TINYINT(1) NOT NULL DEFAULT 0 AFTER `Activo`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'ProfeId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `ProfeId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `DebeCambiarPassword`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'CreadoPorId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `CreadoPorId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `ProfeId`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND COLUMN_NAME = 'FechaDesactivacion');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD COLUMN `FechaDesactivacion` DATETIME(6) NULL AFTER `FechaUltimoLogin`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

-- El dueño (único usuario antes del multiusuario) toma como nombre la parte del email antes de la @.
UPDATE `Usuarios` SET `Nombre` = LEFT(SUBSTRING_INDEX(`Email`, '@', 1), 60) WHERE `Nombre` = '';

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND INDEX_NAME = 'IX_Usuarios_ProfeId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD KEY `IX_Usuarios_ProfeId` (`ProfeId`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.TABLE_CONSTRAINTS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Usuarios' AND CONSTRAINT_NAME = 'FK_Usuarios_Profe');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Usuarios` ADD CONSTRAINT `FK_Usuarios_Profe` FOREIGN KEY (`ProfeId`) REFERENCES `Usuarios` (`Id`) ON DELETE SET NULL', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
