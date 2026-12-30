CREATE TABLE IF NOT EXISTS `Ejercicios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Fuente` VARCHAR(40) NOT NULL,
    `IdExterno` VARCHAR(120) NOT NULL,
    `Nombre` VARCHAR(200) NOT NULL,
    `NombreEs` VARCHAR(200) NULL,
    `GrupoMuscular` VARCHAR(60) NULL,
    `GrupoMuscularEs` VARCHAR(60) NULL,
    `MusculosSecundarios` VARCHAR(300) NULL,
    `Equipamiento` VARCHAR(60) NULL,
    `EquipamientoEs` VARCHAR(60) NULL,
    `Nivel` VARCHAR(30) NULL,
    `Categoria` VARCHAR(40) NULL,
    `Mecanica` VARCHAR(30) NULL,
    `Instrucciones` TEXT NULL,
    `InstruccionesEs` TEXT NULL,
    `Imagen1Key` VARCHAR(300) NULL,
    `Imagen2Key` VARCHAR(300) NULL,
    `FechaImportacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Ejercicios_Fuente_IdExterno` (`Fuente`, `IdExterno`),
    KEY `IX_Ejercicios_GrupoMuscular` (`GrupoMuscular`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: origen (1 catálogo free-exercise-db, 2 global del admin, 3 propio de un profe), quién lo cargó y si el
-- admin corrigió los textos en español de uno del catálogo (la importación ya no los pisa). CreadoPorId sin FK: el
-- ejercicio no depende de que el usuario siga existiendo.
SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Ejercicios' AND COLUMN_NAME = 'Origen');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Ejercicios` ADD COLUMN `Origen` INT NOT NULL DEFAULT 1 AFTER `FechaImportacion`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Ejercicios' AND COLUMN_NAME = 'CreadoPorId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Ejercicios` ADD COLUMN `CreadoPorId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `Origen`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Ejercicios' AND COLUMN_NAME = 'FechaModificacion');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Ejercicios` ADD COLUMN `FechaModificacion` DATETIME(6) NULL AFTER `CreadoPorId`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Ejercicios' AND COLUMN_NAME = 'Corregido');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Ejercicios` ADD COLUMN `Corregido` TINYINT(1) NOT NULL DEFAULT 0 AFTER `FechaModificacion`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.STATISTICS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Ejercicios' AND INDEX_NAME = 'IX_Ejercicios_Origen_CreadoPorId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Ejercicios` ADD KEY `IX_Ejercicios_Origen_CreadoPorId` (`Origen`, `CreadoPorId`)', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
