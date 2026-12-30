-- Semilla inicial del dueño (usuario más antiguo): solo si no tiene ninguno. Después cada alumno la edita desde
-- PUT /api/perfil/alimentos-no-consumidos. Los alumnos nuevos empiezan con la lista vacía.
INSERT INTO `AlimentosNoConsumidos` (`Id`, `UsuarioId`, `Nombre`, `ExcepcionesTexto`, `Orden`)
SELECT UUID(), duenio.`Id`, semilla.`Nombre`, semilla.`ExcepcionesTexto`, semilla.`Orden`
FROM (
    SELECT 'Palta' AS `Nombre`, NULL AS `ExcepcionesTexto`, 1 AS `Orden`
    UNION ALL SELECT 'Crema', NULL, 2
    UNION ALL SELECT 'Queso crema', NULL, 3
    UNION ALL SELECT 'Pescados', 'merluza,salmón,atún', 4
) AS semilla
CROSS JOIN (SELECT `Id` FROM `Usuarios` ORDER BY `FechaCreacion` LIMIT 1) AS duenio
WHERE NOT EXISTS (SELECT 1 FROM `AlimentosNoConsumidos` a WHERE a.`UsuarioId` = duenio.`Id`);
