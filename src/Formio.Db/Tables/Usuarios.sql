CREATE TABLE IF NOT EXISTS `Usuarios` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Email` VARCHAR(256) NOT NULL,
    `PasswordHash` VARCHAR(100) NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaUltimoLogin` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Usuarios_Email` (`Email`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
