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
| 10 | Multiusuario: roles, usuarios y auth (sección 12.1) | implementada |
| 11 | Multiusuario: filtro por usuario y migración de datos (12.2) | implementada |
| 12 | Ejercicios globales y propios (12.3) | implementada |
| 13 | Plantillas por semanas (12.4) | implementada |
| 14 | Asignación de planes (12.5) | implementada |
| 15 | Seguimiento y notas (12.6) | implementada |
| 16 | Recordatorios por usuario y límite del coach (12.7) | implementada |
| 17 | Web de gestión `formio-web` (sección 13) | especificada |
| 18 | App: cambios mínimos para multiusuario y descarga del APK (sección 14) | especificada |

---

## 1. Visión

Formio nació como una API personal de un solo usuario (el dueño) y pasó a ser multiusuario (sección 12): alumnos
con su profe y un admin. Sirve para seguir el descenso de peso:
peso diario, comidas y calorías, mediciones corporales y gimnasio. Calcula los objetivos
(TMB, TDEE, kcal y proteína), arma un plan de gimnasio de bajo impacto para principiante con
sobrepeso, recuerda las cosas que faltan cargar y ofrece un coach IA que conoce el contexto del día.

La consumen la app Android (`formio-app`, para alumnos) y la web de gestión (`formio-web`, para profes y admins,
sección 13). Ninguna habla directo con la IA ni con MinIO: todo pasa por esta API.

No hay registro público: el admin crea profes y alumnos, y cada profe crea sus alumnos.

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

## 12. Multiusuario

Formio pasa de ser la API de un solo dueño a atender a **alumnos** con su **profe**, más un **admin**. La app Android
sigue igual para el alumno logueado y suma una web de gestión para profes y admins (`formio-web`, sección 13).
Sin registro público: el admin crea profes y alumnos; el profe crea sus alumnos.

**Decisiones generales**

- **Usuario actual.** `IUsuarioActual` (scoped) expone `Id` y `Roles`. En HTTP lo completa el middleware de estado
  de usuario a partir del JWT (y de la base: ver 12.1). Los jobs abren un scope por usuario y lo fijan a mano.
  Los handlers de eventos corren en el mismo scope que el comando que los disparó.
- **Filtro explícito en cada handler** (`.Where(x => x.UsuarioId == usuario.Id)` en EF y `WHERE UsuarioId = @UsuarioId`
  en Dapper). No hay filtros globales de EF.
- **`UsuarioId` en cada agregado raíz** con datos de un usuario: `Pesajes`, `Mediciones`, `Logros`, `Comidas`,
  `ResumenesDiarios`, `PlanesEntrenamiento`, `SesionesEntrenamiento`, `SesionesCinta`, `Rachas`, `Recordatorios`,
  `Notificaciones`, `ConversacionesCoach`, `AlimentosNoConsumidos` (además de `Perfiles` y `RefreshTokens`, que ya lo
  tenían). Las tablas hijas (`ComidaItems`, `RutinasPlan`, `RutinaEjercicios`, `SeriesEntrenamiento`, `MensajesCoach`)
  pertenecen al usuario por la FK a su padre y se filtran por él. Al guardar, una entidad nueva sin `UsuarioId` toma
  la del usuario actual (si no hay usuario actual, falla).
- Las unicidades pasan a ser por usuario: `ResumenesDiarios` (UsuarioId, Fecha) como PK, `Recordatorios`
  (UsuarioId, Fecha, Tipo), `Rachas` (UsuarioId, Tipo).
- **Alimentos** sigue siendo un catálogo compartido (son datos nutricionales, no personales): los personalizados
  quedan visibles para todos y guardan `CreadoPorId`. Decisión para no duplicar el catálogo por alumno.
- **Visibilidad**: Admin ve todo. Profe ve a sus alumnos (`Usuarios.ProfeId = profe`) y sus datos, sus plantillas y
  ejercicios propios, más los globales. Alumno ve solo lo suyo. Un recurso de otro usuario responde **404** (no se
  confirma que exista).

### 12.1 Roles, usuarios y auth

Tablas:

| Tabla | Columnas | Notas |
|---|---|---|
| `Roles` | Id (INT), Nombre | Semilla fija: 1 `admin`, 2 `profe`, 3 `alumno` |
| `UsuarioRoles` | UsuarioId, RolId | PK (UsuarioId, RolId). Un usuario puede tener varios roles |
| `Usuarios` (+) | Nombre, Apellido, Telefono, Activo, DebeCambiarPassword, ProfeId (FK `Usuarios`, SET NULL), CreadoPorId, FechaDesactivacion | `FechaCreacion` es la fecha de alta. `ProfeId` solo para alumnos |

- **Migración del dueño:** el usuario más antiguo queda con roles `admin` + `alumno`, `Activo = 1`,
  `DebeCambiarPassword = 0` y `Nombre` = la parte del email antes de la `@` (se edita en Mi cuenta). El seed del dueño
  lo sigue identificando como el usuario más antiguo y asegura esos roles en cada arranque.
- **JWT:** además de `sub`, `email` y `jti` lleva un claim `rol` por rol (`admin`, `profe`, `alumno`) y
  `dcp` (`true` si debe cambiar la contraseña). Policies: `SoloAdmin`, `AdminOProfe`, `Alumno`.
- **Middleware de estado de usuario** (después de autenticar): lee de la base (caché en memoria de 30 s, invalidada al
  cambiar el usuario) `Activo`, `DebeCambiarPassword` y los roles, así un cambio de rol o una desactivación aplica sin
  esperar a que venza el token.
  - Usuario desactivado o inexistente → **401 `USUARIO_DESACTIVADO`**.
  - `DebeCambiarPassword` → **403 `DEBE_CAMBIAR_PASSWORD`** en todo salvo `POST /api/auth/cambiar-password`,
    `GET /api/auth/yo` y `POST /api/auth/logout`.
- **Contraseña temporal:** 12 caracteres de `ABCDEFGHJKMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789` (sin 0/O/o, 1/l/I/i),
  con al menos una minúscula, una mayúscula y un número, generada con `RandomNumberGenerator`. Se devuelve **una sola
  vez** (en el alta o en el reseteo) y se guarda solo el hash. Marca `DebeCambiarPassword = true`.
- **Reglas de contraseña nueva:** 8 a 128 caracteres, al menos una letra y un número, distinta de la actual.
- **Desactivar:** `Activo = 0`, revoca todos los refresh tokens; el login responde 401 `USUARIO_DESACTIVADO` y el
  refresh también. Activar lo vuelve a habilitar (sin cambiar la contraseña).
- **Rate limit del login:** por IP, 10 por minuto (política de ASP.NET), y por email, 5 intentos fallidos cada 15 min
  (contador en memoria; el login exitoso lo reinicia). Ambos → **429 `DEMASIADOS_INTENTOS`**.
  - **IP real detrás del proxy (agregado en la fase 14):** `UseForwardedHeaders` con `ForwardLimit = 1` acepta
    `X-Forwarded-For` solo si el pedido viene de loopback o de una red privada (`10/8`, `172.16/12`, `192.168/16`),
    o sea de nginx, que entra por el gateway de Docker, o del BFF de la web en `formio-net`. Toma la última IP, la que
    puso el proxy. Antes, todos los pedidos llegaban con la IP del gateway o del contenedor web y el cupo de 10 por minuto
    era uno solo para todos. Si el cliente manda un `X-Forwarded-For` falso, nginx agrega la IP real al final y es esa la
    que se usa. Desde una IP pública el header se ignora. Los tests están en `IpDetrasDelProxyTests`.
- El dueño no puede desactivarse ni perder el rol admin desde la API (409 `USUARIO_PROTEGIDO`). Tampoco se le resetea
  la contraseña ni se le cambia el email (los dos salen de los secrets `FORMIO_OWNER_*` y el seed los reescribe en cada
  arranque). Nadie puede desactivarse ni resetearse a sí mismo (409 `USUARIO_PROTEGIDO`): la propia contraseña se cambia
  con `cambiar-password`.
- **Resetear la contraseña** también revoca los refresh tokens del usuario (sus sesiones abiertas se cierran).

**Cómo quedó implementado**

- `IUsuarioActual` / `ContextoUsuario` (Application, scoped). `EstadoUsuarioMiddleware` (Api) corre después de
  `UseAuthentication` y antes de `UseAuthorization`: lee `CacheEstadoUsuarios` (30 s), responde 401/403, reemplaza los
  claims `rol` del token por los de la base y fija el usuario actual. Login y refresh no pasan por él.
- `SeguridadApi.AgregarSeguridadApi` / `UsarSeguridadApi` (Api/Configuracion) arman JWT, policies, rate limit y el
  `IAuthorizationMiddlewareResultHandler` que responde 403 `SIN_PERMISO` con el envelope. `Program` y los tests HTTP
  usan el mismo pipeline.
