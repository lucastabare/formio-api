CREATE TABLE IF NOT EXISTS `ConversacionesCoach` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Titulo` VARCHAR(60) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaUltimoMensaje` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_ConversacionesCoach_FechaUltimoMensaje` (`FechaUltimoMensaje`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
