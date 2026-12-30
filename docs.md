# Formio

Documento único del proyecto: API (`formio-api`), integración IA (`taller-ya-ia`) y app Android (`formio-app`).
Cada fase se especifica acá antes de codearse y se actualiza al terminarla con lo que realmente quedó.

| Fase | Alcance | Estado |
|---|---|---|
| 1 | Fundaciones, base de datos, seguridad y auth | implementada |
| 2 | Perfil, balanza y mediciones | implementada |
| 3 | Alimentos, comidas y estimación con IA | implementada |
| 4 | Gimnasio: catálogo, plan, sesiones y racha | implementada |
| 5 | Coach IA | implementada |
| 6 | Notificaciones y recordatorios | implementada |
| 7 | Dashboard | implementada |
| 8 | CI/CD | implementada |
| 9 | Peso de partida y progreso, historial de calorías, cinta en casa | implementada |

---

## 1. Visión

Formio es una API personal, de un solo usuario (el dueño), para seguir el descenso de peso:
peso diario, comidas y calorías, mediciones corporales y gimnasio. Calcula los objetivos
(TMB, TDEE, kcal y proteína), arma un plan de gimnasio de bajo impacto para principiante con
sobrepeso, recuerda las cosas que faltan cargar y ofrece un coach IA que conoce el contexto del día.

La consume una sola app Android (`formio-app`). La app nunca habla directo con la IA ni con MinIO:
todo pasa por esta API.

No hay registro, multiusuario ni panel web.

## 2. Arquitectura

Misma arquitectura que TallerYa.

```
formio-api/
├── src/
│   ├── Formio.Domain          entidades, reglas de negocio, eventos de dominio, cálculos puros
│   ├── Formio.Application     CQRS con MediatR: comandos, consultas, handlers de eventos, validadores
│   ├── Formio.Infrastructure  EF Core (escritura), Dapper (lecturas), Hangfire, MinIO, cliente IA, JWT, BCrypt
│   ├── Formio.Api             Controllers, middlewares (api key, errores), arranque
│   └── Formio.Db              proyecto de base de datos: scripts .sql versionados y su runner
├── tests/
│   ├── Formio.Domain.UnitTests       cálculos (TMB, US Navy, media móvil, ritmo, logros, racha, ACSM, MET), plan A/B,
│   │                                 progresión, plan de cinta, entidades
│   └── Formio.Application.UnitTests  cadenas de eventos con MediatR real + EF InMemory, auth, estimador, api key, secrets;
│                                     integración con SQLite en memoria (foreign_keys=ON) y modelo de EF vs FKs de los scripts
├── deploy                    docker-compose.yml del VPS (formio-api, formio-minio y el init del bucket)
├── .github/workflows          CI y deploy
├── Dockerfile
└── docs.md
```

- **.NET 10** (`global.json` fija el SDK 10.0.4xx), `TreatWarningsAsErrors`, paquetes centralizados en `Directory.Packages.props`.
- **CQRS con MediatR.** Los controllers solo traducen HTTP ↔ `IRequest`. Comandos escriben con **EF Core**
  (Pomelo/MySQL, con `QuerySplittingBehavior.SplitQuery` por defecto: los `Include` de colecciones van en consultas
  separadas); consultas leen con **Dapper** sobre tablas y vistas. Excepción: plan, rutina del día y sesión
  leen con EF (sin tracking) porque arman el agregado completo y reutilizan las reglas de dominio para sugerir cargas.
- **FluentValidation** en un `ValidationBehavior` del pipeline: un request inválido devuelve 400 sin llegar al handler.
- **Event driven.** Las entidades acumulan eventos de dominio (`INotification`). `FormioDbContext.SaveChangesAsync`
  guarda y después publica los eventos; los efectos secundarios viven en handlers separados.
- **Result pattern.** Los handlers devuelven `Result` / `Result<T>`; el controller lo traduce al envelope.
- **Controllers** en `Formio.Api/Controllers`, nada de Minimal APIs.
- **Hora.** Todo lo de negocio (fecha del pesaje, de la comida, del día) se guarda en hora local de
  `America/Argentina/Cordoba`. Las fechas de auditoría (`FechaCreacion`) van en UTC. `IReloj` es la única fuente de "ahora".
- **Enums** viajan como string camelCase.

### Envelope de respuesta

```json
{ "success": true, "data": { }, "error": null, "traceId": "..." }
{ "success": false, "data": null, "error": { "code": "VALIDACION", "message": "...", "details": [ { "campo": "pesoKg", "mensaje": "..." } ] }, "traceId": "..." }
```

| Tipo de error | HTTP |
|---|---|
| Validación | 400 |
| No autorizado | 401 |
| Prohibido | 403 |
| No encontrado | 404 |
| Conflicto | 409 |
| Servicio externo no disponible (IA, MinIO) | 503 |
| Interno | 500 |

### Base de datos

- MySQL 8.4. **Sin EF Migrations.** `Formio.Db` es una consola que aplica scripts idempotentes en el orden de `manifest.json`:
  `Tables` → `Views` → `PostDeploy`. Un script se aplica si su hash cambió (tabla de control `__HistorialEsquema`).
- Un archivo por objeto, nombrado por el objeto, sin prefijos numéricos: `Tables/Pesajes.sql`, `Views/vw_HistorialEjercicio.sql`,
  `PostDeploy/Alimentos.sql`. Un cambio de columna se agrega al script de la tabla con un `ALTER` condicional.
- Tablas en PascalCase en español. Ids `CHAR(36)` (GUID).
- Hangfire crea sus propias tablas con prefijo `Hangfire`.
- **Claves foráneas también en el modelo de EF.** Cada `FOREIGN KEY` de `Tables/*.sql` está declarada en
  `Configuraciones.cs` con el mismo `ON DELETE` (aunque la entidad no tenga navegación): así EF ordena los INSERT de un
  mismo `SaveChanges` (padre antes que hijo). Hoy son 11: `Perfiles`→`Usuarios` (1-1), `RefreshTokens`→`Usuarios`,
  `ComidaItems`→`Comidas` y →`Alimentos`, `RutinasPlan`→`PlanesEntrenamiento`, `RutinaEjercicios`→`RutinasPlan` y
  →`Ejercicios`, `SesionesEntrenamiento`→`RutinasPlan`, `SeriesEntrenamiento`→`SesionesEntrenamiento`,
  `Recordatorios`→`Notificaciones` y `MensajesCoach`→`ConversacionesCoach`. `Pesajes`, `Mediciones`, `Logros`,
  `Notificaciones` y el resto no tienen FK (un solo usuario, sin `UsuarioId`).
  `ModeloEfTests` falla si una FK nueva en un script no está en el modelo (o al revés), y los tests de integración
  corren las altas de cada agregado contra SQLite en memoria con `foreign_keys=ON`.

```
dotnet run --project src/Formio.Db -- --connection "Server=...;Database=formio;User Id=...;Password=..."
dotnet run --project src/Formio.Db -- --dry-run
```

## 3. Modelo de datos

Decimales: peso `DECIMAL(5,2)`, medidas `DECIMAL(5,1)`, nutrientes `DECIMAL(7,2)`.

| Tabla | Columnas principales | Notas |
|---|---|---|
| `Usuarios` | Id, Email, PasswordHash, FechaCreacion, FechaUltimoLogin | Una sola fila, la crea el seed de arranque |
| `RefreshTokens` | Id, UsuarioId, TokenHash, FechaExpiracion, FechaRevocacion, ReemplazadoPorId, FechaCreacion | Se guarda el SHA-256 del token, nunca el token |
| `Perfiles` | Id, UsuarioId, Edad, Sexo, AlturaCm, NivelActividad, PesoObjetivoKg, RitmoObjetivoKgSemana, DiasGym, HoraGym, DiaCardio, HoraLimitePeso, HoraRecordatorioComidas, PesoInicialManualKg, FechaPesoInicialManual, HoraDaily, DiasDailyTexto, TieneCinta · calculados: PesoActualKg, PesoInicialKg, FechaPesoInicial, PesoMinimoKg, Imc, TmbKcal, TdeeKcal, KcalObjetivo, ProteinaObjetivoG, PorcentajeGrasa, KgBajados, ProgresoObjetivoPct, FechaCalculo | Los calculados los escriben los handlers de eventos. `PesoInicialKg`/`FechaPesoInicial` son los efectivos: los manuales si están cargados, si no el primer pesaje. Daily: default 09:30, lunes a viernes (`1,2,3,4,5`), `TieneCinta` default 1 |
| `AlimentosNoConsumidos` | Id, Nombre, Excepciones, Orden | `Excepciones`: lo único permitido de esa categoría (ej. pescados: merluza, salmón, atún) |
| `Pesajes` | Id, FechaHora, Fecha, PesoKg, Nota | `Fecha` = día local de `FechaHora` |
| `Mediciones` | Id, Fecha, CinturaCm, CuelloCm, CaderaCm, PechoCm, BrazoCm, MusloCm, PorcentajeGrasa, Nota | `PorcentajeGrasa` lo calcula el handler |
| `Logros` | Id, Tipo, Titulo, Descripcion, Valor, Fecha | |
| `Alimentos` | Id, Nombre, Categoria, KcalPor100g, ProteinaPor100g, CarbohidratosPor100g, GrasaPor100g, FibraPor100g, GramosPorUnidad, NombreUnidad, EsPersonalizado | Nombre único |
| `Comidas` | Id, Fecha, Tipo, Hora, Nota, KcalTotal, ProteinaG, CarbohidratosG, GrasaG | |
| `ComidaItems` | Id, ComidaId, AlimentoId, Descripcion, Gramos, Kcal, ProteinaG, CarbohidratosG, GrasaG, Origen | `AlimentoId` nulo si vino libre |
| `ResumenesDiarios` | Fecha (PK), KcalConsumidas, ProteinaG, CarbohidratosG, GrasaG, CantidadComidas, KcalObjetivo, ProteinaObjetivoG, KcalQuemadasCinta, KcalQuemadasGym | Las kcal consumidas las recalcula el handler de comidas; las quemadas, el de actividad (cinta y gym). Nace con la primera comida o la primera actividad del día |
| `Ejercicios` | Id, Fuente, IdExterno, Nombre, NombreEs, GrupoMuscular, GrupoMuscularEs, MusculosSecundarios, Equipamiento, EquipamientoEs, Nivel, Categoria, Mecanica, Instrucciones, InstruccionesEs, Imagen1Key, Imagen2Key, FechaImportacion | Único por (Fuente, IdExterno) |
| `PlanesEntrenamiento` | Id, FechaInicio, Activo, Descripcion | Un solo plan activo |
| `RutinasPlan` | Id, PlanId, Codigo, Nombre, Orden | Códigos `A`, `B`, `Cardio` |
| `RutinaEjercicios` | Id, RutinaId, Clave, Nombre, EjercicioId, Tipo, Orden, IncrementoKg, DuracionMinBase, EsCalentamiento, Notas | `Tipo`: fuerza, core, cardio. La entrada en calor no progresa |
| `SesionesEntrenamiento` | Id, Fecha, RutinaId, CodigoRutina, Semana, FechaHoraInicio, FechaHoraFin, Estado, Nota | Estados: enCurso, completada, cancelada |
| `SeriesEntrenamiento` | Id, SesionId, RutinaEjercicioId, Clave, EjercicioId, NumeroSerie, PesoKg, Reps, DuracionSeg, FechaHora | |
| `SesionesCinta` | Id, Fecha, FechaHoraInicio, Minutos, VelocidadKmh, InclinacionPct, PesoKgUsado, KcalEstimadas, Nota, FechaCreacion | `Fecha` = día local de `FechaHoraInicio`. `PesoKgUsado`: el peso con el que se calcularon las kcal |
| `Rachas` | Id, Tipo, Actual, Mejor, UltimaFecha, FechaCalculo | Una fila `gym` y una `actividad` (cinta o gym) |
| `Recordatorios` | Id, Fecha, Tipo, FechaHoraProgramada, Estado, FechaCumplido, FechaNotificado, NotificacionId, Entregado | Único por (Fecha, Tipo). Tipos: peso, gym, comidas, cinta, cintaSeguimiento |
| `Notificaciones` | Id, Tipo, Titulo, Mensaje, FechaHora, Leida, FechaLectura, RecordatorioId | La campanita |
| `ConversacionesCoach` | Id, Titulo, FechaCreacion, FechaUltimoMensaje | |
| `MensajesCoach` | Id, ConversacionId, Rol, Texto, RecetaJson, FechaHora | Rol: usuario, coach. `RecetaJson` (JSON): la receta que propuso el coach, solo en mensajes del coach |

