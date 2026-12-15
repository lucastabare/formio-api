CREATE TABLE IF NOT EXISTS `Perfiles` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Edad` INT NULL,
    `Sexo` INT NULL,
    `AlturaCm` DECIMAL(5,1) NULL,
    `NivelActividad` INT NOT NULL DEFAULT 2,
    `PesoObjetivoKg` DECIMAL(5,2) NULL,
    `RitmoObjetivoKgSemana` DECIMAL(3,2) NOT NULL DEFAULT 0.50,
    `DiasGymTexto` VARCHAR(20) NOT NULL DEFAULT '1,3,5',
    `HoraGym` TIME(6) NOT NULL DEFAULT '19:00:00',
    `DiaCardio` INT NULL,
    `HoraLimitePeso` TIME(6) NOT NULL DEFAULT '10:00:00',
    `HoraRecordatorioComidas` TIME(6) NOT NULL DEFAULT '21:00:00',
    `HoraDaily` TIME(6) NOT NULL DEFAULT '09:30:00',
    `DiasDailyTexto` VARCHAR(20) NOT NULL DEFAULT '1,2,3,4,5',
    `TieneCinta` TINYINT(1) NOT NULL DEFAULT 1,
    `PesoInicialManualKg` DECIMAL(5,2) NULL,
    `FechaPesoInicialManual` DATE NULL,
    `PesoActualKg` DECIMAL(5,2) NULL,
    `PesoInicialKg` DECIMAL(5,2) NULL,
    `FechaPesoInicial` DATE NULL,
    `PesoMinimoKg` DECIMAL(5,2) NULL,
    `Imc` DECIMAL(4,1) NULL,
    `TmbKcal` INT NULL,
    `TdeeKcal` INT NULL,
    `KcalObjetivo` INT NULL,
    `ProteinaObjetivoG` INT NULL,
    `PorcentajeGrasa` DECIMAL(4,1) NULL,
    `KgBajados` DECIMAL(5,2) NULL,
    `KgParaObjetivo` DECIMAL(5,2) NULL,
    `ProgresoObjetivoPct` DECIMAL(4,1) NULL,
    `FechaCalculo` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Perfiles_UsuarioId` (`UsuarioId`),
    CONSTRAINT `FK_Perfiles_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Columnas agregadas después de la primera versión (daily y cinta, peso de partida). Solo corren si faltan.

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'HoraDaily');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `HoraDaily` TIME(6) NOT NULL DEFAULT ''09:30:00'' AFTER `HoraRecordatorioComidas`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'DiasDailyTexto');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `DiasDailyTexto` VARCHAR(20) NOT NULL DEFAULT ''1,2,3,4,5'' AFTER `HoraDaily`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'TieneCinta');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `TieneCinta` TINYINT(1) NOT NULL DEFAULT 1 AFTER `DiasDailyTexto`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'PesoInicialManualKg');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `PesoInicialManualKg` DECIMAL(5,2) NULL AFTER `TieneCinta`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'FechaPesoInicialManual');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `FechaPesoInicialManual` DATE NULL AFTER `PesoInicialManualKg`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;

SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Perfiles' AND COLUMN_NAME = 'FechaPesoInicial');
SET @sentencia = IF(@falta, 'ALTER TABLE `Perfiles` ADD COLUMN `FechaPesoInicial` DATE NULL AFTER `PesoInicialKg`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