- Los handlers de gestión (`Funcionalidades/Usuarios`) validan el rol además de la policy (defensa en profundidad):
  `ServicioVisibilidad` decide qué alumnos ve cada uno y `ServicioUsuarios` arma los DTO (profe, creador, último pesaje,
  cantidad de alumnos; plan y adherencia desde las fases 14 y 15).
- `GET /api/usuarios`: los filtros de texto, estado y profe van en la base; `conPlan` y el orden por `ultimoPesaje` o
  `adherencia` se aplican sobre el resultado ya enriquecido y después se pagina (la cantidad de alumnos por profe es
  chica). Orden por defecto: apellido y nombre.
- Alta de alumno: usuario, perfil y (si viene plantilla) asignación en una sola transacción.

Endpoints:

| Método | Ruta | Quién | Request | Response `data` |
|---|---|---|---|---|
| POST | `/api/auth/login` | anónimo | `{ email, password }` | `{ accessToken, accessTokenExpira, refreshToken, refreshTokenExpira, usuario: UsuarioSesionDto, roles: ["admin", …], debeCambiarPassword }` |
| POST | `/api/auth/refresh` | anónimo | `{ refreshToken }` | igual que login |
| POST | `/api/auth/cambiar-password` | logueado | `{ passwordActual, passwordNueva }` | igual que login (revoca los demás refresh y emite un par nuevo con `debeCambiarPassword: false`) |
| GET | `/api/auth/yo` | logueado | | `{ usuario: UsuarioSesionDto, roles, debeCambiarPassword }` |
| PUT | `/api/auth/yo` | logueado | `{ nombre, apellido, telefono? }` | igual que GET |
| GET | `/api/usuarios?rol&estado&profeId&conPlan&buscar&pagina&tamanio&orden&direccion` | AdminOProfe | `rol`: `profe` \| `alumno` (default `alumno`; `profe` solo admin); `estado`: `activo` \| `inactivo`; `conPlan`: bool; `orden`: `nombre`, `email`, `alta`, `ultimoPesaje`, `adherencia` | `{ items: [UsuarioListaDto], total, pagina, tamanio }` |
| GET | `/api/usuarios/{id}` | AdminOProfe (profe: solo sus alumnos) | | `UsuarioDetalleDto` |
| POST | `/api/usuarios/profes` | SoloAdmin | `{ nombre, apellido, email, telefono? }` | 201 `{ usuario: UsuarioDetalleDto, passwordTemporal }` |
| POST | `/api/usuarios/alumnos` | AdminOProfe | `{ nombre, apellido, email, telefono?, profeId?, plantillaId?, fechaInicio? }` | 201 `{ usuario, passwordTemporal, plan: PlanAsignadoDto? }` |
| PUT | `/api/usuarios/{id}` | AdminOProfe | `{ nombre, apellido, email, telefono? }` | `UsuarioDetalleDto` |
| POST | `/api/usuarios/{id}/desactivar` · `/activar` | AdminOProfe (profe: sus alumnos) | | `UsuarioDetalleDto` |
| POST | `/api/usuarios/{id}/resetear-password` | AdminOProfe (profe: sus alumnos) | | `{ passwordTemporal }` |
| PUT | `/api/usuarios/{id}/profe` | SoloAdmin | `{ profeId }` | `UsuarioDetalleDto` |

- `UsuarioSesionDto`: `{ id, nombre, apellido, email, telefono }`.
- `UsuarioListaDto`: `{ id, nombre, apellido, email, telefono, roles, activo, debeCambiarPassword, fechaAlta, profe: { id, nombre, apellido }?, plan: { id, nombre, semanaVigente, cantidadSemanas, terminado }?, ultimoPesaje: { fecha, pesoKg }?, adherencia7d: { hechas, planificadas, pct }?, cantidadAlumnos? }` (`cantidadAlumnos` solo para profes).
- `UsuarioDetalleDto`: lo mismo que la lista más `creadoPor: { id, nombre, apellido }?` y `fechaUltimoLogin`.
- Alta de alumno: con el profe que la hace como `ProfeId`; el admin elige `profeId` (obligatorio, un profe activo).
  Crea el perfil con defaults. Si vienen `plantillaId` y `fechaInicio` le asigna el plan en el mismo paso (12.5).
- Email único (409 `EMAIL_EN_USO`), nombre y apellido 1–60, teléfono hasta 30 (`+`, dígitos, espacios y guiones).
- Un profe nuevo tiene solo el rol `profe`; un alumno solo `alumno`.

### 12.2 Filtro por usuario y migración de datos

- Cada script de `Tables/` agrega `UsuarioId CHAR(36) NULL` con `ALTER` condicional, completa las filas sin dueño con el
  **usuario más antiguo** (`UPDATE … SET UsuarioId = (SELECT Id FROM Usuarios ORDER BY FechaCreacion LIMIT 1) WHERE
  UsuarioId IS NULL`), la pasa a `NOT NULL`, agrega índice y FK a `Usuarios` (`ON DELETE CASCADE`). En una base nueva
  no hay filas y la columna nace `NOT NULL`. Idempotente: correrlo de nuevo no cambia nada.
- `ResumenesDiarios`: la PK pasa de `(Fecha)` a `(UsuarioId, Fecha)`. `Recordatorios` y `Rachas`: los índices únicos
  suman `UsuarioId`. `vw_HistorialEjercicio` expone `UsuarioId` (de la sesión).
- `PostDeploy/AlimentosNoConsumidos.sql` siembra la lista inicial solo para el dueño y solo si no tiene ninguna.
- Los endpoints de la app (secciones 5 y 11) no cambian de forma: responden con los datos del usuario logueado y
  exigen el rol `alumno` (policy `Alumno`). Un profe o admin sin rol alumno recibe 403 `SIN_PERMISO`.
- Los endpoints admin existentes (`/api/admin/ejercicios/importar*`, `/api/admin/plan/vincular-catalogo`) pasan a `SoloAdmin`.
- `GET /api/ejercicios` y `GET /api/ejercicios/{id}` quedan para cualquier usuario logueado (los usa la web);
  `GET /api/ejercicios/{id}/historial` es de la app (policy `Alumno`).
- **Cómo quedó:** las entidades con dueño heredan `EntidadDeUsuario` (`UsuarioId` con `AsignarUsuario`, que no deja
  cambiar de dueño). `FormioDbContext.SaveChangesAsync` completa el `UsuarioId` de las entidades nuevas con el usuario
  actual y falla si no hay (un handler de usuario sin contexto es un bug). `Alimentos.CreadoPorId` (sin FK: el
  catálogo no depende de que el usuario exista). Con estas FKs `ModeloEfTests` verificaba 27 claves foráneas; con las
  4 de plantillas (12.4) son 31, y con `NotasAlumno.AlumnoId` (12.6) 32.

### 12.3 Ejercicios

- `Ejercicios` (+): `Origen` (1 `catalogo` free-exercise-db, 2 `global` del admin, 3 `propio` de un profe),
  `CreadoPorId`, `FechaModificacion`. Los nuevos usan `Fuente = 'formio'` e `IdExterno` = su id.
- Visibilidad: `catalogo` y `global` para todos; `propio` para su profe, sus alumnos y el admin.
- Imágenes: hasta 2, jpg / png / webp (se valida por contenido, no por extensión), máximo 2 MB, redimensionadas a
  800 px de lado mayor (sin agrandar) y guardadas en JPEG (calidad 85) en MinIO con clave `formio/<id>/<n>-<marca>.jpg`
  (la marca cambia en cada subida, así no queda cacheada la anterior). Se sirven en `/media` como las del catálogo.
- Editar: el admin edita los globales y propios de cualquiera; el profe solo los propios. De los del catálogo el admin
  solo corrige `nombreEs`, `grupoMuscularEs`, `equipamientoEs` e `instruccionesEs` (los datos de origen no cambian y la
  importación no pisa lo corregido: el nombre traducido del catálogo solo se completa si está vacío).

| Método | Ruta | Quién | Request | Response `data` |
|---|---|---|---|---|
| GET | `/api/ejercicios?buscar&grupoMuscular&equipamiento&origen&pagina&tamanio` | logueado | `origen`: `catalogo` \| `global` \| `propio` | `{ items: [EjercicioResumenDto], total, pagina, tamanio }` |
| GET | `/api/ejercicios/filtros` | logueado | | `{ gruposMusculares: [{ valor, etiqueta }], equipamientos: [{ valor, etiqueta }] }` |
| GET | `/api/ejercicios/{id}` | logueado | | `EjercicioDto` |
| POST | `/api/ejercicios` | AdminOProfe | `EjercicioInput` | 201 `EjercicioDto` (admin → `global`, profe → `propio`) |
| PUT | `/api/ejercicios/{id}` | AdminOProfe | `EjercicioInput` | `EjercicioDto` |
| POST | `/api/ejercicios/{id}/imagenes/{n}` | AdminOProfe | multipart `archivo` (`n` = 1 o 2) | `EjercicioDto` |
| DELETE | `/api/ejercicios/{id}/imagenes/{n}` | AdminOProfe | | `EjercicioDto` |