Vistas (lecturas con Dapper):

| Vista | Qué devuelve |
|---|---|
| `vw_HistorialEjercicio` | Por sesión completada y ejercicio: mejor peso, reps totales y volumen |

## 4. Reglas de negocio y cálculos

### Perfil

| Valor | Fórmula |
|---|---|
| IMC | kg / m² |
| TMB (Mifflin-St Jeor) | 10·kg + 6,25·cm − 5·edad + 5 (hombre) / − 161 (mujer) |
| TDEE | TMB × factor de actividad: sedentario 1,2 · ligero 1,375 · moderado 1,55 · activo 1,725 · muyActivo 1,9 |
| Déficit | ritmo (kg/semana) × 7700 / 7, con tope del 25 % del TDEE |
| Kcal objetivo | TDEE − déficit, con piso 1500 (hombre) / 1200 (mujer) y nunca más que el TDEE; redondeado a 10 |
| Proteína objetivo | 1,6 g × peso de referencia; referencia = peso actual si IMC < 30, si no el peso objetivo (o el peso para IMC 25 si no hay objetivo) |
| Kg bajados | peso inicial − peso actual |
| Progreso | (inicial − actual) / (inicial − objetivo) × 100, entre 0 y 100 |

Sin peso cargado, los calculados que dependen del peso quedan en `null`.
Edad 14–100, altura 120–230 cm, peso objetivo 35–250 kg, ritmo 0,1–1 kg/semana.

### Balanza

- Peso 30–300 kg. La fecha y hora no puede ser futura.
- **Media móvil de 7 días** para el día *d*: promedio de los pesos diarios (último de cada día) entre *d*−6 y *d*.
- **Tendencia semanal**: media móvil del último día con datos − media móvil de 7 días antes (kg/semana; negativo = baja).
- **Peso inicial**: el que se carga a mano en el perfil (`PUT /api/perfil/peso-inicial`); si no hay, el primer pesaje.
  **Mínimo**: el menor pesaje histórico.

### Peso de partida y progreso

- `PesoInicialKg` y `FechaPesoInicial` se editan juntos. Peso 30–300 kg; la fecha no puede ser futura (default hoy).
  Mandar `pesoKg: null` borra el valor manual y vuelve a tomarse el primer pesaje.
- Kg bajados, kg para el objetivo y % del camino usan el peso inicial efectivo (fórmulas de la sección Perfil).
- **Ritmo real** (kg/semana): pendiente de la regresión lineal de los pesos diarios (último de cada día) de los
  últimos 28 días, × 7. Necesita al menos 2 días con peso separados por 7 días o más; si no, `null`. Negativo = baja.
  No depende del rango pedido: siempre son las 4 semanas que terminan hoy.
- **Fecha estimada**: hoy + kg para el objetivo / |ritmo| semanas. `null` si el ritmo es `null` o ≥ 0, si ya llegó
  al objetivo o si da más de 10 años.

### Logros (los genera el handler de `PesoRegistradoEvent`)

- `kgBajado`: cada vez que se cruza un kg entero bajado respecto al peso inicial efectivo (1, 2, 3 … kg). Uno por kg, nunca repetido.
- `nuevoMinimo`: el pesaje es menor que el mínimo anterior (no aplica al primer pesaje).
- Cada logro crea además una notificación (`LogroObtenidoEvent`).

### Mediciones — % de grasa US Navy (cm)

- Hombre: 495 / (1,0324 − 0,19077·log10(cintura − cuello) + 0,15456·log10(altura)) − 450
- Mujer: 495 / (1,29579 − 0,35004·log10(cintura + cadera − cuello) + 0,22100·log10(altura)) − 450

Requiere perfil con sexo y altura, cintura y cuello (y cadera si es mujer). Si falta algo, `PorcentajeGrasa` queda `null`.

### Comidas

- Tipos: desayuno, almuerzo, merienda, cena, colación. Puede haber varias del mismo tipo en el día.
- Ítem: gramos 1–3000, kcal y macros ≥ 0. Si viene `alimentoId` sin kcal, se calculan del catálogo (valor por 100 g × gramos / 100).
- **Estimación por texto**: la API manda el texto a la IA junto con los alimentos que no come y recibe ítems.
  Cada ítem se intenta asociar a un alimento del catálogo por nombre. No guarda nada: devuelve ítems editables.
  Si la IA no está configurada o falla, usa el **estimador local** (cantidades y nombres contra el catálogo)
  y lo indica con `origen: "catalogo"`. Si tampoco reconoce nada, devuelve la lista vacía.
- El resumen diario compara consumido contra kcal y proteína objetivo del perfil.

**Historial de calorías.** Por día: kcal consumidas, kcal objetivo (la que quedó guardada ese día en el resumen; si no
hay, la actual del perfil), kcal quemadas en actividad (cinta + gym), **kcal netas** = consumidas − quemadas y
**balance** = netas − objetivo (negativo = por debajo del objetivo; `null` sin objetivo), y proteína consumida vs objetivo.
Los días sin comidas aparecen con `cantidadComidas: 0` y con `kcalNetas` y `balance` en `null`. El **promedio** del período se calcula solo sobre los días con
al menos una comida (`diasConRegistro`), para que un día sin cargar no parezca un día de ayuno.

**Gasto por actividad** (lo guarda el handler de actividad en `ResumenesDiarios`):
- Cinta: suma de `KcalEstimadas` de las sesiones del día (ecuación ACSM, ver Cinta).
- Gym: por sesión completada, MET × peso × horas. MET 3,5 para las rutinas de fuerza (`A`, `B`) y 5,0 para `Cardio`;
  la duración es inicio → fin, con tope de 180 min. Peso: el último pesaje hasta ese día (si no hay, el primero).

### Gimnasio

