CREATE TABLE IF NOT EXISTS `RefreshTokens` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `TokenHash` VARCHAR(64) NOT NULL,
    `FechaExpiracion` DATETIME(6) NOT NULL,
    `FechaRevocacion` DATETIME(6) NULL,
    `ReemplazadoPorId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_RefreshTokens_TokenHash` (`TokenHash`),
    KEY `IX_RefreshTokens_UsuarioId` (`UsuarioId`, `FechaRevocacion`),
    CONSTRAINT `FK_RefreshTokens_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
