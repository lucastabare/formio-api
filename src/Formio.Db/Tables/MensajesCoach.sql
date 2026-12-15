CREATE TABLE IF NOT EXISTS `MensajesCoach` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `ConversacionId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Rol` INT NOT NULL,
    `Texto` TEXT NOT NULL,
    `RecetaJson` JSON NULL,
    `FechaHora` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_MensajesCoach_ConversacionId` (`ConversacionId`, `FechaHora`),
    CONSTRAINT `FK_MensajesCoach_Conversaciones` FOREIGN KEY (`ConversacionId`) REFERENCES `ConversacionesCoach` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- RecetaJson: receta que propuso el coach (contrato de taller-ya-ia). Se agrega en bases creadas antes de la columna.
SET @falta = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'MensajesCoach' AND COLUMN_NAME = 'RecetaJson');
SET @sentencia = IF(@falta, 'ALTER TABLE `MensajesCoach` ADD COLUMN `RecetaJson` JSON NULL AFTER `Texto`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
