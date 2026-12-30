CREATE TABLE IF NOT EXISTS `RutinasPlan` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `PlanId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Codigo` VARCHAR(20) NOT NULL,
    `Nombre` VARCHAR(100) NOT NULL,
    `Orden` INT NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_RutinasPlan_PlanId` (`PlanId`),
    CONSTRAINT `FK_RutinasPlan_Planes` FOREIGN KEY (`PlanId`) REFERENCES `PlanesEntrenamiento` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Planes asignados: semana de la rutina, día sugerido y archivada (sacada del plan pero con sesiones).

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinasPlan' AND COLUMN_NAME = 'Semana');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinasPlan` ADD COLUMN `Semana` INT NULL AFTER `Orden`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinasPlan' AND COLUMN_NAME = 'DiaSugerido');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinasPlan` ADD COLUMN `DiaSugerido` INT NULL AFTER `Semana`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'RutinasPlan' AND COLUMN_NAME = 'Archivada');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `RutinasPlan` ADD COLUMN `Archivada` TINYINT(1) NOT NULL DEFAULT 0 AFTER `DiaSugerido`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
