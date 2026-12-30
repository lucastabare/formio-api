CREATE TABLE IF NOT EXISTS `Roles` (
    `Id` INT NOT NULL,
    `Nombre` VARCHAR(20) NOT NULL,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Roles_Nombre` (`Nombre`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Catálogo fijo (enum RolUsuario): 1 admin, 2 profe, 3 alumno.
INSERT IGNORE INTO `Roles` (`Id`, `Nombre`) VALUES (1, 'admin'), (2, 'profe'), (3, 'alumno');
