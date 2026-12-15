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
    UNIQUE KEY `UX_Recordatorios_Fecha_Tipo` (`Fecha`, `Tipo`),
    CONSTRAINT `FK_Recordatorios_Notificaciones` FOREIGN KEY (`NotificacionId`) REFERENCES `Notificaciones` (`Id`) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
