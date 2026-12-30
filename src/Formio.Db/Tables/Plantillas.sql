-- Plantillas de entrenamiento por semanas: propias de un profe (PropietarioId) o globales del admin (Global = 1,
-- PropietarioId NULL). PropietarioId y CreadoPorId sin FK: los usuarios no se borran y la plantilla no depende de eso.
CREATE TABLE IF NOT EXISTS `Plantillas` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Nombre` VARCHAR(100) NOT NULL,
    `Descripcion` VARCHAR(1000) NULL,
    `Objetivo` INT NOT NULL,
    `Nivel` INT NOT NULL,
    `Global` TINYINT(1) NOT NULL,
    `PropietarioId` CHAR(36) COLLATE utf8mb4_bin NULL,
    `CreadoPorId` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `FechaCreacion` DATETIME(6) NOT NULL,
    `FechaModificacion` DATETIME(6) NOT NULL,
    PRIMARY KEY (`Id`),
    KEY `IX_Plantillas_PropietarioId` (`PropietarioId`),
    KEY `IX_Plantillas_Global` (`Global`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
