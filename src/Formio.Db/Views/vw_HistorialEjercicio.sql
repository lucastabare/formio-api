CREATE OR REPLACE VIEW `vw_HistorialEjercicio` AS
SELECT
    s.`UsuarioId`                                                           AS `UsuarioId`,
    se.`EjercicioId`                                                        AS `EjercicioId`,
    s.`Id`                                                                  AS `SesionId`,
    s.`Fecha`                                                               AS `Fecha`,
    MAX(se.`PesoKg`)                                                        AS `MejorPesoKg`,
    CAST(COALESCE(SUM(se.`Reps`), 0) AS SIGNED)                             AS `RepsTotales`,
    COALESCE(SUM(COALESCE(se.`PesoKg`, 0) * COALESCE(se.`Reps`, 0)), 0)     AS `VolumenKg`,
    COUNT(*)                                                                AS `Series`
FROM `SeriesEntrenamiento` se
INNER JOIN `SesionesEntrenamiento` s ON s.`Id` = se.`SesionId`
WHERE s.`Estado` = 2 AND se.`EjercicioId` IS NOT NULL
GROUP BY s.`UsuarioId`, se.`EjercicioId`, s.`Id`, s.`Fecha`;