- `EjercicioInput`: `{ nombre, grupoMuscular, musculosSecundarios: [], equipamiento, instrucciones }` (nombre 2–200,
  grupo y equipamiento hasta 60, hasta 10 músculos secundarios, instrucciones hasta 5000). Para los del catálogo se
  aplican como las correcciones en español.
- `EjercicioResumenDto`: `{ id, nombre, grupoMuscular, equipamiento, origen, miniatura, imagenes, creadoPor? }`
  (`nombre` y los textos en español si existen). `EjercicioDto` suma `nombreOriginal`, `musculosSecundarios`,
  `instrucciones`, `nivel`, `categoria`, `editable`.
- Errores: 400 `IMAGEN_INVALIDA` (formato, tamaño o número de imagen distinto de 1 y 2; un cuerpo de más de 3 MB lo
  corta el servidor con 413), 403 `SIN_PERMISO` al editar algo visible pero ajeno (404 si no lo ve), 503
  `ALMACENAMIENTO_NO_DISPONIBLE` sin MinIO.

**Cómo quedó implementado**

- `Ejercicios` (+) `Origen` (INT, default 1), `CreadoPorId` (sin FK: el ejercicio no depende de que el usuario exista),
  `FechaModificacion`, `Corregido` e índice (`Origen`, `CreadoPorId`). Los existentes quedan como `catalogo`.
- Uno global o propio guarda los textos en las columnas originales y en las `*Es` (así las consultas, la app y el
  plan los leen igual que los del catálogo). Los músculos secundarios se guardan separados por coma (sin comas adentro).
- Una corrección del admin marca `Corregido`: desde ahí `Actualizar` (importación) y `Traducir` (IA y nombres del plan)
  no tocan `NombreEs`, `GrupoMuscularEs`, `EquipamientoEs` ni `InstruccionesEs`.
- Imágenes solo en globales y propios (las del catálogo vienen de free-exercise-db): 403 `SIN_PERMISO` en uno del catálogo.
- **Procesado con SkiaSharp (MIT)** y no con ImageSharp: ImageSharp 3.1.12 tiene vulnerabilidades publicadas
  (GHSA-j3p4-wp97-rph4 y otras) y desde la 3.2 exige una licencia comercial para compilar en Release. SkiaSharp con
  `SkiaSharp.NativeAssets.Linux.NoDependencies` corre en la imagen `aspnet` sin paquetes extra. Respeta la orientación
  EXIF, quita los metadatos y rellena con blanco la transparencia (JPEG no la tiene).
- `GET /api/ejercicios` y `/{id}` filtran con `AlcanceEjercicios` (admin: todos; profe: los suyos; alumno: los de su
  profe; catálogo y globales para todos). `EjercicioResumenDto` conserva `imagen` (la usa la app) y suma `origen`,
  `miniatura`, `imagenes` y `creadoPor`; `EjercicioDto` suma `origen`, `creadoPor` y `editable`.

### 12.4 Plantillas por semanas

```
Plantilla ─ nombre, descripción, objetivo (bajarDePeso | fuerza | general), nivel (principiante | intermedio | avanzado),
│           propietario (profe) o global (admin, visible para todos los profes)
└── Semana 1..N
    └── Rutina ─ letra (A, B, C…), nombre, día sugerido (lunes…domingo, opcional), orden
        └── Ejercicio ─ ejercicio del catálogo, orden, series, reps mín/máx o duración (min o seg), descanso (s), indicación
```

Tablas `Plantillas`, `PlantillaSemanas`, `PlantillaRutinas`, `PlantillaEjercicios` (FK en cascada hacia arriba;
`PlantillaEjercicios.EjercicioId` → `Ejercicios` `RESTRICT`).

**Validaciones** (iguales en la web): 1–52 semanas; cada semana con 1–7 rutinas; cada rutina con 1–30 ejercicios;
letra 1–2 caracteres A–Z única en su semana; nombre de rutina 1–80; series 1–10; reps 1–100 con mín ≤ máx; o
duración en minutos 1–180 o en segundos 1–600 (exactamente una forma: reps, minutos o segundos); descanso 0–600;
indicación hasta 200; el ejercicio tiene que ser visible para quien guarda. Nombre de plantilla 2–100, descripción
hasta 1000.

