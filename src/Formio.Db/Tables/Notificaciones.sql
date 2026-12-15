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