**Catálogo.** Importador desde [free-exercise-db](https://github.com/yuhonas/free-exercise-db) (Unlicense):
`dist/exercises.json` y las imágenes `exercises/<id>/0.jpg` y `1.jpg`. Por ejercicio guarda nombre, nombre en
español, grupo muscular, equipamiento, instrucciones en inglés y traducidas y sube las 2 imágenes a MinIO
(clave `<fuente>/<idExterno>/<n>.jpg`). Es idempotente: no vuelve a subir imágenes que ya están ni a traducir lo traducido.
Grupos musculares, equipamiento y categorías se traducen con un glosario local; nombres e instrucciones con la IA
(los ejercicios del plan tienen nombre en español fijo). Si la IA no está, queda el texto en inglés y se completa
en la próxima importación. La fuente es intercambiable: `IExerciseMediaProvider`.

**Importación en producción.** Corre en segundo plano como job de Hangfire (`JobsFormio.ImportarEjerciciosAsync`,
sin reintentos automáticos y una a la vez) y procesa el catálogo en lotes de 25, guardando cada lote.
- `POST /api/admin/ejercicios/importar[?forzar=true]` → 202 `{ jobId, yaEnCurso, estadoUrl }`. Si ya hay una
  encolada o corriendo devuelve esa (`yaEnCurso: true`) en vez de encolar otra; `forzar` encola otra igual.
- `GET /api/admin/ejercicios/importar/{jobId}` y `GET /api/admin/ejercicios/importar/ultima` →
  `{ jobId, estado: encolada|procesando|terminada|fallida|eliminada|desconocida, creadaUtc, inicioUtc, finUtc,
  progreso: { etapa, total, procesados, nuevos, actualizados, imagenesSubidas, traducidos, sinTraducir, errores,
  actualizadoUtc }, error }`. `etapa`: `catalogo`, `ejercicios`, `traduciendo`, `esperandoLimiteIa`,
  `reintentoTraduccion`, `terminado` o `terminadoSinCupoIa`. El progreso se guarda como parámetro del job de Hangfire
  (persiste en MySQL) y el id de la última importación en el hash `formio:importacion-ejercicios`.
- **Traducción y rate limit de `/v1/formio/traducir`:** cada paso de las instrucciones es un texto (se traducen por
  separado y se vuelven a unir) y los pedidos son chicos (≤ 40 textos y ≤ 6000 caracteres; la IA acepta 100 y 40000,
  pero así cada pedido responde lejos de su corte de 55 s). Entre pedidos hay al menos 1,5 s. Un 429
  `IA_LIMITE_MINUTO` espera lo que diga `Retry-After` (60 s si no viene; tope 5 min) y reintenta; 502/503, timeout o
  red reintentan con espera creciente (5, 10, 20, 40 s); hasta 5 intentos por pedido. `IA_LIMITE_MENSUAL` corta la
  traducción por el resto de la importación. Lo que no se traduce queda en inglés y la próxima importación lo completa.
- Desde el VPS: `/opt/formio/importar-ejercicios.sh` (lo copia el deploy; lee `/opt/formio/.env`, hace login con el
  dueño, encola y muestra el progreso cada 20 s hasta que termina). Opciones `--forzar` y `--sin-esperar`.
- Al terminar bien, el mismo job corre el **re-vínculo del plan** (ver Generador de plan), así un plan generado antes
  de importar queda con sus imágenes sin hacer nada más.

Las imágenes van al bucket `formio-ejercicios` con clave `<fuente>/<idExterno>/<n>.jpg`. El bucket tiene lectura
anónima (solo `GetObject`; son imágenes de un dataset público) porque nginx las publica en
`https://formio.canchayasoft.com/media/<clave>`. La API devuelve esas URLs; la app no pasa por la API para bajarlas.

**Generador de plan** — principiante con sobrepeso, cuerpo completo, 3 días por semana, rutinas A/B alternadas.
Bajo impacto: nada de correr ni saltar; el cardio es caminata inclinada, bici o elíptico.

| Rutina A | Rutina B | Cardio (desde el mes 2) |
|---|---|---|
| Bici fija 8 min (entrada en calor) | Elíptico 8 min (entrada en calor) | Caminata inclinada 35–45 min |
| Prensa de piernas | Sentadilla goblet a cajón | |
| Press de pecho en máquina | Remo sentado en polea | |
| Jalón al pecho | Press inclinado con mancuernas | |
| Puente de glúteos | Curl femoral | |
| Press de hombros sentado con mancuernas | Extensión de cuádriceps | |
| Plancha | Dead bug | |
| Caminata inclinada 10–20 min | Bici fija 10–20 min | |

**Vínculo con el catálogo.** `RutinaEjercicios.EjercicioId` (FK a `Ejercicios`, `ON DELETE SET NULL`) es lo que le da
a cada ejercicio del plan sus imágenes, músculos e instrucciones. Sale **solo** de la tabla de equivalencias versionada
`Formio.Domain/Gimnasio/EquivalenciasCatalogoPlan.cs` (clave del puesto → id de free-exercise-db); ya no se busca por
nombre (el plan está en español y el catálogo en inglés, y la búsqueda por palabras podía elegir otro ejercicio). Todos
los ids están verificados contra `dist/exercises.json` y tienen 2 imágenes, cardio incluido:

| Clave | Ejercicio del plan | free-exercise-db |
|---|---|---|
| `calentamiento-bici`, `bici-final` | Bici fija | `Bicycling_Stationary` |
| `prensa-piernas` | Prensa de piernas | `Leg_Press` |
| `press-pecho-maquina` | Press de pecho en máquina | `Leverage_Chest_Press` |
| `jalon-pecho` | Jalón al pecho | `Wide-Grip_Lat_Pulldown` |
| `puente-gluteos` | Puente de glúteos | `Butt_Lift_Bridge` |
| `press-hombros-mancuernas` | Press de hombros sentado con mancuernas | `Seated_Dumbbell_Press` |
| `plancha` | Plancha | `Plank` |
| `caminata-inclinada-final`, `caminata-inclinada` | Caminata inclinada en cinta | `Walking_Treadmill` |
| `calentamiento-eliptico` | Elíptico | `Elliptical_Trainer` |
| `sentadilla-goblet-cajon` | Sentadilla goblet a cajón | `Goblet_Squat` |
| `remo-polea-sentado` | Remo sentado en polea | `Seated_Cable_Rows` |
| `press-inclinado-mancuernas` | Press inclinado con mancuernas | `Incline_Dumbbell_Press` |
| `curl-femoral` | Curl femoral | `Seated_Leg_Curl` |
| `extension-cuadriceps` | Extensión de cuádriceps | `Leg_Extensions` |
| `dead-bug` | Dead bug | `Dead_Bug` |

- Al generar el plan, el puesto cuyo ejercicio todavía no está importado queda sin `ejercicioId` (con su nombre en
  español) y se vincula después.
- **Re-vínculo** `POST /api/admin/plan/vincular-catalogo` → 200 `{ puestos, vinculados, corregidos, yaVinculados,
  seriesActualizadas, sinCatalogo: [clave], sinEquivalencia: [clave] }`. Recorre los puestos de **todos** los planes
  (activo y anteriores): completa los que no tienen ejercicio, corrige los que apuntan a otro (vínculos viejos por
  nombre) y pone el ejercicio correcto en las series ya registradas de esos puestos, que así entran en
  `vw_HistorialEjercicio` / `GET /api/ejercicios/{id}/historial`. No borra ni recrea planes, sesiones ni series, y es
  idempotente (la segunda corrida da todo en `yaVinculados`). `sinCatalogo` lista las claves cuyo ejercicio falta
  importar. Lo corre también el job de importación al terminar.
- Desde el VPS: `/opt/formio/vincular-plan.sh` (lo copia el deploy; mismo `.env` y login que la importación). Imprime
  el resumen; sale con código 3 si falta importar algún ejercicio.
- Para cambiar un equivalente: editar la tabla (el test `EquivalenciasCatalogoPlanTests` valida cada id contra la copia
  de los ids del dataset en `tests/Formio.Domain.UnitTests/Datos/free-exercise-db-ids.txt`), deployar y correr
  `vincular-plan.sh`.

**Progresión** (semana = días desde el inicio del plan / 7 + 1):

| Semanas | Fuerza | Core | Cardio |
|---|---|---|---|
| 1–2 técnica | 2 × 12–15, carga liviana (RPE 6), no sube | 2 × 20–30 s | base (final 10 min, día de cardio 35 min) |
| 3–8 progresión | 3 × 10–12; si completó todas las series con el máximo de reps, sube la carga | 3 × 30–40 s | base + 5 min |
| 9 en adelante | 3 × 8–12, misma regla | 3 × 40–60 s | base + 10 min |

- La entrada en calor (8 min) no cambia con las fases.
- Incremento: +5 kg en ejercicios de piernas en máquina, +2,5 kg en el resto.
- Desde la semana 5 (mes 2) se suma el día de cardio (`DiaCardio` del perfil, default sábado).

**Rutina del día.** Si el día está en `DiasGym` (default lunes, miércoles, viernes): fuerza, A o B según cuántos
días de gym pasaron desde el inicio del plan (par = A). Si es `DiaCardio` y semana ≥ 5: cardio. Si no: descanso.

**Sesión.** Iniciar → cargar series (peso, reps o duración) → finalizar. Una sola sesión en curso a la vez.
Finalizar sin series da 409. Al finalizar se publica `EntrenamientoCompletadoEvent`.

**Racha** (días): hacia atrás desde hoy, cada día programado con sesión completada suma 1; un día programado
sin sesión corta la racha (hoy no corta: todavía hay tiempo); una sesión en un día no programado suma sin cortar.
Se guarda la actual y la mejor.

### Cinta en casa (caminata durante las dailys)

- Perfil: `horaDaily` (default 09:30), `diasDaily` (default lunes a viernes) y `tieneCinta` (default `true`).
- **Kcal** (ecuación ACSM de caminata): v = km/h × 1000 / 60 (m/min), g = inclinación / 100.
  VO2 (ml/kg/min) = 0,1·v + 1,8·v·g + 3,5. kcal/min = VO2 · peso / 1000 · 5. Total = kcal/min × minutos, a 1 decimal.
  Peso: el último pesaje hasta el día de la sesión (si no hay, el primero). Sin ningún pesaje → 409 `SIN_PESO`.
- Validación: minutos 1–180, velocidad 0,5–**4,5 km/h** (sin correr), inclinación 0–15 %, fecha y hora no futura.
- **Plan progresivo** (semanas de lunes a domingo; la semana 1 es la de la primera sesión):

  | Nivel | Minutos | Velocidad | Inclinación |
  |---|---|---|---|
  | 1 | 15 | 3,0 km/h | 0 % |
  | 2 | 20 | 3,2 km/h | 1 % |
  | 3 | 25 | 3,5 km/h | 2 % |
  | 4 (desde la semana 4) | 30 | 3,5–4,0 km/h | 2–3 % |

  Una semana **completa** tiene al menos 3 días en los que la suma de minutos llegó a los minutos del nivel de esa
  semana. Si la semana anterior fue completa se sube un nivel (tope 4); si no, se repite. Sin sesiones, la semana
  actual es la 1 en nivel 1.
- El objetivo de hoy trae también las kcal estimadas (velocidad e inclinación del medio del rango, peso actual).

### Coach IA

`POST /api/coach/mensaje` arma el contexto (perfil y calculados, alimentos que no come, peso actual y tendencia,
kcal y proteína de hoy, rutina de hoy, racha), manda los últimos 10 mensajes de la conversación y guarda
pregunta y respuesta. Texto 1–2000 caracteres. Si la IA falla: 503 y la pregunta no se guarda.

## 5. Endpoints

Todos exigen `X-Api-Key`. Todos menos `login` y `refresh` exigen además `Authorization: Bearer <accessToken>`.
`/health` no exige nada.

### Auth

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| POST | `/api/auth/login` | `{ email, password }` | `{ accessToken, accessTokenExpira, refreshToken, refreshTokenExpira }` |
| POST | `/api/auth/refresh` | `{ refreshToken }` | igual que login (rota el refresh) |
| POST | `/api/auth/logout` | `{ refreshToken }` | `null` |

- Credenciales inválidas: 401 `CREDENCIALES_INVALIDAS`. Login limitado a 5 intentos por minuto por IP (429).
- Access token: 60 min, HS256 con `JWT_SECRET`, issuer `formio-api`, audience `formio-app`. Refresh: 30 días, de un solo uso.
  Reusar un refresh ya rotado revoca todos los refresh del usuario (`REFRESH_REUTILIZADO`).

### Perfil

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/perfil` | | `PerfilDto` |
| PUT | `/api/perfil` | `{ edad, sexo, alturaCm, nivelActividad, pesoObjetivoKg, ritmoObjetivoKgSemana, diasGym: ["lunes",…], horaGym: "19:00", diaCardio, horaLimitePeso: "10:00", horaDaily?: "09:30", diasDaily?: ["lunes",…], tieneCinta? }` | `PerfilDto` · días: se devuelven en minúscula sin tilde (`miercoles`, `sabado`) y se aceptan con o sin tilde. Los campos de la daily son opcionales: si no vienen, se conservan |
| PUT | `/api/perfil/peso-inicial` | `{ pesoKg, fecha? }` · `pesoKg: null` = tomar el primer pesaje | `PerfilDto` |
| GET | `/api/perfil/alimentos-no-consumidos` | | `[{ id, nombre, excepciones: [] }]` |
| PUT | `/api/perfil/alimentos-no-consumidos` | `{ items: [{ nombre, excepciones: [] }] }` (reemplaza la lista) | igual que GET |

`PerfilDto`: los campos editables (incluidos `horaDaily`, `diasDaily`, `tieneCinta` y el peso inicial manual `pesoInicialKg`, `fechaPesoInicial`, `null` si se toma del primer pesaje) más `calculados: { pesoActualKg, pesoInicialKg, fechaPesoInicial, origenPesoInicial ("manual" | "primerPesaje" | null), pesoMinimoKg, imc, categoriaImc, tmbKcal, tdeeKcal, kcalObjetivo, proteinaObjetivoG, porcentajeGrasa, kgBajados, kgParaObjetivo, progresoObjetivoPct, fechaCalculo }`.

### Balanza

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| POST | `/api/pesos` | `{ fechaHora?, pesoKg, nota? }` (sin fecha = ahora) | `{ id, fechaHora, pesoKg, nota }` |
| GET | `/api/pesos?desde&hasta` | default últimos 90 días | `{ pesos: [{ id, fechaHora, pesoKg, nota }], diario: [{ fecha, pesoKg, mediaMovil7 }], tendenciaSemanalKg, pesoInicialKg, pesoActualKg, pesoObjetivoKg, kgBajados, kgParaObjetivo, progresoObjetivoPct, fechaEstimadaObjetivo }` |
| GET | `/api/pesos/progreso?desde&hasta` | default: desde la fecha del peso inicial (o 90 días si no hay pesajes) hasta hoy; máximo 10 años | `ProgresoPesoDto` |
| PUT | `/api/pesos/{id}` | `{ fechaHora?, pesoKg, nota? }` (sin fecha conserva la que tenía) | `{ id, fechaHora, pesoKg, nota }` · 404 `PESAJE_NO_ENCONTRADO` |
| DELETE | `/api/pesos/{id}` | | `null` |

`ProgresoPesoDto`: `{ desde, hasta, serie: [{ fecha, pesoKg, mediaMovil7 }], pesoInicialKg, fechaPesoInicial, origenPesoInicial, pesoActualKg, pesoObjetivoKg, kgBajados, kgParaObjetivo, progresoObjetivoPct, ritmoSemanalKg, fechaEstimadaObjetivo }`.
La serie tiene un punto por día calendario del rango: `pesoKg` es el último pesaje del día (`null` si no hubo) y
`mediaMovil7` la media de los 7 días que terminan ahí (`null` si en esa ventana no hay pesajes).

### Mediciones

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| POST | `/api/mediciones` | `{ fecha?, cinturaCm, cuelloCm, caderaCm?, pechoCm?, brazoCm?, musloCm?, nota? }` | `MedicionDto` (con `porcentajeGrasa`) |
| GET | `/api/mediciones?desde&hasta` | | `[MedicionDto]` |
| DELETE | `/api/mediciones/{id}` | | `null` |

### Alimentos y comidas

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/alimentos?buscar&categoria&limite` | | `[AlimentoDto]` |
| GET | `/api/alimentos/{id}` | | `AlimentoDto` |
| POST | `/api/alimentos` | `{ nombre, categoria, kcalPor100g, proteinaPor100g, carbohidratosPor100g, grasaPor100g, fibraPor100g?, gramosPorUnidad?, nombreUnidad? }` | `AlimentoDto` |
| GET | `/api/comidas?fecha` | | `[ComidaDto]` (default hoy) |
| POST | `/api/comidas` | `{ fecha?, tipo, hora?, nota?, items: [ItemInput] }` | `ComidaDto` |
| POST | `/api/comidas/{id}/items` | `ItemInput` | `ComidaDto` |
| DELETE | `/api/comidas/{id}/items/{itemId}` | | `ComidaDto` |
| DELETE | `/api/comidas/{id}` | | `null` |
| POST | `/api/comidas/estimar` | `{ texto }` | `{ origen: "ia" \| "catalogo", items: [ItemInput] }` |
| GET | `/api/comidas/historial?desde&hasta` | default últimos 30 días; máximo 366 días | `HistorialCaloriasDto` |
| GET | `/api/comidas/resumen?fecha` | | `{ fecha, consumido: { kcal, proteinaG, carbohidratosG, grasaG }, objetivo: { kcal, proteinaG }, restanteKcal, restanteProteinaG, cantidadComidas, porTipo: [{ tipo, kcal }] }` |

`ItemInput`: `{ alimentoId?, descripcion, gramos, kcal?, proteinaG?, carbohidratosG?, grasaG?, origen? }`. Con `alimentoId` y sin
nutrientes los calcula del catálogo por gramos; `origen` (`manual`, `catalogo`, `ia`) lo devuelve `/estimar` para conservarlo al guardar.
Las kcal se redondean a entero y los macros a 1 decimal por ítem; el resumen diario nace con la primera comida del día.

`HistorialCaloriasDto`: `{ desde, hasta, dias: [DiaCaloriasDto], promedio: { kcalConsumidas, kcalObjetivo, kcalQuemadas, kcalNetas, balanceKcal, proteinaG, proteinaObjetivoG }, diasConRegistro, diasTotales }`.
`DiaCaloriasDto`: `{ fecha, cantidadComidas, kcalConsumidas, kcalObjetivo, kcalQuemadas: { cinta, gym, total }, kcalNetas, balanceKcal, proteinaG, proteinaObjetivoG }`.
Promedios a 1 decimal; `null` si no hay ningún día con registro.

### Cinta

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/cinta/hoy` | | `CintaHoyDto` |
| POST | `/api/cinta/sesiones` | `{ fechaHoraInicio?, minutos, velocidadKmh, inclinacionPct, nota? }` (sin fecha = ahora − minutos) | 201 `SesionCintaDto` · 409 `SIN_PESO` si no hay ningún pesaje |
| GET | `/api/cinta/historial?desde&hasta` | default últimos 30 días; máximo 366 días | `{ desde, hasta, sesiones: [SesionCintaDto], semanas: [{ inicio, nivel, diasCompletos, completa, minutos, kcal }], totalMinutos, totalKcal }` |

`SesionCintaDto`: `{ id, fecha, fechaHoraInicio, minutos, velocidadKmh, inclinacionPct, pesoKgUsado, kcalEstimadas, nota }`.
`CintaHoyDto`: `{ fecha, tieneCinta, esDiaDaily, horaDaily, objetivo: ObjetivoCintaDto, semana: { numero, inicio, diasCompletos, diasParaAvanzar: 3 }, hecho: { sesiones: [SesionCintaDto], minutos, kcal, cumplido } }`.
`ObjetivoCintaDto`: `{ nivel, minutos, velocidadMinKmh, velocidadMaxKmh, inclinacionMinPct, inclinacionMaxPct, kcalEstimadas }`.
`cumplido`: los minutos de hoy llegan a los del objetivo. Las semanas del historial van de lunes a domingo.

### Gimnasio

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/ejercicios?buscar&grupoMuscular&equipamiento&pagina&tamanio` | | `{ items: [EjercicioResumenDto], total }` |
| GET | `/api/ejercicios/{id}` | | `EjercicioDto` con `imagenes: ["https://formio.canchayasoft.com/media/free-exercise-db/<id>/0.jpg", ".../1.jpg"]` (la app las alterna como GIF) |
| GET | `/api/ejercicios/{id}/historial` | | `{ ejercicioId, sesiones: [{ fecha, mejorPesoKg, repsTotales, volumenKg, series }] }` |
| POST | `/api/admin/ejercicios/importar?forzar` | | 202 `{ jobId, yaEnCurso, estadoUrl }` (corre en Hangfire; ver Catálogo) |
| GET | `/api/admin/ejercicios/importar/{jobId}` · `/api/admin/ejercicios/importar/ultima` | | `{ jobId, estado, creadaUtc, inicioUtc, finUtc, progreso, error }` |
| POST | `/api/admin/plan/vincular-catalogo` | | `{ puestos, vinculados, corregidos, yaVinculados, seriesActualizadas, sinCatalogo, sinEquivalencia }` (idempotente; ver Generador de plan) |
| POST | `/api/plan/generar` | `{ fechaInicio? }` | `PlanDto` (desactiva el anterior) |
| GET | `/api/plan` | | `PlanDto`: `{ id, fechaInicio, descripcion, semanaActual, fase, diasGym, diaCardio, semanaInicioCardio, rutinas: [{ id, codigo, nombre, ejercicios: [{ id, clave, nombre, ejercicioId, tipo, orden, incrementoKg, duracionMinBase, esCalentamiento, notas, series, repsMin, repsMax, duracionSeg, duracionMin, descansoSeg, indicacion, imagenes: [url /media] }] }] }`. La prescripción es la de `semanaActual` (como `rutina-del-dia`, sin `pesoSugeridoKg`) |
| GET | `/api/gym/plan-semanal?fecha` | | `{ desde, hasta, tienePlan, dias: [RutinaDelDia × 7] }`: la semana de lunes a domingo que contiene `fecha` (default hoy), cada día con la forma de `rutina-del-dia` |
| GET | `/api/plan/rutina-del-dia?fecha` | | `{ fecha, tipoDia: "fuerza" \| "cardio" \| "descanso", semana, fase, rutina: { codigo, nombre }, ejercicios: [{ rutinaEjercicioId, clave, nombre, ejercicioId, tipo, series, repsMin, repsMax, duracionSeg, duracionMin, descansoSeg, pesoSugeridoKg, indicacion, notas, imagenes: [url /media] }], sesionId? }` |
| POST | `/api/entrenamientos` | `{ fecha?, codigoRutina? }` | `SesionDto` (inicia la rutina del día; `codigoRutina` = `A`/`B`/`Cardio` fuerza otra) |
| GET | `/api/entrenamientos?desde&hasta` | | `[SesionResumenDto]` |
| GET | `/api/entrenamientos/{id}` | | `SesionDto` con series |
| POST | `/api/entrenamientos/{id}/series` | `{ rutinaEjercicioId, pesoKg?, reps?, duracionSeg? }` | `SesionDto` |
| POST | `/api/entrenamientos/{id}/finalizar` | `{ nota? }` | `SesionDto` |
| GET | `/api/entrenamientos/racha` | | `{ actual, mejor, ultimaFecha }` |

### Coach

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| POST | `/api/coach/mensaje` | `{ conversacionId?, texto }` | `{ conversacionId, mensajeId, respuesta, fechaHora, receta? }` (`receta` con la forma de la IA, o `null`) |
| GET | `/api/coach/conversaciones` | | `[{ id, titulo, fechaUltimoMensaje }]` |
| GET | `/api/coach/conversaciones/{id}` | | `{ id, titulo, mensajes: [{ id, rol, texto, fechaHora, receta? }] }` |

### Notificaciones, recordatorios y logros

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/notificaciones?soloNoLeidas&pagina&tamanio` | | `{ items: [{ id, tipo, titulo, mensaje, fechaHora, leida }], total }` |
| GET | `/api/notificaciones/no-leidas/cantidad` | | `{ cantidad }` |
| POST | `/api/notificaciones/{id}/leida` | | `null` |
| POST | `/api/notificaciones/leer-todas` | | `{ marcadas }` |
| GET | `/api/recordatorios/pendientes` | | `[{ id, tipo, titulo, mensaje, fechaHoraProgramada }]` |
| POST | `/api/recordatorios/{id}/entregado` | | `null` |
| GET | `/api/logros` | | `[{ id, tipo, titulo, descripcion, valor, fecha }]` |

### Dashboard

| Método | Ruta | Response `data` |
|---|---|---|
| GET | `/api/dashboard` | `{ hoy: { fecha, pesoKg, pesoCargadoHoy, kcalConsumidas, kcalObjetivo, kcalQuemadas: { cinta, gym, total }, kcalNetas, proteinaG, proteinaObjetivoG, cantidadComidas, rutina: { tipoDia, codigo, nombre, completada, sesionId }, cinta: { tieneCinta, esDiaDaily, horaDaily, objetivo: ObjetivoCintaDto, minutosHechos, kcal, cumplido }, racha: { actual, mejor }, rachaActividad: { actual, mejor }, notificacionesNoLeidas }, progreso: { pesoInicialKg, pesoActualKg, kgBajados, kgParaObjetivo, progresoObjetivoPct, tendenciaSemanalKg }, tendencia30Dias: [{ fecha, pesoKg, mediaMovil7, kcal }] }` · `kcal` de la tendencia es `null` en los días sin comidas |

### Salud

| Método | Ruta | Response |
|---|---|---|
| GET | `/health` | 200 `Healthy` si el proceso vive (sin api key) |
| GET | `/health/ready` | 200 si MySQL responde (sin api key) |

## 6. Eventos y handlers

| Evento | Lo publica | Handlers |
|---|---|---|
| `PesoRegistradoEvent(PesajeId, Fecha, PesoKg)` | `Pesaje.Registrar` | `MarcarRecordatorioPesoCumplido` · `RecalcularProgresoObjetivo` (peso actual/inicial/mínimo, IMC, TMB, TDEE, kcal y proteína objetivo, kg bajados, progreso) · `GenerarLogrosDePeso` |
| `PesoModificadoEvent(PesajeId, FechaAnterior, Fecha, PesoKg)` | `Pesaje.Modificar` | `RecalcularProgresoObjetivo` · `MarcarRecordatorioPesoCumplido` (si el pesaje pasó a otro día). Los logros ya otorgados no se recalculan |
| `PesoEliminadoEvent(Fecha)` | `Pesaje.Eliminar` | `RecalcularProgresoObjetivo` |
| `ComidaRegistradaEvent(ComidaId, Fecha)` | `Comida.Crear`, `Comida.AgregarItem` | `RecalcularResumenDiario` |
| `ComidaModificadaEvent(Fecha)` | `Comida.QuitarItem`, `Comida.Eliminar` | `RecalcularResumenDiario` |
| `EntrenamientoCompletadoEvent(SesionId, Fecha)` | `SesionEntrenamiento.Finalizar` | `MarcarRecordatorioGymCumplido` · `ActualizarRacha` · `RecalcularActividadDelDia` (kcal de gym en el resumen) · `ActualizarRachaActividad` |
| `CintaRegistradaEvent(SesionCintaId, Fecha, KcalEstimadas)` | `SesionCinta.Registrar` | `RecalcularActividadDelDia` (kcal de cinta en el resumen) · `ActualizarRachaActividad` · `MarcarRecordatorioCintaCumplido` (aviso y seguimiento del día, solo si es día de daily o ya existían) |
| `MedicionRegistradaEvent(MedicionId)` | `Medicion.Registrar` | `CalcularPorcentajeGrasa` (en la medición y en el perfil) |
| `PerfilActualizadoEvent(PerfilId)` | `Perfil.Actualizar`, `Perfil.DefinirPesoInicial` | `RecalcularMetricasPerfil` (peso inicial efectivo, progreso, TMB, TDEE, kcal y proteína objetivo) · `ReprogramarRecordatorios` (jobs de Hangfire con los horarios nuevos) |
| `LogroObtenidoEvent(LogroId)` | `Logro.Crear` | `NotificarLogro` (crea la notificación) |

Los eventos se publican después de que `SaveChangesAsync` confirma. Un handler que guarda puede publicar a su vez.

## 7. Recordatorios

Zona horaria de todos los jobs: `America/Argentina/Cordoba`.

| Job (Hangfire, recurrente) | Cuándo | Qué hace |
|---|---|---|
| `formio-recordatorios-dia` | todos los días 00:05 | Crea los recordatorios del día (peso; gym si el día tiene rutina; comidas; `cinta` y `cintaSeguimiento` si es día de daily con cinta) y recalcula las rachas de gym y de actividad |
| `formio-verificar-peso` | todos los días a `HoraLimitePeso` (default 10:00) | Si no hay peso hoy: notificación "No cargaste el peso de hoy" |
| `formio-verificar-gym` | los días de gym y de cardio, `HoraGym` + 2 h | Si hoy tocaba entrenar y no hay sesión completada: "Hoy tocaba gym" |
| `formio-verificar-comidas` | todos los días 21:00 | Si hay menos de 2 comidas: recordatorio de comidas |
| `formio-aviso-cinta` | los días de daily, `HoraDaily` − 5 min (default 09:25) | Si no hay sesión de cinta hoy: "En 5 min arranca la daily: subite a la cinta", con el objetivo del día |
| `formio-seguimiento-cinta` | los días de daily, `HoraDaily` + 2 h (default 11:30) | Si sigue sin sesión: recordatorio suave "¿Caminaste en la daily?" |

- Los dos jobs de cinta solo existen si `TieneCinta` es `true` y hay al menos un día de daily; si no, se borran.
- Horarios límite: si la daily es antes de las 00:05 el aviso queda a las 00:00, y el seguimiento tiene tope 23:59
  (no se pasan de día).
- **Demora en el celular:** la app trae los recordatorios cada 15 min o más (WorkManager), así que el aviso de los
  5 minutos antes puede llegar con la daily ya empezada. Para que llegue a horario, la app puede agendar una alarma
  local a `horaDaily` − 5 min con los datos del perfil; el recordatorio de la API queda como respaldo.
- Racha de actividad: días seguidos con cinta o gym completado. Son días programados los de daily (con cinta) y los de
  entrenamiento del plan; un día no programado sin actividad no corta la racha. Hoy no la corta hasta que termine.

- Estados del recordatorio: `pendiente` → `cumplido` (lo marca el handler del evento) o `notificado` (lo marca el job y crea la notificación).
- Si la acción se hace después de notificado, el recordatorio pasa igual a `cumplido`.
- Al cambiar el perfil, `PerfilActualizadoEvent` reprograma los crons. Al arrancar la API también se registran.
- `GET /api/recordatorios/pendientes` devuelve los `notificado` de hoy que la app todavía no mostró; la app muestra la
  notificación local y llama a `POST /api/recordatorios/{id}/entregado`.

## 8. Seguridad

Dos capas, en este orden:

1. **API key.** `ApiKeyMiddleware` exige el header `X-Api-Key` igual a `FORMIO_API_KEY` (comparación en tiempo constante).
   Sin key o con key incorrecta → 401 `API_KEY_INVALIDA` en todo, salvo `/health` y `/health/ready`.
   Si `FORMIO_API_KEY` está vacía la API no arranca.
2. **JWT.** Login con email y password del dueño. Access + refresh con rotación.

- **Seed del dueño** al arrancar: si no hay usuario lo crea con `OWNER_EMAIL` y `OWNER_PASSWORD` (BCrypt, factor 12).
  Si existe y el email o la password del secret cambiaron, los actualiza: rotar el secret rota la credencial.
  Es idempotente: nunca crea un segundo usuario. Si el usuario es nuevo lo guarda primero y después crea su perfil con
  defaults (si ese usuario no tiene perfil). **No hay endpoint de registro.**
- **Ningún secret en el repo.** `appsettings.json` tiene las claves vacías; los valores llegan por variables de entorno,
  que en el deploy salen de GitHub Secrets. Faltando uno obligatorio la API no arranca y dice cuál.
- Swagger solo en `Development`.

| Secret | Uso | Obligatorio |
|---|---|---|
| `DB_CONNECTION_STRING` | MySQL de Formio (API, runner de esquema y Hangfire) | sí |
| `FORMIO_API_KEY` | Header `X-Api-Key` | sí |
| `JWT_SECRET` | Firma HS256, al menos 32 caracteres | sí |
| `OWNER_EMAIL` | Usuario dueño | sí |
| `OWNER_PASSWORD` | Password del dueño, al menos 10 caracteres | sí |
| `MINIO_ENDPOINT` | MinIO propio de Formio (`host:puerto`) | no: sin él no hay imágenes ni importador |
| `MINIO_ACCESS_KEY` | | con MinIO |
| `MINIO_SECRET_KEY` | | con MinIO |
| `TALLERYA_IA_URL` | Base de taller-ya-ia | no: sin él coach da 503 y la estimación usa el catálogo |
| `TALLERYA_IA_API_KEY` | Header `X-Servicio-Token` hacia taller-ya-ia | con IA |
| `VPS_SSH_KEY` | Solo GitHub Actions: SSH al VPS | deploy |

En GitHub algunos secrets tienen otro nombre (`DB_CONNECTION`, `JWT_KEY`, `IA_URL`, `IA_API_KEY`); el deploy los
escribe con los nombres de esta tabla (ver [CI/CD](#9-cicd)).

Configuración no secreta (appsettings o variables): `Minio:Bucket` (`formio-ejercicios`), `Minio:UsarSsl` (`false`),
`Minio:UrlPublica` (`https://formio.canchayasoft.com/media`), `Jwt:MinutosAccess` (60), `Jwt:DiasRefresh` (30), `TZ`,
`DataProtection:Directorio` (`/app/keys` en producción; vacío en desarrollo = default de ASP.NET).

**DataProtection.** Las keys se persisten en `/app/keys`, montado desde `/opt/formio/keys` del VPS (dueño uid 1001,
permisos 700; el deploy los ajusta en cada corrida), así no se regeneran en cada deploy. En Linux no hay cifrado de
keys en reposo sin certificado: el aviso `No XML encryptor configured` de `XmlKeyManager` se baja a nivel `Error`
porque la API no usa cookies ni antiforgery y las keys no protegen datos de negocio.

## 9. CI/CD

GitHub Actions, con el esquema de TallerYa.

- **`ci.yml`** — restore, build Release con `-warnaserror`, `Formio.Db --dry-run` (valida `manifest.json` contra los
  scripts) y tests unitarios. Corre en cada PR a `main` y, en cada push a `main`, como primer job del deploy
  (`workflow_call`), así no compila dos veces.
- **`deploy.yml`** — en cada push a `main` (y manual):
  1. `ci` (build y tests).
  2. Build y push a GHCR con `GHCR_USERNAME`/`GHCR_TOKEN`: `ghcr.io/<GHCR_USERNAME>/formio-api:<sha>` y `:latest`.
  3. Copia `deploy/docker-compose.yml`, `deploy/importar-ejercicios.sh` y `deploy/vincular-plan.sh` a `/opt/formio` (scp) y entra por SSH (`VPS_HOST`, `VPS_PORT`, `VPS_USER`,
     `VPS_SSH_KEY`): `docker login ghcr.io` → genera `/opt/formio/.env` (permisos 600) desde los secrets →
     `docker compose pull` → aplica el esquema con `Formio.Db` (viene en la misma imagen, en `/app/db`:
     `docker compose run --rm --no-deps --entrypoint dotnet formio-api db/Formio.Db.dll`) → `docker compose up -d`.
  4. Smoke test contra `127.0.0.1:5090`: `/health/ready` 200, `/api/perfil` 401 sin api key y 401 sin JWT, login del
     dueño y 200 en `/api/perfil`, `/api/dashboard` y `/api/recordatorios/pendientes`. Si falla, vuelve a la imagen
     anterior (el esquema no se revierte: los scripts son aditivos). Si falla el pull o el esquema, la API sigue como estaba.
- Los secrets se pasan al script remoto como variables de entorno (no se interpolan en el script). En el `.env` van
  entre comillas simples para que compose no interprete `$` ni `#`: un secret no puede tener comillas simples ni
  saltos de línea (el deploy lo verifica y corta).

**GitHub Secrets → `/opt/formio/.env`**

| GitHub Secret | Variable en `.env` |
|---|---|
| `DB_CONNECTION` | `DB_CONNECTION_STRING` |
| `JWT_KEY` | `JWT_SECRET` |
| `FORMIO_API_KEY` | `FORMIO_API_KEY` |
| `OWNER_EMAIL` / `OWNER_PASSWORD` | `OWNER_EMAIL` / `OWNER_PASSWORD` |
| `MINIO_ENDPOINT` | `MINIO_ENDPOINT` (valor esperado: `formio-minio:9000`) |
| `MINIO_ACCESS_KEY` / `MINIO_SECRET_KEY` | iguales; también son el usuario y password root de `formio-minio` |
| `IA_URL` | `TALLERYA_IA_URL` (`http://tallerya-ia:8000`) |
| `IA_API_KEY` | `TALLERYA_IA_API_KEY` |
| `GHCR_USERNAME`, `GHCR_TOKEN`, `VPS_HOST`, `VPS_PORT`, `VPS_USER`, `VPS_SSH_KEY` | solo los usa el workflow |
| — | `FORMIO_IMAGEN` (imagen del commit desplegado) y `TZ=America/Argentina/Cordoba` |

**`deploy/docker-compose.yml`** (proyecto `formio`, en `/opt/formio`, todo en la red externa `formio-net`):

| Servicio | Imagen | Puertos | Notas |
|---|---|---|---|
| `formio-api` | `${FORMIO_IMAGEN}` | `127.0.0.1:5090:8080` | `env_file: .env`, volumen `/opt/formio/keys:/app/keys` (DataProtection), espera a MinIO sano |
| `formio-minio` | `ghcr.io/lucastabare/minio:RELEASE.2025-09-07T16-13-09Z` (el mismo espejo que TallerYa) | `127.0.0.1:9030:9000` (S3), `127.0.0.1:9031:9001` (consola) | volumen `/opt/formio/minio-data:/data`, healthcheck `mc ready local` |
| `formio-minio-init` | la misma de MinIO | — | corre en cada `up`: `mc mb --ignore-existing formio-ejercicios` y `mc anonymous set download` |

Además la API asegura el bucket y su política pública al arrancar (si MinIO no responde, arranca igual y lo
reintenta al importar ejercicios).

Imagen (`Dockerfile`): SDK 10.0.402 → `aspnet:10.0.13`, usuario sin privilegios, `TZ=America/Argentina/Cordoba`,
puerto 8080, `HEALTHCHECK` contra `/health`. Incluye la API en `/app` y el runner de esquema en `/app/db`.

### Infraestructura del VPS

| Pieza | Valor |
|---|---|
| Dominio | `https://formio.canchayasoft.com` (nginx + SSL ya configurados) |
| nginx `/api` y `/health` | → `127.0.0.1:5090` (contenedor `formio-api`, puerto interno 8080) |
| nginx `/media` | → `127.0.0.1:9030/formio-ejercicios` (imágenes de ejercicios) |
| MinIO `formio-minio` | S3 en `127.0.0.1:9030`, consola en `127.0.0.1:9031`, datos en `/opt/formio/minio-data` |
| Red Docker | `formio-net`, externa, ya existe: los contenedores de Formio se conectan, no la crean |
| MySQL | `149.50.141.151:4545`, base `Formio`, usuario `formio` (la password solo en `DB_CONNECTION_STRING`) |
| IA | `TALLERYA_IA_URL=http://tallerya-ia:8000` (por nombre de contenedor: `formio-api` tiene que alcanzar a `tallerya-ia` por red Docker) |
| Zona horaria | `TZ=America/Argentina/Cordoba` en todos los contenedores |

Dentro de la red `formio-net` la API habla con MinIO como `MINIO_ENDPOINT=formio-minio:9000`.

## 10. Integración IA

> Implementado en el repo `taller-ya-ia` (cliente `formio`, aislado de TallerYa: clave, rutas, prompt, límites y cupo propios; sin acceso a herramientas ni datos de TallerYa).

Formio llama a `TALLERYA_IA_URL` (`http://tallerya-ia:8000`, por la red `formio-net`) con los headers
`X-Servicio-Token: <TALLERYA_IA_API_KEY>` y `X-Trace-Id`. Timeout 60 s. Cualquier error o timeout → la API responde
503 `IA_NO_DISPONIBLE` (o usa el fallback local). La IA corta cada pedido a los 55 s como máximo, reintentos incluidos.

- Sin `X-Servicio-Token` o con otra clave: 401, antes de validar el cuerpo. Con la clave de Formio no se entra a ninguna ruta de TallerYa.
- `X-Trace-Id` opcional (hasta 128 caracteres `A-Za-z0-9._:-`); si falta, la IA genera uno. Vuelve siempre en la respuesta.
- Las respuestas OK son el JSON directo, sin envelope. Los errores propios de la IA vienen como `{ "codigo", "mensaje" }`.
- Si la IA no tiene configurada la clave de Formio, las rutas `/v1/formio/*` dan 404.

**Coach** — `POST /v1/formio/coach`

```json
{
  "mensaje": "¿Qué ceno hoy?",
  "historial": [ { "rol": "usuario", "texto": "..." }, { "rol": "coach", "texto": "..." } ],
  "contexto": {
    "fecha": "2026-12-14",
    "perfil": { "edad": 38, "sexo": "masculino", "alturaCm": 178, "nivelActividad": "ligero", "pesoObjetivoKg": 85, "ritmoObjetivoKgSemana": 0.5, "imc": 33.1, "tmbKcal": 2010, "tdeeKcal": 2764, "kcalObjetivo": 2210, "proteinaObjetivoG": 136 },
    "alimentosNoConsumidos": [ { "nombre": "Palta", "excepciones": [] }, { "nombre": "Pescados", "excepciones": ["merluza", "salmón", "atún"] } ],
    "peso": { "actualKg": 105.2, "inicialKg": 110, "tendenciaSemanalKg": -0.6, "kgBajados": 4.8 },
    "hoy": { "kcalConsumidas": 1200, "kcalObjetivo": 2210, "proteinaG": 80, "proteinaObjetivoG": 136, "comidas": ["desayuno", "almuerzo"] },
    "rutinaHoy": { "tipoDia": "fuerza", "codigo": "A", "nombre": "Cuerpo completo A", "semana": 3, "ejercicios": ["Prensa de piernas", "..."], "completada": false },
    "racha": { "actual": 4, "mejor": 6 }
  }
}
```

Respuesta:

```json
{
  "respuesta": "Te quedan unas 1000 kcal: te propongo...",
  "receta": {
    "nombre": "Pollo al horno con calabaza",
    "ingredientes": [ { "nombre": "pechuga de pollo", "cantidad": "200 g" }, { "nombre": "calabaza", "cantidad": "250 g" } ],
    "pasos": ["Precalentar el horno.", "..."],
    "kcalAprox": 520,
    "proteinaAprox": 48
  }
}
```

- Cómo lo manda la API (`ClienteTallerYaIa` + `ConstructorContextoCoach`): JSON camelCase, enums en camelCase como en
  la API (`nivelActividad: "ligero"`, `tipoDia: "fuerza"`, `comidas: ["desayuno"]`) y **sin los campos nulos**
  (por ejemplo, sin `tendenciaSemanalKg` si todavía no hay una semana de pesajes). `perfil` trae además `porcentajeGrasa`.
- `mensaje` 1–2000 caracteres. `historial`: `rol` `usuario` o `coach`; la IA usa los últimos 12 turnos. `contexto` y
  todos sus campos son opcionales; los campos que no conoce se ignoran.
- `receta` es opcional: solo viene cuando la respuesta propone un plato concreto. `kcalAprox` es un entero y
  `proteinaAprox` va en gramos con un decimal, ambos por porción. La API la reenvía en `data.receta` de
  `POST /api/coach/mensaje`, la guarda con el mensaje (`MensajesCoach.RecetaJson`) y la devuelve en la conversación.
  Si viene mal formada la descarta y usa igual `respuesta`.
- Las kcal que le quedan en el día se calculan con `hoy.kcalObjetivo` (o `perfil.kcalObjetivo`) − `hoy.kcalConsumidas`.
- `alimentosNoConsumidos` es obligatorio para el coach: nunca propone esos alimentos; las `excepciones` son lo único
  permitido de cada categoría. Para pescados se controla además con una lista de pescados comunes. Si la receta
  incluye algo prohibido, la IA la pide de nuevo una vez; si vuelve a fallar, responde sin `receta` y pide otros ingredientes.
- Temas: nutrición, entrenamiento y apoyo emocional. No dosifica medicamentos ni suplementos (deriva al médico),
  no propone dietas extremas ni ayunos prolongados, no diagnostica, y si el malestar es sostenido sugiere médico o psicólogo.
  Otros temas los rechaza con amabilidad.
- **Riesgo para la vida** (del usuario o de otra persona): la respuesta prioriza la contención, nunca trae `receta` y
  siempre incluye los recursos de crisis (107, 911 y Centro de Asistencia al Suicida 135 / (011) 5275-1135). Si el
  modelo falla en ese caso, igual responde 200 con un mensaje fijo y los recursos. Los recursos se editan en
  `prompts/formio/recursos-crisis.yaml` de `taller-ya-ia`.

**Estimar comida** — `POST /v1/formio/comidas/estimar`

```json
{ "texto": "2 huevos, un bife y arroz", "alimentosNoConsumidos": [ … ] }
```

Respuesta:

```json
{
  "items": [
    { "descripcion": "Huevo", "gramos": 100, "kcal": 143, "proteinaG": 12.6, "carbohidratosG": 0.7, "grasaG": 9.5 },
    { "descripcion": "Bife de chorizo", "gramos": 200, "kcal": 430, "proteinaG": 52, "carbohidratosG": 0, "grasaG": 24 }
  ],
  "totalKcal": 573
}
```

- `texto` 1–1000 caracteres. `alimentosNoConsumidos` es opcional y solo se usa para resolver ambigüedades
  ("milanesa" sin cerdo); se estima lo que el texto dice que comió.
- Cada ítem cumple `ItemInput`: `gramos` entero 1–3000, `kcal` entero ≥ 0, macros en gramos con un decimal y ≥ 0.
- `totalKcal` (extra) es la suma de `kcal` de los ítems; la calcula la IA, no el modelo.
- Texto sin comida → `{ "items": [], "totalKcal": 0 }`.
- La respuesta del modelo se valida contra el esquema; si no es JSON válido o no cumple, se reintenta una vez.
  Si falla de nuevo → 502 `IA_RESPUESTA_INVALIDA`.

**Traducir** — `POST /v1/formio/traducir` (lo usa el importador de ejercicios)

```json
{ "textos": ["Sit on the machine...", "..."], "idioma": "es-AR" }
```

Respuesta: `{ "traducciones": ["Sentate en la máquina...", "..."] }`, con la misma cantidad y el mismo orden.

- Hasta 100 textos de 5000 caracteres, y 40000 en total. `idioma` con formato `es` o `es-AR` (default `es-AR`: rioplatense, con voseo).
- Los textos vacíos vuelven vacíos. Si el modelo no devuelve una traducción por texto, se reintenta una vez; si falla de nuevo, 502.
- Tiene su propio rate limit, así una importación no le quita cupo por minuto al coach. El importador tiene que
  respetar el 429 (`Retry-After`) o dejar el texto en inglés para la próxima importación.

**Errores**

| HTTP | `codigo` | Cuándo |
|---|---|---|
| 401 | (`{ "detail": "No autorizado" }`) | Falta `X-Servicio-Token` o no es la clave de Formio |
| 404 | (`{ "detail": "No encontrado" }`) | La IA no tiene configurada la clave de Formio |
| 422 | `IA_TEXTO_VACIO`, `IA_TEXTO_LARGO` o el `detail` de validación | El pedido no cumple el contrato |
| 429 | `IA_LIMITE_MINUTO` (con `Retry-After` en segundos) | Se pasó el rate limit por minuto |
| 429 | `IA_LIMITE_MENSUAL` | Se agotó el cupo del mes (se reinicia el día 1, hora de Argentina) |
| 502 | `IA_RESPUESTA_INVALIDA` | El modelo devolvió algo inválido dos veces |
| 503 | `IA_NO_DISPONIBLE` | Fallaron el proveedor y el respaldo, o se agotó el tiempo |

Los 502 y 503 no consumen cupo mensual.

**Límites** (variables de entorno de `taller-ya-ia`; en el deploy se cargan como GitHub Variables)

| Variable | Default | Qué limita |
|---|---|---|
| `FORMIO_RATE_LIMIT_POR_MINUTO` | 30 | Coach + estimar, por minuto |
| `FORMIO_RATE_LIMIT_TRADUCIR_POR_MINUTO` | 60 | Traducir, por minuto |
| `FORMIO_RATE_LIMIT_USUARIO_POR_MINUTO` | 6 | Por usuario, solo si se manda `X-Usuario-Id` (opcional; Formio es de un solo usuario y puede no mandarlo) |
| `FORMIO_CUOTA_MENSUAL` | 30000 | Pedidos por mes de los tres endpoints juntos (`0` = sin cupo) |
| `FORMIO_TIMEOUT_S` | 40 | Cada llamada al modelo |
| `FORMIO_TIMEOUT_TOTAL_S` | 55 | El pedido completo, reintento y respaldo incluidos. Tiene que quedar debajo de los 60 s de Formio |

- Los límites por minuto se cuentan en memoria por proceso: con 2 workers, el tope real puede llegar al doble.
  El cupo mensual se guarda en disco y es único (`uso-formio.json`), separado del de TallerYa y DM Pass.
- Logs JSON con `cliente: "formio"`, `endpoint`, `trace_id`, desenlace, proveedor, intentos, tokens, cupo y duración.
  No se loguean el mensaje, el contexto, la comida ni los textos.

**Variables de entorno**

| Dónde | Variable | Valor |
|---|---|---|
| `taller-ya-ia` | `FORMIO_CLIENT_API_KEY` | Clave del cliente Formio: al menos 32 caracteres y distinta de los otros secretos de la IA. Sin ella, `/v1/formio/*` da 404 |
| `taller-ya-ia` | `FORMIO_ASISTENTE_NOMBRE` | Opcional, default `Coach Formio` |
| `taller-ya-ia` | `FORMIO_RECURSOS_CRISIS` | Opcional: ruta a otro YAML de recursos de crisis |
| `formio-api` | `TALLERYA_IA_URL` | `http://tallerya-ia:8000` |
| `formio-api` | `TALLERYA_IA_API_KEY` | El mismo valor que `FORMIO_CLIENT_API_KEY` |

El contenedor `tallerya-ia` se conecta a `formio-net` en cada deploy (y en el rollback), además de `tallerya-net`,
`lookon-net` y `dmpass-net`.

## 11. App Android

> Implementada en el repo `formio-app` (Flutter, solo Android, `applicationId` `com.formio.formio`).

### Stack y estructura

Flutter estable (3.38), Riverpod, go_router, dio, flutter_secure_storage, fl_chart, workmanager +
flutter_local_notifications (+ `timezone` para los avisos programados), cached_network_image, flutter_svg,
wakelock_plus. Tema oscuro único "Carbon & Crimson" centralizado en
`lib/core/theme` (`FormioColors`, `Pillar`, `FormioIcons`, `AppTheme.dark`); fuentes incluidas como assets
(Space Grotesk, Inter, JetBrains Mono para los números), sin descargas en runtime.

```
lib/
├── core/        config (Env), network (dio, interceptor, ApiClient), storage (tokens), router, theme, widgets, utils
└── features/    auth · dashboard · weight · meals · gym · treadmill · account · coach · notifications
                 cada una con data/ (repositorio sobre ApiClient) · domain/ (modelos e interfaces) · presentation/
```

Navegación: AppBar con el wordmark "Formio" (SVG) y la campanita (badge de no leídas) en todas las pantallas,
barra inferior con Inicio · Peso · Comidas · Gym · Cuenta y botón flotante "Coach" en todas las secciones.

### Identidad visual

- **Logo**: isotipo "F" (dos barras paralelas en diagonal, rojo metálico `#EF4444 → #B91C1C → #7F1D1D` a 135° con
  brillo `#F87171`) y wordmark (isotipo + "Formio" en Space Grotesk bold, plata `#FAFAFA → #E4E4E7 → #A1A1AA`).
  Son SVG vectoriales (`assets/brand/formio_isotipo.svg`, `formio_wordmark.svg`; el texto convertido a trazos, no
  depende de la fuente instalada) generados por `tool/brand/generate_brand.py`, que además exporta los PNG:
  `app_icon.png` (1024, fondo `#121215` redondeado), `app_icon_foreground.png` / `app_icon_background.png`
  (adaptativo, isotipo dentro de la zona segura, fondo `#09090B`), `app_icon_monochrome.png` (Android 13+),
  `splash*.png` (isotipo y "FORMIO" con glow rojo sobre `#09090B`) y el ícono chico de notificación
  `res/drawable-*/ic_stat_formio.png` (silueta blanca sobre transparente, sin degradado).
- Regenerar: `pip install resvg-py fonttools` → `python tool/brand/generate_brand.py` →
  `dart run flutter_launcher_icons` → `dart run flutter_native_splash:create` (configurados en `pubspec.yaml`,
  splash de Android 12+ incluido). `res/raw/keep.xml` evita que R8 descarte `ic_stat_formio`.
- **Íconos**: un solo set, Material Symbols Rounded, en dos fuentes **estáticas** incluidas como assets
  (`FormioSymbols` contorno y `FormioSymbolsFilled` relleno, clases `Sym` / `SymFilled`). No se usa la fuente
  variable del paquete `material_symbols_icons`: el tree-shaking de íconos del build release le rompía la tabla
  `gvar` y los íconos no se veían. Barra inferior: inactivas en contorno `#A1A1AA`, activa rellena `#F4F4F5` sobre
  el indicador `#2A1215` con borde rojo. En chips, gráficos y tarjetas cada pilar usa su color (peso `#E4E4E7`,
  comidas `#F59E0B`, gym y cinta `#EF4444`). Al usar un ícono nuevo hay que regenerar las fuentes:
  `pip install fonttools` → `python tool/icons/generate_icons.py` (lee el paquete desde el pub cache).
- **Ejercicios del plan**: miniatura (primera imagen) y prescripción salen de `rutina-del-dia` / `plan-semanal`,
  que traen `imagenes`, `series` y reps (`GET /api/plan` también los trae, con la prescripción de la semana actual). El detalle
  (`/gym/ejercicio/:id`) suma músculos, equipamiento e instrucciones de `GET /api/ejercicios/{id}`.

### Configuración (sin secrets en el repo)

`API_URL` y `FORMIO_API_KEY` entran solo por `--dart-define` al compilar (`lib/core/config/env.dart`). En local:

```
cp env.example.json env.local.json        # ignorado por git; completar los valores
flutter run --dart-define-from-file=env.local.json
```

Sin esos valores la app compila pero el login avisa que falta configurarla.

### Autenticación

- `X-Api-Key` en todos los requests. `Authorization: Bearer` en todos menos `login` y `refresh` (el `logout` lo lleva).
- Access y refresh en `flutter_secure_storage` (cifrado con Android Keystore). La sesión persiste: al abrir, si hay tokens, entra directo.
- Ante un 401 (salvo `API_KEY_INVALIDA`) el interceptor (`QueuedInterceptor`) hace **un solo** refresh aunque haya
  varios requests en vuelo, guarda el par nuevo y reintenta una vez. Antes de rotar relee los tokens del storage: si
  otro proceso (el worker de WorkManager corre en otro isolate) ya rotó, usa el nuevo y no reusa el viejo, que
  dispararía `REFRESH_REUTILIZADO`.
- Si el refresh responde 400/401/403 (`REFRESH_INVALIDO`, `REFRESH_REUTILIZADO`, expirado) borra los tokens y vuelve al login.
  Si falla por red o 5xx **no** cierra la sesión: el request falla y se reintenta después.

### Convenciones con la API

- Fechas `yyyy-MM-dd`; fecha y hora local sin offset `yyyy-MM-ddTHH:mm:ss` (la API trabaja en hora de Córdoba).
  Horas `HH:mm`. Los decimales se muestran con coma (`es_AR`) y se mandan con punto.
- Enums en camelCase como los devuelve la API. Días de la semana (`diasGym`, `diaCardio`): la app los manda en
  minúscula **sin tilde** (`lunes`, `miercoles`, `sabado`) y al leer acepta con o sin tilde. Confirmado en la API:
  los devuelve en minúscula sin tilde y los acepta con o sin tilde y sin importar mayúsculas (`ConvertidorDiaSemana`);
  números o nombres desconocidos dan 400.
- Errores: se muestra `error.message`, o los `details[].mensaje` de validación si vienen.
  503 `IA_NO_DISPONIBLE` se informa como "el coach no está disponible" sin perder lo escrito.

### Pantallas → endpoints

| Pantalla | Endpoints |
|---|---|
| Login | `POST /api/auth/login` · logout: `POST /api/auth/logout` |
| Inicio | `GET /api/dashboard` (peso y diferencia vs ayer y vs hace 7 días calculadas con `tendencia30Dias`, anillo de kcal, rutina con "Empezar", racha, gráfico de 30 días; card **"Cinta en la daily"** con `cinta` (objetivo de hoy: minutos, velocidad, inclinación; minutos hechos) y botón "Empezar", solo si `cinta.tieneCinta`) |
| Peso | Card de progreso y gráfico de descenso con `GET /api/pesos/progreso?desde&hasta`: inicial → actual → objetivo, kg bajados, barra de `progresoObjetivoPct`, `ritmoSemanalKg`, `fechaEstimadaObjetivo`; serie con `pesoKg` (puntos), `mediaMovil7`, línea punteada del objetivo y marca del peso inicial. Filtros 1M (`desde` = hoy − 29), 3M (hoy − 89) y Todo (sin `desde`: arranca en el peso inicial). Historial: `GET/POST/DELETE /api/pesos` (mismo rango). **Editar** un pesaje: `PUT /api/pesos/{id}` `{ fechaHora?, pesoKg, nota? }` (conserva el id; la app manda siempre `nota`, porque la API la reemplaza y `null` la borra) |
| Peso › Mediciones | `GET/POST/DELETE /api/mediciones` (cintura y cuello obligatorios; muestra `porcentajeGrasa`) |
| Comidas | `GET /api/comidas?fecha`, `GET /api/comidas/resumen?fecha`, `DELETE` de comida e ítem; navegación entre días (no futuros) |
| Comidas › Historial | `GET /api/comidas/historial?desde&hasta` con filtros 7D y 30D (hasta = hoy): barras de `kcalConsumidas` por día (ámbar), línea de `kcalObjetivo` y barras más chicas de `kcalQuemadas.total` (rojo). Abajo `promedio.kcalConsumidas` ("en `diasConRegistro` días con registro"), días dentro del objetivo (con registro y `balanceKcal` ≤ 0), quemadas y balance promedio |
| Agregar comida | catálogo `GET /api/alimentos?buscar` o texto libre `POST /api/comidas/estimar` → revisar/editar → `POST /api/comidas` (o `POST /api/comidas/{id}/items` para sumar a una existente) |
| Gym | `GET /api/plan` (404 → ofrece `POST /api/plan/generar`), `GET /api/gym/plan-semanal` (la semana actual de lunes a domingo en una llamada), `GET /api/plan/rutina-del-dia` (solo hoy: card "Empezar" y sesión), `GET /api/entrenamientos/racha`, `GET /api/entrenamientos?desde&hasta` |
| Sesión activa | `POST /api/entrenamientos` → `POST /api/entrenamientos/{id}/series` → `POST /api/entrenamientos/{id}/finalizar`; si la rutina del día trae `sesionId` la retoma con `GET /api/entrenamientos/{id}`. Imágenes, instrucciones con `GET /api/ejercicios/{id}`; temporizador de descanso con `descansoSeg` |
| Gym › Cinta | `GET /api/cinta/hoy` (semana N, días completos de 3, objetivo del nivel, "Empezar"), `GET /api/cinta/historial` (últimas 12 semanas: totales, semanas con nivel y sesiones) |
| Sesión de cinta | `GET /api/cinta/hoy` (velocidad e inclinación sugeridas: el medio del rango del nivel) → `POST /api/cinta/sesiones`. Ver "Cinta: sesión" |
| Progreso por ejercicio | `GET /api/ejercicios/{id}/historial` (mejor peso, volumen) |
| Cuenta | `GET/PUT /api/perfil` (incluye la daily: `tieneCinta`, `diasDaily`, `horaDaily`), `PUT /api/perfil/peso-inicial` (editar peso inicial y su fecha, o volver al primer pesaje con `pesoKg: null`; muestra `calculados.origenPesoInicial`), `GET/PUT /api/perfil/alimentos-no-consumidos`, `GET /api/logros`, racha, `GET /api/pesos` (el mismo rango que la pestaña Peso) y `GET /api/mediciones` para los gráficos de peso, medidas y cargas |
| Coach | `POST /api/coach/mensaje`, `GET /api/coach/conversaciones`, `GET /api/coach/conversaciones/{id}` (abre la última) |
| Campanita | `GET /api/notificaciones/no-leidas/cantidad` (cada 2 min y al volver a primer plano), `GET /api/notificaciones`, `POST /api/notificaciones/{id}/leida`, `POST /api/notificaciones/leer-todas` |

Después de cada alta o baja la app invalida lo que depende de ella (por ejemplo un pesaje refresca dashboard,
perfil, logros y campanita), porque los calculados los escriben los handlers de eventos de la API.

### Comidas: `origen` de los ítems

Cada ítem lleva `origen` en el `ItemInput`: `catalogo` si se eligió del catálogo, el que devolvió `/estimar`
(por ítem, o el `origen` general de la respuesta) si vino de la estimación, `manual` si se cargó o se corrigieron
sus nutrientes a mano. Cambiar solo los gramos escala kcal y macros y conserva el origen. La app redondea como la
API: kcal entera, macros con 1 decimal.

### Imágenes de ejercicios

Usa las 2 URLs públicas de `imagenes` de `GET /api/ejercicios/{id}` (`https://…/media/...`), **sin headers**, con
caché en disco (`cached_network_image`). Las dos quedan montadas y se alternan **cada 600 ms** como un GIF
(requisito de producto; reemplaza el "~1 s" orientativo). Si el ejercicio no tiene imágenes muestra un ícono.

### Coach: recetas

La respuesta se muestra como chat; si trae una receta se muestra como card (ingredientes, pasos, kcal y proteína
aproximadas) con el botón **"Registrar como comida"**, que abre "Agregar comida" de hoy con un ítem `origen: "ia"`
(nombre de la receta, kcal y proteína; gramos sumando los ingredientes en g, o 300 g) para revisar antes de guardar.
Si la receta no trae kcal, abre la estimación por texto con los ingredientes.

La card sale **solo** del campo `receta` de `data` en `POST /api/coach/mensaje` y de cada mensaje de
`GET /api/coach/conversaciones/{id}`, con la forma de la IA `{ nombre, ingredientes: [{ nombre, cantidad }], pasos,
kcalAprox, proteinaAprox }` (ver sección 10). Si viene `null`, vacío o sin ingredientes ni pasos, el mensaje se
muestra solo como texto: la app no busca recetas dentro del texto.

### Cinta: sesión

- Pantalla `/cinta/sesion`: cronómetro grande (JetBrains Mono), velocidad (±0,1 km/h, 0,5–4,5) e inclinación
  (±0,5 %, 0–15) editables mientras camina, kcal estimadas en vivo con la ecuación ACSM de la sección 4 y el peso
  actual del perfil, pausa y **"Terminar"**, que confirma y guarda. La pantalla no se apaga durante la sesión
  (`wakelock_plus`, se libera al salir). Salir sin guardar pide confirmación.
- La API guarda **una** velocidad e inclinación por sesión. Si se cambiaron durante la caminata, la app manda
  v̄ = promedio de la velocidad ponderado por tiempo, y la inclinación g = promedio ponderado de (v·g) / v̄. Como
  ACSM es lineal en v y en v·g, las `kcalEstimadas` que recalcula la API coinciden con las que se vieron en vivo
  (salvo el redondeo de los minutos). `minutos` va entero (redondeado, mínimo 1; menos de 1 minuto no se guarda),
  `fechaHoraInicio` = cuando se tocó "Empezar".
- 409 `SIN_PESO` → "Cargá tu peso primero". Al guardar se refrescan cinta, dashboard (kcal quemadas, racha de
  actividad), historial de calorías y campanita.

### Notificaciones (segundo plano)

- Primer inicio: pide el permiso `POST_NOTIFICATIONS` de Android 13+ una sola vez.
- WorkManager periódico, tarea única `formio-recordatorios`, cada 15 min, solo con red, política `keep`.
  Hace `GET /api/recordatorios/pendientes`, muestra una notificación local por cada uno que todavía no mostró
  (guarda los últimos 100 ids, así no duplica si el `entregado` falla) y llama a `POST /api/recordatorios/{id}/entregado`.
  Sin sesión o sin configuración no hace nada.
- Canal `formio_recordatorios` ("Recordatorios", importancia alta), ícono chico `ic_stat_formio`. Tocar la
  notificación abre la pantalla: `peso` → Peso, `gym` → Gym, `comidas` → Comidas, `cinta` y `cintaSeguimiento` →
  sesión de cinta (`/cinta/sesion`); otro tipo → lista de notificaciones. También con la app cerrada (espera a
  restaurar la sesión y después navega).
- **Aviso de la cinta a horario (local).** El worker de 15 min puede llegar tarde, así que el aviso previo a la
  daily lo programa la app con `zonedSchedule`: `HoraDaily` − 5 min, en cada día de `diasDaily`, zona
  `America/Argentina/Cordoba`, repetición semanal (`dayOfWeekAndTime`), ids fijos 7301–7307 (lunes–domingo).
  Si la daily es antes de las 00:05, el aviso cae el día anterior. Sin cinta o sin días se cancelan.
  - Modo `exactAllowWhileIdle` si hay permiso de alarmas exactas (`SCHEDULE_EXACT_ALARM`). En Android 14+ viene
    denegado: la app lo pide (abre el ajuste del sistema) la primera vez y cada vez que se cambia la daily; si no
    lo dan, programa `inexactAllowWhileIdle` (puede llegar unos minutos tarde).
  - Se reprograma al abrir la app y al volver a primer plano (toma cambios del permiso o del perfil), y al guardar
    en Cuenta un cambio de horario, días o cinta. Al cerrar sesión se cancela. Después de reiniciar el teléfono o
    actualizar la app los vuelve a programar el receiver del plugin (`ScheduledNotificationBootReceiver`).
  - Texto fijo ("En 5 minutos arranca la daily: subite a la cinta.") y sale aunque ya se haya caminado ese día,
    porque se programa de antemano sin consultar la API.
  - Para no duplicarlo, el polling **no muestra** el tipo `cinta` (igual lo marca `entregado`); `cintaSeguimiento`
    sí se muestra por polling, porque depende de si ya se caminó.
- Android puede demorar los trabajos periódicos en Doze o con ahorro de batería: los 15 min son un mínimo.

### Desarrollo

```
flutter pub get
flutter analyze
flutter test                                   # incluye layout a 360x800 y 320x640 y goldens (test/ui)
flutter test test/ui/golden_test.dart --update-goldens   # tras un cambio visual buscado
flutter run --dart-define-from-file=env.local.json
flutter build apk --release --dart-define-from-file=env.local.json   # sin key.properties firma con la clave debug
```

### CI/CD: APK en cada push a `main`

`.github/workflows/android-apk.yml`, en cada push a `main` (y manual):

1. `flutter pub get` → `flutter analyze` → `flutter test --exclude-tags golden` (los goldens dependen del
   sistema operativo que rasteriza el texto; se corren en local).
2. Verifica que estén todos los secrets (si falta uno, corta y dice cuál).
3. Decodifica el keystore a `android/app/upload-keystore.jks` y escribe `android/key.properties` (los dos ignorados
   por git y borrados al final del job). `android/app/build.gradle.kts` firma el release con esa clave; sin
   `key.properties` usa la de debug.
4. `flutter build apk --release --build-name=<versionName> --build-number=${{ github.run_number }}
   --dart-define=API_URL=… --dart-define=FORMIO_API_KEY=…` con los secrets `FORMIO_API_URL` y `FORMIO_API_KEY`
   (pasados como variables de entorno, no interpolados en el script).
   - `versionName` = la parte antes del `+` de `version:` en `pubspec.yaml`; `versionCode` = `github.run_number`,
     así cada APK es más nuevo que el anterior.
5. Sube `formio-<versionName>-<run_number>.apk` con `actions/upload-artifact` (artefacto con el mismo nombre, 30 días).

Como todos los APK salen firmados con la misma clave y con `versionCode` creciente, cada uno se instala encima del
anterior sin perder datos.

#### Generar el keystore (una sola vez)

```
keytool -genkeypair -v -keystore formio-upload.jks -alias formio -keyalg RSA -keysize 2048 -validity 10000
```

Pide la contraseña del keystore y la de la clave (pueden ser iguales). `keytool` viene con el JDK (también el de
Android Studio: `<Android Studio>/jbr/bin/keytool`). **Guardar el `.jks` y las contraseñas fuera del repo y con
copia de respaldo:** si se pierden, los APK nuevos no se pueden instalar encima de los viejos (hay que desinstalar
y se pierden los datos locales; los de la API no).

#### Cargar los secrets

GitHub → repo `formio-app` → Settings → Secrets and variables → Actions → New repository secret:

| Secret | Valor |
|---|---|
| `FORMIO_API_URL` | URL base de la API, sin `/` final: `https://formio.canchayasoft.com` |
| `FORMIO_API_KEY` | El mismo valor que `FORMIO_API_KEY` de la API |
| `ANDROID_KEYSTORE_BASE64` | El `.jks` en base64, en una sola línea (ver abajo) |
| `ANDROID_KEYSTORE_PASSWORD` | Contraseña del keystore |
| `ANDROID_KEY_ALIAS` | Alias de la clave (`formio` en el ejemplo) |
| `ANDROID_KEY_PASSWORD` | Contraseña de la clave |

Base64 del keystore:

```
# Linux / macOS / Git Bash
base64 -w0 formio-upload.jks > keystore.b64        # en macOS: base64 -i formio-upload.jks -o keystore.b64
# PowerShell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("formio-upload.jks")) | Set-Content -NoNewline keystore.b64
```

Pegar el contenido de `keystore.b64` como secret y borrar el archivo. Con la CLI de GitHub:

```
gh secret set ANDROID_KEYSTORE_BASE64 < keystore.b64
gh secret set ANDROID_KEYSTORE_PASSWORD
gh secret set ANDROID_KEY_ALIAS --body formio
gh secret set ANDROID_KEY_PASSWORD
gh secret set FORMIO_API_URL --body https://formio.canchayasoft.com
gh secret set FORMIO_API_KEY
```

Para firmar en local con la misma clave, crear `android/key.properties` (ignorado por git):

```
storeFile=/ruta/absoluta/formio-upload.jks
storePassword=...
keyAlias=formio
keyPassword=...
```

#### Instalar un APK

Actions → la corrida → Artifacts → `formio-<versión>-<n>.apk` (GitHub lo baja como `.zip`: descomprimir).
En el teléfono, abrirlo y permitir "instalar apps desconocidas" para el navegador o gestor de archivos; o por USB:
`adb install -r formio-<versión>-<n>.apk`.