**Permisos:** el profe crea plantillas propias y edita solo las suyas; ve las suyas y las globales. El admin crea
globales (o propias de un profe con `propietarioId`) y edita todas. Eliminar solo si no hay planes **activos**
asignados desde ella (409 `PLANTILLA_CON_ASIGNACIONES`); los planes ya cerrados conservan su copia.

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/plantillas?buscar&objetivo&nivel&alcance&pagina&tamanio` | `alcance`: `propias` \| `globales` | `{ items: [PlantillaResumenDto], total, pagina, tamanio }` |
| GET | `/api/plantillas/{id}` | | `PlantillaDto` (árbol completo) |
| POST | `/api/plantillas` | `PlantillaInput` | 201 `PlantillaDto` |
| PUT | `/api/plantillas/{id}` | `PlantillaInput` | `PlantillaDto`. **Guardado atómico del árbol**: reemplaza todo el contenido en una transacción |
| DELETE | `/api/plantillas/{id}` | | `null` |
| POST | `/api/plantillas/{id}/duplicar` | `{ nombre? }` | 201 `PlantillaDto` (copia propia de quien duplica; default "Copia de …") |
| POST | `/api/plantillas/{id}/semanas/{numero}/duplicar` | `{ despuesDe? }` | `PlantillaDto` (copia al final o después de la semana `despuesDe`; renumera) |
| POST | `/api/plantillas/{id}/rutinas/{rutinaId}/duplicar` | | `PlantillaDto` (copia en la misma semana, con la siguiente letra libre) |

- `PlantillaInput`: `{ nombre, descripcion?, objetivo, nivel, global?, semanas: [{ rutinas: [{ letra, nombre,
  diaSugerido?, ejercicios: [{ ejercicioId, series, repsMin?, repsMax?, duracionMin?, duracionSeg?, descansoSeg,
  indicacion? }] }] }] }`. El orden de los arrays es el orden (semanas numeradas 1..N, rutinas y ejercicios por
  posición): reordenar es mandar el árbol en el orden nuevo.
- `PlantillaDto`: los mismos campos con `id` en cada nodo, `propietario: { id, nombre, apellido }?`, `global`,
  `editable`, `asignacionesActivas` y, en cada ejercicio, `nombre`, `grupoMuscular`, `miniatura` e `imagenes`.
- `PlantillaResumenDto`: `{ id, nombre, descripcion, objetivo, nivel, global, propietario?, semanas, diasPorSemana
  (máximo de rutinas en una semana), asignacionesActivas, editable, fechaModificacion }`.
- Duplicar semana, rutina o plantilla y reordenar también se pueden hacer en la web sin guardar (el editor aplica las
  mismas reglas que el dominio) y se persisten con el `PUT`.

**Plantilla global "Inicial bajo impacto"**: la crea un seeder idempotente (al arrancar y al terminar la importación
de ejercicios, cuando están importados todos los ejercicios de la tabla de equivalencias). Pasa el generador del
plan (sección 4) a 12 semanas explícitas con 3 días de fuerza: A (lunes), B (miércoles) y C (viernes), donde C
repite A en las semanas impares y B en las pares (la alternancia A/B del generador). Desde la semana 5 suma D
"Cardio" (sábado). Series, reps y duraciones son las de `ProgresionPlan` para cada semana (técnica 1–2, progresión
3–8, consolidación 9–12). Objetivo `bajarDePeso`, nivel `principiante`.

**Cómo quedó implementado**

- Dominio: `Plantilla` → `PlantillaSemana` → `PlantillaRutina` → `PlantillaEjercicio` (Domain/Entidades/Plantilla.cs).
  El árbol viaja como `SemanaArbol` / `RutinaArbol` / `EjercicioArbol` (Domain/Gimnasio/ArbolPlan.cs), que también usa
  el plan asignado. `ArbolPlan.Validar` devuelve los errores con el camino del campo (`semanas[0].rutinas[1].ejercicios[2].series`),
  que la API manda en `error.details` (400 `VALIDACION`) para que la web los muestre inline.
  `ArbolPlan.DuplicarSemana` y `DuplicarRutina` son las mismas operaciones que hace el editor.
- El `PUT` borra el árbol anterior y crea el nuevo en el mismo `SaveChanges` (un solo `COMMIT`): o queda todo o nada.
  Los ids de semanas, rutinas y ejercicios de una plantilla **cambian** en cada guardado (no los referencia nada: los
  planes guardan una copia).
- `Plantillas.PropietarioId` y `CreadoPorId` sin FK (la plantilla no depende de que el usuario exista). Al eliminar una
  plantilla, sus planes ya cerrados quedan con `PlantillaId = NULL`.
- Ejercicios válidos en una plantilla: en una global, del catálogo o globales; en una de un profe, además sus propios.
- Admin que crea con `propietarioId` de un profe activo (y `global` distinto de `true`): queda propia de ese profe.
  Duplicar: el admin obtiene una global, el profe una propia (también al duplicar una global).
- `SembrarPlantillaInicialComando` corre al arrancar (seed del dueño) y al final del job de importación. Si falta algún
  ejercicio de la tabla de equivalencias no crea nada; si ya existe una global con ese nombre, no hace nada.
- Endpoints en `PlantillasController` (policy `AdminOProfe`).

### 12.5 Asignación

- `POST /api/plantillas/{id}/asignar` `{ alumnoIds: [..1–50], fechaInicio }` → `{ asignados: [{ alumnoId, planId,
  planAnteriorId? }] }`. Valida que cada alumno sea visible y activo. Para cada uno, en una transacción: cierra el plan
  activo (`Activo = 0`, `FechaFin` = día anterior a la fecha de inicio, o hoy si es anterior) y crea el plan nuevo con
  una **copia** del árbol de la plantilla. Editar la plantilla después no cambia los planes asignados.
- `GET /api/plantillas/{id}/asignar/previa?alumnoIds=…` → `[{ alumnoId, nombre, planActivo: { id, nombre }? }]` para
  avisar qué planes se van a cerrar.
- Plan asignado: `PlanesEntrenamiento` (+) `UsuarioId`, `Origen` (1 `generado`, 2 `asignado`), `PlantillaId`
  (FK SET NULL), `Nombre`, `CantidadSemanas`, `AsignadoPorId`, `FechaFin`. `RutinasPlan` (+) `Semana`, `DiaSugerido`,
  `Archivada`. `RutinaEjercicios` (+) `Series`, `RepsMin`, `RepsMax`, `DuracionMin`, `DuracionSeg`, `DescansoSeg`,
  `Indicacion`. En un plan asignado la `Clave` del ejercicio es su `ejercicioId` y el `Tipo` sale de la prescripción
  (reps → fuerza, segundos → core, minutos → cardio).
- **Un solo plan activo por alumno.** El cerrado queda en el historial con sus sesiones.
- **Semana vigente** = (días desde `FechaInicio`) / 7 + 1. Antes de empezar: 0 (rutina del día = descanso). Después de la
  última se repite la última y el plan queda `terminado` (para el dashboard).
- **Rutina del día** en un plan asignado: las rutinas de la semana vigente con `DiaSugerido` caen en ese día; las que
  no tienen día se reparten en orden en los `DiasGym` del perfil que quedan libres. Si todas sus filas son cardio, el
  día es `cardio`; si no, `fuerza`. El peso sugerido es el de la última sesión completada del mismo ejercicio; si
  esa vez completó todas las series con el máximo de reps, suma el incremento (2,5 kg).
- `rutina-del-dia`, `plan-semanal`, `GET /api/plan` y `POST /api/entrenamientos` usan el plan activo, asignado o
  generado, con la semana vigente. `PlanDto` suma `origen`, `nombre`, `cantidadSemanas`, `terminado`, y en un plan
  asignado `rutinas` son las de la semana vigente (cada una con `semana` y `diaSugerido`). `RutinaDelDia` suma
  `plan: { nombre, origen, semanaVigente, cantidadSemanas, terminado }`.
- **Sin plan asignado** el alumno sigue con el generador automático (`POST /api/plan/generar`), como hoy.
- La cinta y los objetivos de nutrición no se asignan: se siguen calculando solos.

Plan del alumno desde la web (AdminOProfe, alumno visible):

| Método | Ruta | Request | Response `data` |
|---|---|---|---|
| GET | `/api/alumnos/{id}/plan` | | `PlanAlumnoDto` (árbol completo de todas las semanas, con la forma de `PlantillaDto`, más `semanaVigente`, `terminado`, `fechaInicio`, `origen`) o 404 `PLAN_NO_ENCONTRADO` |
| PUT | `/api/alumnos/{id}/plan` | `{ nombre, fechaInicio, semanas: [...] }` (como `PlantillaInput`, con `id` opcional en rutinas y ejercicios) | `PlanAlumnoDto`. Edita solo ese plan. Conserva los ids de rutinas que vienen con `id`; las rutinas quitadas que ya tienen sesiones se archivan en vez de borrarse |
| GET | `/api/alumnos/{id}/planes` | | `[{ id, nombre, origen, fechaInicio, fechaFin, cantidadSemanas, activo, sesionesCompletadas }]` |

Un plan generado se puede editar igual: al guardar pasa a `asignado` con sus semanas explícitas.

**Cómo quedó implementado** (lo que difiere o precisa lo anterior)

- `POST /api/plantillas/{id}/asignar` `{ alumnoIds: [1–50], fechaInicio }` devuelve directamente el array
  `[{ alumnoId, planId, planAnteriorId? }]` (sin el envoltorio `asignados`). `fechaInicio` entre 60 días atrás y 90
  adelante. Todo o nada: si un alumno no es visible → 404 `USUARIO_NO_ENCONTRADO`; si está desactivado → 409
  `USUARIO_DESACTIVADO`; no se asigna a ninguno. El plan anterior se cierra con `FechaFin` = hoy.
- **No hay `GET …/asignar/previa`:** el aviso de "ya tiene un plan activo" sale del campo `plan` de `GET /api/usuarios`
  (que la web ya tiene al elegir alumnos). Decisión para no duplicar la consulta.
- `PlanesEntrenamiento.PlantillaId` **sin FK** (índice `IX_PlanesEntrenamiento_PlantillaId`): `EliminarPlantilla`
  lo pone en `NULL` en los planes cerrados. Se suma `FechaModificacion`. Los planes existentes quedan `Origen = 1`
  (generado) y todas las columnas nuevas en `NULL`, así el plan del dueño sigue igual.
- Dominio (`PlanEntrenamiento`): `Asignar` (copia el árbol), `ReemplazarArbol` (conserva ids, archiva rutinas con
  sesiones), `SemanaVigente`, `EstaTerminado`, `ResolverDia` (generado → `CalendarioPlan` como siempre; asignado →
  `Agenda` de la semana vigente) y `Rutina(codigo, fecha)`. La rutina del día, plan semanal, `GET /api/plan`,
  `POST /api/entrenamientos` y las rachas usan `ResolverDia`, así no hay dos calendarios.
- En un plan asignado `Fase` es `null` (la progresión la define la plantilla). `PermiteSubirCarga` es verdadero en
  ejercicios de fuerza con reps; el incremento es 2,5 kg. El peso sugerido busca la última sesión por clave **o** por
  ejercicio del catálogo: al pasar del plan automático a uno asignado se conserva la carga de cada ejercicio.
- Si ya hay una sesión ese día, la rutina del día es la de la sesión (aunque después se haya editado el plan).
- `POST /api/plan/generar` con un plan asignado activo → 409 `PLAN_ASIGNADO` (la app no lo pisa).
  `POST /api/admin/plan/vincular-catalogo` solo toca planes generados.
- `PUT /api/alumnos/{id}/plan` `{ nombre?, fechaInicio?, semanas }`. Si el plan activo es el automático, lo cierra y
  crea uno asignado sin plantilla (nombre por defecto "Plan personalizado", inicio por defecto hoy). Valida el árbol con
  las reglas de 12.4 y los ejercicios disponibles para el profe del alumno.
- `GET /api/alumnos/{id}/plan` → `PlanAlumnoDto` `{ id, nombre, descripcion, origen, plantillaId?, activo, fechaInicio,
  fechaFin?, semanaVigente, cantidadSemanas?, terminado, asignadoPor?, editable, semanas: [SemanaArbolDto] }`. En un
  plan automático `semanas` trae solo la semana vigente con su prescripción (`editable: false` hasta guardarlo).
- `GET /api/alumnos/{id}/planes` suma `plantillaId` y `asignadoPor`; ordenado con el activo primero.
- `RutinaDelDia.plan` también trae `id`. `ResumenAlumnos` (lista de alumnos y dashboard) calcula `plan` y
  `adherencia7d` con el mismo calendario.

### 12.6 Seguimiento (Admin y Profe)

- `GET /api/seguimiento/dashboard?profeId` (profe: lo suyo; admin: todo o filtrado por profe) →
  `{ alumnosActivos, adherencia7d: { hechas, planificadas, pct }, sinPesajeHoy: [AlumnoRef], sinEntrenar: [AlumnoRef
  & { diasSinEntrenar, ultimaSesion? }], planesTerminados: [AlumnoRef & { plan }], ultimosLogros: [{ alumno, tipo,
  titulo, fecha }], porAlumno: [{ alumno, hechas, planificadas, pct }] }`.
  - **Adherencia 7 días**: sesiones completadas en los 7 días anteriores a hoy (hoy no cuenta) sobre los días que el
    plan activo programaba en esa ventana (desde el inicio del plan). `pct` `null` sin días planificados.
  - **Sin entrenar**: alumnos activos con plan cuya última sesión completada fue hace 3 días o más (o que no tienen
    ninguna y el plan empezó hace 3 días o más).
  - `AlumnoRef`: `{ id, nombre, apellido }`. Solo alumnos activos.
- **Ficha del alumno** (AdminOProfe, alumno visible; 404 si no):

| Método | Ruta | Response `data` |
|---|---|---|
| GET | `/api/alumnos/{id}/ficha` | `{ usuario: UsuarioDetalleDto, perfil: PerfilDto?, racha: { gym, actividad }, plan: { id, nombre, origen, semanaVigente, cantidadSemanas, terminado, fechaInicio }?, adherencia7d }` |
| GET | `/api/alumnos/{id}/pesos/progreso?desde&hasta` | `ProgresoPesoDto` (sección 5) |
| GET | `/api/alumnos/{id}/mediciones?desde&hasta` | `[MedicionDto]` |
| GET | `/api/alumnos/{id}/comidas/historial?desde&hasta` | `HistorialCaloriasDto` |
| GET | `/api/alumnos/{id}/comidas?fecha` | `[ComidaDto]` |
| GET | `/api/alumnos/{id}/entrenamientos?desde&hasta` | `[SesionResumenDto]` |
| GET | `/api/alumnos/{id}/entrenamientos/{sesionId}` | `SesionDto` con series |
| GET | `/api/alumnos/{id}/cinta/historial?desde&hasta` | igual que `/api/cinta/historial` |
| GET | `/api/alumnos/{id}/logros` | `[LogroDto]` |

  Estas consultas son las mismas de la app, ejecutadas "como el alumno": se verifica la visibilidad y se corren en un
  scope cuyo usuario actual es el alumno (solo consultas de lectura marcadas para eso).
- **Notas privadas** (`NotasAlumno`: Id, AlumnoId, AutorId, Texto, FechaCreacion, FechaModificacion). Las ve el admin y
  el profe del alumno; el alumno nunca (no hay endpoint de la app). Texto 1–4000. Edita o borra solo su autor (o el admin).
  `GET /api/alumnos/{id}/notas` → `[{ id, texto, autor: AlumnoRef, fechaCreacion, fechaModificacion }]` (más nuevas
  primero) · `POST` `{ texto }` → 201 · `PUT /api/alumnos/{id}/notas/{notaId}` `{ texto }` · `DELETE`.

**Cómo quedó implementado**

- `GET /api/seguimiento/dashboard?profeId` (`SeguimientoController`) → `{ alumnosActivos, adherencia7d, sinPesajeHoy:
  [AlumnoRef], sinEntrenar: [{ alumno, diasSinEntrenar, ultimaSesion? }], planesTerminados: [{ alumno, plan:
  PlanResumenDto }], ultimosLogros: [{ alumno, tipo, titulo, fecha }] (los 10 más nuevos), porAlumno: [{ alumno,
  hechas, planificadas, pct }] }`. `profeId` solo lo usa el admin (un profe siempre ve lo suyo). La adherencia global
  es la suma de hechas sobre la suma de planificadas. "Planificado" = día de entrenamiento del plan activo (mismo
  calendario que la rutina del día) o, sin plan, día de gym del perfil.
- **Ficha** (`AlumnosController`, AdminOProfe): `GET /api/alumnos/{id}/ficha` → `{ usuario: UsuarioDto (con plan y
  adherencia7d), perfil: PerfilDto? (con los calculados: IMC, TMB, TDEE, kcal y proteína objetivo), gym: { actual,
  mejor, ultimaFecha }, actividad: { … } }`. El plan activo y el historial están en `/plan` y `/planes` (12.5).
- Lecturas "como el alumno" (`EjecutorComoAlumno`): verifica la visibilidad y envía la consulta de la app en un scope
  nuevo cuyo usuario actual es el alumno. Solo acepta consultas marcadas con `IConsultaDeSeguimiento`: perfil,
  progreso e historial de peso, mediciones, comidas del día y su resumen, historial de calorías, sesiones y su
  detalle, historial de un ejercicio, cinta y logros. Rutas: `/api/alumnos/{id}/` + `pesos/progreso`, `pesos`,
  `mediciones`, `comidas?fecha`, `comidas/resumen?fecha`, `comidas/historial`, `entrenamientos`,
  `entrenamientos/{sesionId}`, `ejercicios/{ejercicioId}/historial`, `cinta/historial`, `logros`. Mismos DTO y
  parámetros que en la app (secciones 5 y 11).
- Notas: tabla `NotasAlumno` (FK `AlumnoId` → `Usuarios` CASCADE; `AutorId` sin FK). `NotaDto`: `{ id, texto, autor:
  AlumnoRef?, editable, fechaCreacion, fechaModificacion? }`. Editar o borrar una ajena → 403 `SIN_PERMISO`; una que no
  existe → 404 `NOTA_NO_ENCONTRADA`. El alumno no tiene ninguna ruta: la policy `AdminOProfe` le responde 403.

### 12.7 Recordatorios por usuario y límite del coach

- Los crons por horario del perfil se reemplazan por **un job recurrente cada 5 minutos**
  (`formio-recordatorios`, `*/5 * * * *`, zona Córdoba, sin ejecución concurrente) que recorre los usuarios activos con
  rol alumno y perfil. Para cada uno, en su propio scope: crea los recordatorios del día que falten (los mismos tipos y
  reglas de la sección 7) y verifica los `pendiente` cuya hora programada ya pasó (notifica o marca cumplido). Es
  idempotente: el índice único (UsuarioId, Fecha, Tipo) y el estado del recordatorio evitan duplicados aunque corra dos
  veces. Si el usuario no tenía recordatorios del día, recalcula también sus rachas (una vez por día). Un usuario que
  falla se loguea y no corta a los demás.
- **Implementado junto con el multiusuario** (los crons por perfil no sirven con varios usuarios):
  `JobsFormio.ProcesarRecordatoriosAsync` recorre los alumnos activos con perfil y, en un scope por usuario con su
  contexto, envía `ProcesarRecordatoriosUsuarioComando`. `IProgramadorJobs` ya no existe; el seed registra el job.
- Al arrancar se borran los jobs viejos (`formio-recordatorios-dia`, `formio-verificar-*`, `formio-aviso-cinta`,
  `formio-seguimiento-cinta`). `PerfilActualizadoEvent` ya no reprograma crons: solo reubica los recordatorios pendientes de hoy.
- **Coach**: el contexto que va a la IA es siempre el del alumno logueado. Límite de mensajes por alumno por día
  (`Coach:LimiteDiario`, variable `COACH_LIMITE_DIARIO`, default **30**; los admins no tienen límite): cuenta los
  mensajes del usuario de hoy (hora de Córdoba). Pasado el límite → **429 `LIMITE_COACH`** y no se llama a la IA.
  `X-Usuario-Id` se manda a la IA con el id del alumno (rate limit por usuario de `taller-ya-ia`).
- **Cómo quedó (coach):** `OpcionesCoach` (Application) con default 30; Infrastructure lo lee de `Coach:LimiteDiario`
  y lo pisa con `COACH_LIMITE_DIARIO` si viene (entero > 0). Cuenta los mensajes con rol usuario de hoy en todas las
  conversaciones del usuario, antes de llamar a la IA. `ClienteTallerYaIa` agrega `X-Usuario-Id` en cada pedido con
  usuario actual (la traducción del job, sin usuario, no lo manda). El dueño tiene rol admin: no tiene límite.

### 12.8 Descarga de la app

El APK más reciente se sirve en **`https://formio.canchayasoft.com/descargar`**. Lo publica el workflow de
`formio-app` copiándolo por SCP a `/opt/formio/descargas/formio.apk` (sección 14); nginx lo sirve con el bloque de la
sección 13.6.

