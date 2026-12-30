CREATE TABLE IF NOT EXISTS `Alimentos` (
    `Id` CHAR(36) COLLATE utf8mb4_bin NOT NULL,
    `Nombre` VARCHAR(120) NOT NULL,
    `Categoria` VARCHAR(60) NOT NULL,
    `KcalPor100g` DECIMAL(7,2) NOT NULL,
    `ProteinaPor100g` DECIMAL(7,2) NOT NULL,
    `CarbohidratosPor100g` DECIMAL(7,2) NOT NULL,
    `GrasaPor100g` DECIMAL(7,2) NOT NULL,
    `FibraPor100g` DECIMAL(7,2) NULL,
    `GramosPorUnidad` DECIMAL(7,2) NULL,
    `NombreUnidad` VARCHAR(40) NULL,
    `EsPersonalizado` TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Alimentos_Nombre` (`Nombre`),
    KEY `IX_Alimentos_Categoria` (`Categoria`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Multiusuario: quién cargó un alimento personalizado (el catálogo es compartido; sin FK para no atarlo a un usuario).
SET @aplicar = (SELECT COUNT(*) = 0 FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Alimentos' AND COLUMN_NAME = 'CreadoPorId');
SET @sentencia = IF(@aplicar, 'ALTER TABLE `Alimentos` ADD COLUMN `CreadoPorId` CHAR(36) COLLATE utf8mb4_bin NULL AFTER `EsPersonalizado`', 'DO 0');
PREPARE alterar FROM @sentencia;
EXECUTE alterar;
DEALLOCATE PREPARE alterar;
