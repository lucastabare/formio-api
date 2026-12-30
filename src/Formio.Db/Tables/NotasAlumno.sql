-- Notas privadas del profe (o del admin) sobre un alumno. El alumno nunca las ve.
CREATE TABLE IF NOT EXISTS `NotasAlumno` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `AlumnoId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `AutorId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Texto` TEXT NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaModificacion` DATETIME(6) NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_NotasAlumno_AlumnoId_FechaCreacion` (`AlumnoId`, `FechaCreacion`),
    CONSTRAINT `FK_NotasAlumno_Usuarios` FOREIGN KEY (`AlumnoId`) REFERENCES `Usuarios` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