### 12.9 Tests

- Matriz de autorización: profe sin acceso a alumnos ajenos (404) ni a plantillas o ejercicios propios ajenos, alumno
  sin acceso a endpoints de profe o admin (403), desactivado sin login ni refresh (401 `USUARIO_DESACTIVADO`),
  `DebeCambiarPassword` bloqueando todo salvo cambiar la contraseña (403 `DEBE_CAMBIAR_PASSWORD`).
- Migración: los datos del dueño siguen accesibles con su login (todas las tablas con `UsuarioId`), y otro alumno no los ve.
- Snapshot de asignación, cálculo de semana vigente y plan terminado, rutina del día de un plan asignado, duplicados
  de semana, rutina y plantilla, validaciones del árbol, límite del coach y job de recordatorios idempotente.

## 13. Web de gestión (`formio-web`)

> Repo `formio-web`. Solo para Admin y Profe. Un usuario que solo es alumno ve "La web es para profes y
> administradores. Usá la app Formio."

### 13.1 Stack

Next.js 15 (App Router, `output: 'standalone'`) + TypeScript estricto + MUI v6 + Rematch, con la estructura y
convenciones de `taller-ya-web`: `src/app` (rutas en grupos `(auth)` y `(app)`), `src/components/<dominio>`,
`src/redux` (modelos Rematch, igual que taller-ya), `src/hooks`, `src/lib` (cliente HTTP, formato, fechas),
`src/theme`. Librerías:
`@mui/x-data-grid`, `@mui/x-charts`, `@dnd-kit/*`, `react-hook-form` + `zod`, `dayjs` (locale `es`, zona
`America/Argentina/Cordoba`). Tests con Vitest + Testing Library.

