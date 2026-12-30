CREATE TABLE IF NOT EXISTS `UsuarioRoles` (
    `UsuarioId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `RolId` INT NOT NULL,
    PRIMARY KEY (`UsuarioId`, `RolId`),
    KEY `IX_UsuarioRoles_RolId` (`RolId`),
    CONSTRAINT `FK_UsuarioRoles_Usuarios` FOREIGN KEY (`UsuarioId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_UsuarioRoles_Roles` FOREIGN KEY (`RolId`) REFERENCES `Roles` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Migración: el dueño (usuario más antiguo) queda admin + alumno si todavía no tiene roles. El seed de arranque lo asegura igual.
INSERT IGNORE INTO `UsuarioRoles` (`UsuarioId`, `RolId`)
SELECT duenio.`Id`, r.`Id`
FROM (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) AS duenio
CROSS JOIN `Roles` r
WHERE r.`Id` IN (1, 3)
  AND NOT EXISTS (SELECT 1 FROM `UsuarioRoles` x WHERE x.`UsuarioId` = duenio.`Id`);
