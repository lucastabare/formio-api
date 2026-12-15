-- Semilla inicial: solo si la lista está vacía. Después se edita desde PUT /api/perfil/alimentos-no-consumidos.
INSERT INTO `AlimentosNoConsumidos` (`Id`, `Nombre`, `ExcepcionesTexto`, `Orden`)
SELECT UUID(), semilla.`Nombre`, semilla.`ExcepcionesTexto`, semilla.`Orden`
FROM (
    SELECT 'Palta' AS `Nombre`, NULL AS `ExcepcionesTexto`, 1 AS `Orden`
    UNION ALL SELECT 'Crema', NULL, 2
    UNION ALL SELECT 'Queso crema', NULL, 3
    UNION ALL SELECT 'Pescados', 'merluza,salmón,atún', 4
) AS semilla
WHERE NOT EXISTS (SELECT 1 FROM `AlimentosNoConsumidos`);