### 13.2 BFF y seguridad

- El navegador **nunca** habla con la API ni ve la API key. Todo va a route handlers propios bajo **`/bff/*`** (no
  `/api`, que en nginx apunta a la API). El BFF llama a `API_INTERNAL_URL` (`http://formio-api:8080`) con
  `X-Api-Key: FORMIO_API_KEY` y el Bearer de la cookie.
- `POST /bff/auth/login` guarda access y refresh en cookies `httpOnly`, `Secure` (en producción), `SameSite=Lax`,
  `Path=/`, y una cookie de sesión firmada (`fm_sesion`, HMAC-SHA256 con `SESSION_SECRET`) con `{ id, nombre, roles,
  debeCambiarPassword }` para que el middleware decida sin llamar a la API. `POST /bff/auth/logout` revoca el refresh
  y borra las cookies. El proxy genérico `/bff/api/[...ruta]` reenvía a `/api/...`; ante 401 `TOKEN_EXPIRADO` renueva
  el access con el refresh (una vez) y reintenta.
- `middleware.ts` protege todo salvo `/login` y los assets: sin sesión → `/login`; con `debeCambiarPassword` →
  `/cambiar-password`; sin rol admin ni profe → `/login?error=solo-alumno`. Las rutas de admin (`/profes`) redirigen
  a `/` para un profe, y el BFF bloquea en el server las llamadas de admin (además de la API).
- Variables: `API_INTERNAL_URL`, `FORMIO_API_KEY`, `SESSION_SECRET` (≥ 32 caracteres). Sin secrets en el repo.
- Imágenes de ejercicios desde `/media` (mismo dominio).

**Cómo quedó (fase 9).**
- Cookies `fm_acceso`, `fm_refresh` y `fm_sesion`, las tres `httpOnly`, `SameSite=Lax`, `Path=/`, `Secure` en
  producción y con el vencimiento del refresh token. El access dura lo mismo que el refresh: cuando la API responde
  401 el BFF lo renueva con `POST /api/auth/refresh` y reintenta una vez.
- Si la renovación falla, el BFF borra las cookies y devuelve 401 `SESION_VENCIDA`, o `USUARIO_DESACTIVADO` si el
  usuario fue desactivado. El cliente del navegador vuelve a `/login?error=sesion|desactivado`.
- Un 403 `DEBE_CAMBIAR_PASSWORD` de la API reescribe `fm_sesion` con `debeCambiarPassword: true` y el navegador va a
  `/cambiar-password`.
- `POST /bff/auth/login` con un usuario que solo es alumno revoca el refresh recién emitido y responde 403
  `SOLO_ALUMNO` sin dejar cookies. El login muestra el mensaje de arriba.
- `?volver=` solo acepta rutas internas, para no permitir un open redirect.
- La sesión firmada usa Web Crypto, que funciona igual en el middleware (edge) y en los route handlers (node). El
  layout `(app)` la vuelve a validar en el server y se la pasa al store de Rematch (`sesion`, `ui`) ya en el primer
  render. El estado del sidebar se recuerda en `localStorage`.
- El BFF reenvía a la API solo los headers `Content-Type` y `Authorization`, más la API key. Nunca reenvía las
  cookies del navegador.

### 13.3 Identidad visual y UI

Tema "Carbon & Crimson" en un único archivo de tema MUI (`src/theme/tema.ts`), solo oscuro: los mismos tokens y
pilares que la app (sección 11), Space Grotesk / Inter / JetBrains Mono con `next/font`, logo e isotipo de
`formio-app/assets/brand` (favicon generado del isotipo). Cards 8 px, inputs y botones 6 px, bordes `#27272A` sin
sombras pesadas. Sidebar con el wordmark y el botón de colapsar arriba (colapsada: íconos con tooltip; < 900 px:
drawer temporal con hamburguesa), topbar con título, breadcrumbs en detalle y menú de usuario. Formularios a todo el
ancho en 3/2/1 columnas, acciones abajo a la derecha. Espaciado múltiplo de 4, padding de página 24 px (16 mobile),
áreas táctiles ≥ 44 px. Tablas con encabezado fijo, paginación y orden server-side, búsqueda con debounce de 300 ms,
filtros en chips, fila clickeable y acciones en "⋯". Skeletons, empty states, errores con Reintentar, toasts,
confirmación en acciones destructivas y aviso de cambios sin guardar. Fechas `30/12/2026`, números con coma.

### 13.4 Pantallas → endpoints

| Ruta | Endpoints |
|---|---|
| `/login`, `/cambiar-password` | `/bff/auth/login`, `/bff/auth/cambiar-password` (→ `POST /api/auth/cambiar-password`) |
| `/` Dashboard | `GET /api/seguimiento/dashboard?profeId` (admin: selector de profe con `GET /api/usuarios?rol=profe`) |
| `/alumnos` | `GET /api/usuarios?rol=alumno&…` · alta `POST /api/usuarios/alumnos` (con plantilla opcional) |
| `/alumnos/[id]` | ficha y pestañas de 12.6, plan de 12.5, notas; acciones `PUT /api/usuarios/{id}`, `resetear-password`, `activar`/`desactivar`, `PUT /api/usuarios/{id}/profe` |
| `/plantillas`, `/plantillas/nueva`, `/plantillas/[id]` | 12.4 y asignación 12.5 |
| `/ejercicios` | 12.3 |
| `/profes` (solo admin) | `GET /api/usuarios?rol=profe`, `POST /api/usuarios/profes` |
| `/mi-cuenta` | `GET/PUT /api/auth/yo`, `POST /api/auth/cambiar-password` |

Mensaje de WhatsApp del alta de alumno: "Hola {nombre}! Ya tenés tu acceso a Formio. Descargá la app acá
https://formio.canchayasoft.com/descargar y entrá con {email} y la contraseña {temporal}. La primera vez te va a pedir
que la cambies." El de un profe nuevo cambia el link de la app por el de la web `https://formio.canchayasoft.com`.

**Cómo quedó (fase 10: dashboard, alumnos y ficha).**
- **Dashboard.** Los KPIs y la lista "Necesitan atención" agrupada por alumno: sin entrenar (o "Nunca entrenó"),
  plan terminado y sin pesaje hoy, cada uno con un chip. Cada fila lleva a la ficha. Abajo, los últimos logros y la
  adherencia por alumno, con los más bajos primero. El admin filtra por profe con `?profeId`.
- **`/alumnos`.** DataGrid con paginación y orden server-side (`orden=nombre|email|ultimoPesaje|adherencia`,
  `direccion`), búsqueda con debounce de 300 ms y filtros en chips: estado (activos por defecto), con o sin plan y,
  para el admin, profe. La fila abre la ficha y "⋯" ofrece editar, resetear contraseña, reasignar profe (solo admin) y
  activar o desactivar.
- **Alta.** El profe a cargo es obligatorio para el admin; para un profe queda él mismo. La plantilla es opcional, con
  la fecha de inicio por defecto en el próximo lunes. El modal de la contraseña temporal no se cierra con Escape ni
  tocando afuera, solo con "Listo, ya lo guardé", y después lleva a la ficha.
- **Ficha.** La pestaña activa queda en la URL (`?tab=`). Un 404 de la API muestra "No encontramos este alumno, o no
  está a tu cargo.".
  - **Progreso:** filtros 1M, 3M y Todo. "Todo" no manda `desde`, así que la API arranca en el peso inicial.
  - **Entrenamientos:** los últimos 90 días; las series se cargan al expandir cada sesión.
  - **Comidas:** un calendario de 5 semanas de lunes a domingo, con un borde que indica si el día quedó dentro del
    objetivo (±10 %), por debajo o por arriba.
  - **Plan:** la semana vigente como la ve la app, más el historial de planes.
  - **Notas:** solo se pueden editar las propias (`editable`).
- **Gráfico de peso.** Igual que en la app: sin curvas, la media móvil se dibuja desde 3 pesajes, como máximo 6
  etiquetas en el eje X, el objetivo como línea punteada y una marca del peso inicial.

**Cómo quedó (fase 11: ejercicios).**
- **Grilla de cards.** Imagen 4:3 que alterna las 2 cada 600 ms al pasar el mouse o con foco, nombre, músculo y chip
  de origen.
- **Filtros.** Texto (debounce de 300 ms), músculo y equipamiento con las opciones de `GET /api/ejercicios/filtros`,
  y origen en chips.
- **Paginación infinita.** De 30 en 30, con un `IntersectionObserver` y además un botón "Cargar más" para
  accesibilidad. Al cambiar un filtro vuelve a la página 1 sin pedir una página del filtro anterior.
- **Detalle.** Drawer con las imágenes animadas siempre, músculos, equipamiento e instrucciones numeradas. Si `editable`
  es true, muestra "Editar" (en uno del catálogo, "Editar traducción").
- **Alta y edición** (`/ejercicios/nuevo`, `/ejercicios/[id]/editar`).
  - Formulario en columnas con las mismas validaciones que la API (`ReglasEjercicio`). Las instrucciones se escriben
    un paso por línea y se mandan unidas con `\n`.
  - 2 cargas de imagen con drag and drop y preview, que validan en el navegador jpg, png o webp de hasta 2 MB.
  - Al guardar, primero hace POST o PUT del ejercicio y después las imágenes: `POST /api/ejercicios/{id}/imagenes/{n}`
    multipart con el campo `archivo`, y `DELETE` para las que se quitaron. Si una imagen falla, el ejercicio igual
    queda guardado y lo avisa.
  - En los del catálogo, las imágenes quedan bloqueadas.

**Cómo quedó (fase 12: plantillas, editor y asignación).**
- **`/plantillas`.** Grilla de cards con nombre, objetivo, nivel, semanas, días por semana, chip "Global" o "Propia" y
  alumnos con el plan activo. Filtros: búsqueda (300 ms), objetivo, nivel y alcance (todas, propias, globales). El
  menú "⋯" ofrece abrir, duplicar (`POST /api/plantillas/{id}/duplicar`), asignar y eliminar. Eliminar se habilita solo
  si la plantilla es editable y no tiene asignaciones activas, y pide confirmación.
- **Editor** (`/plantillas/nueva`, `/plantillas/[id]`).
  - Arriba, la card de datos en columnas. El admin tiene un switch "Global", prendido por defecto en una plantilla
    nueva; para un profe la plantilla siempre es propia.
  - Semanas en pestañas con scroll. Un "+" agrega una semana con una rutina A vacía. Un único menú "⋯" junto al "+"
    actúa sobre la semana abierta: duplicar a continuación, duplicar al final, mover a la izquierda o a la derecha y
    eliminar (con confirmación; la última semana no se puede eliminar).
  - Rutinas como cards que se reordenan arrastrando o con el teclado. Tienen letra y nombre editables inline y el día
    sugerido. Duplicar una rutina la deja a continuación con la siguiente letra libre de la semana.
  - Ejercicios con handle de arrastre, miniatura de 48 px y campos inline. Un selector de tipo (Reps, Segundos,
    Minutos) muestra reps mín/máx o la duración. En "Minutos" las series quedan en 1, como en el generador.
  - "Agregar ejercicio" abre el selector con búsqueda, filtros, miniaturas animadas y selección múltiple. Los agregados
    entran con 3 series, 10–12 reps y 90 s de descanso.
  - Todas las operaciones (agregar, duplicar, mover, eliminar) cambian el árbol en el navegador. Guardar manda el árbol
    completo en un solo `PUT /api/plantillas/{id}`, o `POST /api/plantillas` si es nueva, y después abre su página. Los
    elementos duplicados o nuevos van sin `id`. Los endpoints de duplicado de la API se usan solo para duplicar una
    plantilla entera.
  - Las validaciones son las de `ArbolPlan.Validar`, con los mismos campos (`semanas[0].rutinas[1].ejercicios[2].series`).
    Se muestran inline después del primer intento de guardar, y la pestaña de una semana con errores lleva un punto
    rojo. Si la API devuelve errores de validación, se ubican en el mismo lugar y se abre la semana del primero.
  - Barra inferior fija con el estado ("Cambios sin guardar", "Todo guardado" o "N campos para revisar"), "Vista
    previa", "Descartar" (con confirmación) y "Guardar". Salir con cambios pide confirmación, tanto al cerrar la pestaña
    como al tocar un link interno.
  - "Vista previa" muestra un diálogo de ancho de teléfono con la semana como en la app ("Semana X de N", rutinas y
    prescripciones) y chips para cambiar de semana.
  - Una plantilla que no es editable (una global para un profe) se abre en solo lectura con "Duplicar para editar".
- **Plan de un alumno** (`/alumnos/[id]/plan`). Usa el mismo editor de árbol y guarda con `PUT /api/alumnos/{id}/plan`.
  Si el alumno sigue el plan generado, el editor arranca con ese contenido y el nombre "Plan personalizado", y avisa que
  al guardar pasa a ser un plan propio del alumno. Sin plan muestra un estado vacío.
- **Asignar** (diálogo desde la plantilla o desde la ficha). Selector múltiple de alumnos con búsqueda y fecha de inicio,
  por defecto el próximo lunes. Antes de confirmar avisa qué alumnos ya tienen un plan activo que se va a cerrar.

**Cómo quedó (fase 13: profes y mi cuenta).**
- **`/profes`** (solo admin: el middleware manda a un profe al dashboard, y el BFF corta `GET /api/usuarios?rol=profe`
  y `POST /api/usuarios/profes`). DataGrid con nombre, email, cantidad de alumnos, alta y estado, con búsqueda de
  300 ms y filtro de estado. La cantidad de alumnos no se puede ordenar porque la API no ofrece ese orden. Tocar la fila
  o "Ver sus alumnos" abre `/alumnos?profeId={id}`, que para el admin arranca con ese profe en el filtro. El menú "⋯"
  ofrece además editar, resetear contraseña y activar o desactivar.
- **`/profes/nuevo`.** Nombre, apellido, email y teléfono en columnas. Muestra el mismo modal de la contraseña temporal,
  con el mensaje de WhatsApp que lleva el link de la web en lugar del de la app.
- **`/mi-cuenta`.** "Mis datos" muestra los roles. Se editan nombre, apellido y teléfono; el email queda de solo lectura
  porque `PUT /api/auth/yo` no lo acepta. Debajo, el cambio de contraseña con las mismas reglas que
  `/cambiar-password`.
- **Decisión:** Mi cuenta usa su propio route handler, `/bff/auth/yo` (GET y PUT), en lugar del proxy genérico. Después
  de guardar, reescribe la cookie de sesión firmada con el nombre nuevo. Si no lo hiciera, el menú del usuario volvería
  a mostrar el nombre viejo al recargar. El mismo helper (`actualizarSesion`) marca `debeCambiarPassword` cuando la API
  devuelve 403 `DEBE_CAMBIAR_PASSWORD`.

### 13.5 Deploy

- `Dockerfile` multi-stage (deps → build → runner `node:22-alpine` con el output standalone), usuario no root,
  puerto 3000.
- `deploy/docker-compose.yml` en `/opt/formio-web`: servicio `formio-web` con la imagen de GHCR, `127.0.0.1:3010:3000`,
  red externa `formio-net`, `restart: unless-stopped`, `env_file: .env`, `API_INTERNAL_URL=http://formio-api:8080` fijo.
- GitHub Actions (`.github/workflows/deploy.yml`): en push a `main` → lint + typecheck + tests + build → imagen a GHCR
  (`ghcr.io/<GHCR_USERNAME>/formio-web:<sha>` y `:latest`) → SSH al VPS → `docker login` → genera
  `/opt/formio-web/.env` → `docker compose pull` y `up -d` → smoke test a `http://127.0.0.1:3010/login` (200); si falla,
  vuelve a la imagen anterior.
- Secrets del repo `formio-web`: `GHCR_USERNAME`, `GHCR_TOKEN`, `VPS_HOST`, `VPS_PORT`, `VPS_USER`, `VPS_SSH_KEY`,
  `FORMIO_API_KEY`, `SESSION_SECRET`.

**Cómo quedó (fase 14).**
- **`Dockerfile`.**
  - El build no necesita ningún secret: la web no usa variables `NEXT_PUBLIC_*`, así que la imagen no lleva ninguno.
    `FORMIO_API_KEY` y `SESSION_SECRET` entran recién al arrancar, desde `.env`.
  - El runner corre con el usuario `nextjs` (uid 1001), `TZ=America/Argentina/Cordoba`, y tiene un `HEALTHCHECK`
    contra `/login`.
  - `.dockerignore` deja afuera `tests`, `deploy`, `.env*` y `.next`.
- **`deploy/docker-compose.yml`.** Proyecto `formio-web`, contenedor `formio-web`. Si falta `FORMIO_WEB_IMAGEN` en el
  `.env`, compose falla con un mensaje claro.
- **`.github/workflows/ci.yml`.** Lint, typecheck, tests y build en cada PR. Es un workflow reutilizable, así el deploy
  lo llama sin correr todo dos veces (mismo esquema que `formio-api`).
- **`.github/workflows/deploy.yml`.**
  1. CI, y después build y push a GHCR con caché de GitHub Actions.
  2. Copia `docker-compose.yml` a `/opt/formio-web` por SCP.
  3. Por SSH:
     - verifica que exista `formio-net`;
     - valida los secrets: que no estén vacíos, que no tengan comillas simples ni saltos de línea, y que
       `SESSION_SECRET` tenga al menos 32 caracteres;
     - hace `docker login`;
     - escribe el `.env` con `umask 077`: `FORMIO_WEB_IMAGEN`, `FORMIO_API_KEY` y `SESSION_SECRET`;
     - corre `compose pull` y `up -d`;
     - hace hasta 6 intentos de smoke test, cada 5 s, esperando 200 en `/login`.
  4. Si el smoke test falla, muestra los logs y reescribe el `.env` con la imagen anterior (la lee del `.env` previo)
     antes de levantarla de nuevo. En el primer deploy no hay una imagen anterior a la que volver.
- **Tests de la web** (fases 9 a 14): 9 archivos, 94 tests.
  - Formularios con zod.
  - Middleware: redirecciones por rol y por `debeCambiarPassword`, y el bloqueo de llamadas de admin en el BFF.
  - Editor de plantillas: agregar, reordenar y duplicar semana, rutina y ejercicio, validaciones y el árbol que se
    guarda.
  - Modal de contraseña temporal y mensajes de WhatsApp.
  - Menús por rol, profes, Mi cuenta, y `/bff/auth/yo` en el runtime de node.
- **Valores a cargar.** `FORMIO_API_KEY` es la misma clave que usa la API. `SESSION_SECRET` es nueva: generala con
  `openssl rand -base64 48`.

### 13.6 nginx

Bloques a agregar en el `server` de `formio.canchayasoft.com`. Los bloques actuales de `/api`, `/health` y `/media`
quedan como están. nginx elige siempre el prefijo más largo, así que `location /` no les gana a ellos, y
`location = /descargar` gana por ser exacto. Si el `server` ya tiene un `location /`, este lo reemplaza.

```nginx
# Web de gestión (formio-web): todo lo que no sea /api, /health, /media ni /descargar.
location / {
    proxy_pass http://127.0.0.1:3010;
    proxy_http_version 1.1;
    proxy_set_header Host $host;
    proxy_set_header X-Real-IP $remote_addr;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    # Las imágenes de ejercicios (hasta 2 MB cada una) pasan por /bff/api como multipart.
    client_max_body_size 5m;
}

# APK más reciente de la app (lo copia el workflow de formio-app).
location = /descargar {
    alias /opt/formio/descargas/formio.apk;
    types { }
    default_type application/vnd.android.package-archive;
    add_header Content-Disposition 'attachment; filename="formio.apk"' always;
    add_header Cache-Control "no-cache" always;
}
```

En el `location /api` que ya existe, confirmá que esté
`proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;`. Es lo que permite que el rate limit del login cuente
por IP real (sección 12.1). Si falta, todo sigue funcionando, pero con un solo cupo de intentos para todos.

Notas:
- En nginx, un `add_header` dentro de un `location` hace que ese bloque no herede los `add_header` del `server`, por
  ejemplo HSTS. Si el `server` define HSTS con `add_header`, repetilo dentro de `location = /descargar`. La web manda
  sus propios encabezados de seguridad, así que `location /` no lo necesita.
- La carpeta `/opt/formio/descargas` la crea el workflow de la app. El usuario de nginx (`www-data`) tiene que poder
  leer el archivo, que se sube con permisos 644.
- Para aplicarlo: `sudo nginx -t && sudo systemctl reload nginx`.

## 14. App Android: multiusuario

- Login con `debeCambiarPassword: true` → pantalla obligatoria de cambio de contraseña (mismas reglas que la web:
  8+ caracteres, una letra y un número) antes de entrar; al cambiarla guarda los tokens nuevos.
- 401 `USUARIO_DESACTIVADO` → cierra la sesión con el mensaje "Tu usuario está desactivado. Hablá con tu profe.".
  403 `DEBE_CAMBIAR_PASSWORD` (o 401 con ese código) → va a la pantalla de cambio de contraseña.
- 429 `LIMITE_COACH` → en el Coach: "Llegaste al límite de mensajes de hoy. Mañana seguimos." (sin perder lo escrito).
- Gym muestra el nombre del plan y "Semana X de N" (de `plan` en `rutina-del-dia` / `GET /api/plan`).
- Workflow del APK: además del artifact, copia el APK por SCP a `/opt/formio/descargas/formio.apk` (reemplaza el
  anterior; sube a un temporal y lo mueve, así nunca se sirve a medias). Secrets nuevos del repo `formio-app`:
  `VPS_HOST`, `VPS_PORT`, `VPS_USER`, `VPS_SSH_KEY`.

**Cómo quedó (fase 15).** Para el dueño no cambia nada: su login devuelve `debeCambiarPassword: false` y sigue con el
plan generado, ahora con el encabezado "Semana X".
- **Sesión.**
  - `SessionStatus` suma `mustChangePassword`.
  - El flag `debeCambiarPassword` del login y del refresh se guarda en el Keystore junto con los tokens
    (`formio.debe_cambiar_password`). Así, si se cierra la app sin cambiar la contraseña, al abrirla vuelve a la pantalla
    obligatoria.
  - Mientras dure ese estado, el router solo deja entrar a `/cambiar-password`.
- **Pantalla de cambio de contraseña.**
  - Campos: contraseña actual o temporal, nueva y repetición, con las reglas visibles y marcadas en vivo, y "Salir"
    para cerrar la sesión.
  - Valida en la app lo mismo que la API, incluido que la nueva sea distinta de la actual.
  - Llama a `POST /api/auth/cambiar-password` y guarda los tokens que devuelve. Los errores de validación de la API se
    muestran en su campo.
- **Interceptor.**
  - 403 o 401 `DEBE_CAMBIAR_PASSWORD`, por ejemplo cuando le resetean la contraseña con la app abierta: marca la sesión y
    va a la pantalla, sin borrar los tokens.
  - 401 `USUARIO_DESACTIVADO`, en cualquier pedido o en el refresh: borra los tokens, vuelve al login y muestra el aviso
    "Tu usuario está desactivado. Hablá con tu profe.". El login de un usuario desactivado muestra el mismo mensaje.
  - El worker de recordatorios no consulta nada mientras la contraseña sea temporal, y ante esos dos códigos no
    reintenta.
- **Coach.** 429 `LIMITE_COACH` muestra "Llegaste al límite de mensajes de hoy. Mañana seguimos." y devuelve el texto al
  input.
- **Gym.**
  - Encabezado con el nombre del plan, "Semana X de N" (solo "Semana X" en el plan generado, que no tiene
    `cantidadSemanas`) y un chip "Terminado". Los datos salen de `plan` en `rutina-del-dia`.
  - Pasada la última semana se muestra "Semana N de N", porque la API repite la última.
  - La card de hoy muestra solo la fase, porque la semana ya está arriba.
- **Workflow del APK.**
  - Después de subir el artifact verifica los 4 secrets `VPS_*`. Si falta alguno, el artifact queda igual y el job
    falla avisando que no se publicó.
  - Crea `/opt/formio/descargas`, sube el archivo como `formio.apk.subiendo`, lo pasa a 644 y lo renombra a
    `formio.apk` con `mv`, que es atómico.
  - El `VPS_USER` es el mismo que usa el deploy de la API, que ya escribe en `/opt/formio`.
- **Tests.**
  - Interceptor: desactivado en el pedido y en el refresh, y `DEBE_CAMBIAR_PASSWORD`.
  - Repositorio: login con temporal, cambio de contraseña, errores por campo y desactivado.
  - Flujo de pantallas: temporal, reglas, errores, entrada a la app, reapertura y reseteo con la app abierta.
  - Coach con `LIMITE_COACH`, y Gym con el plan asignado.
  - El golden de Gym se regeneró por el encabezado nuevo.
