# GocDeployManager Fluent — Historial y contexto del proyecto

> Documento de referencia para retomar el trabajo sin re-explorar el código.
> Última revisión: 2026-12-01.
> Proyecto hermano del original (`GocDeployManager`, WPF sobre .NET Framework 4.8), que se **conserva intacto**.

## 1. Qué es y por qué existe

Reescritura de la aplicación de despliegue (Bitbucket → git → MSBuild → copia al destino → historial en SQL Server)
con el objetivo de una **versión más profesional y con mejor diseño**, sin perder funcionalidad.

**Decisión de plataforma:** C# + **.NET 10 (LTS)** + **WPF UI** (estilo Fluent / Windows 11), instalación **por PC**.

- Se evaluó un modelo web centralizado (ASP.NET Core + Blazor). Se descartó porque obligaba a ejecutar los despliegues
  con una **cuenta de servicio** y otorgarle permisos sobre todos los destinos, con demoras de solicitud de permisos.
  En el modelo de escritorio cada operador despliega con **sus propios permisos de Windows**.
- No se cambió de lenguaje: el diseño depende del framework de UI, no del lenguaje, y la lógica (Domain/Application/
  Infrastructure) ya estaba bien separada y probada. Git, MSBuild, DPAPI y SQL Server son nativos en C#/Windows.
- Se eligió .NET 10 y no .NET 8 porque .NET 8 terminó su soporte en noviembre de 2026.

La funcionalidad es la del original (ver su `docs/HISTORIAL.md` para el flujo de despliegue detallado, roles y modelo de
datos): GOC / rama estándar / otra rama, ambientes con rutas destino, sistemas con secuencia de build, usuarios y
roles, historial con exportación Excel/PDF, sin cancelación una vez iniciado el despliegue.

## 2. Arquitectura

Igual que el original (Clean Architecture); las cinco capas de lógica se copiaron y solo se retargetearon a `net10.0-windows`.

| Proyecto | Rol |
|---|---|
| `Common` | `Guard`, `Result` / `Result<T>` |
| `Domain` | Entidades e interfaces |
| `Application` | Casos de uso: `DeploymentOrchestrator`, `AuthenticationService`, `UserManagementService`, `AmbienteManagementService`, `SistemaManagementService`, `RamaManagementService`, `HistorialQueryService` |
| `Infrastructure` | `GitClient`, `MsBuildRunner`, `FileDeployer`, repos `SqlServer*`, `SqlServerExclusionRulesRepository` |
| `Services` | `NLogAppLogger`, `DpapiCredentialProtector`, `Pbkdf2PasswordHasher` |
| `UI` (nuevo) | WPF UI. `Bootstrapper` = composition root |

Estructura de la UI (`src/GocDeployManager.UI`):

- `App.xaml(.cs)`: recursos globales (estilos `PanelContenedor`, `ItemListaSutil`, `EtiquetaDetalle`), manejador global de
  excepciones, inicio de tema y login.
- `Login/`: `LoginWindow` (incluye modo «primer arranque» para crear el administrador).
- `Shell/ShellWindow`: `NavigationView` lateral + botón de tema en la barra de título. Las páginas se **cachean** (un
  despliegue en curso sobrevive a la navegación).
- `Shell/Pages/`: `DespliegueView` + `DespliegueViewModel` (MVVM con CommunityToolkit.Mvvm), `HistorialView`,
  `ConfiguracionView` y `Configuracion/` (una pestaña por `UserControl`: Usuarios, Ambientes, Sistemas, Ramas, General).
- `Tema/TemaManager`: Sistema / Claro / Oscuro, preferencia en `%APPDATA%\GocDeployManager\preferencias.json`.

Despliegue y Historial usan MVVM / code-behind según la complejidad; Configuración es code-behind simple por pestaña
(formularios maestro-detalle). No hay un contenedor de DI: se mantiene el `Bootstrapper` manual del original.

**Despliegue desde carpeta local** (2026-12-10, no existe en el original): `ReferenciaDespliegue.DesdeCarpetaLocal` y un
constructor de `SolicitudDespliegue` con una carpeta por sistema. El orquestador revisa todas las carpetas antes de
empezar, omite el clonado y guarda las rutas en `Observaciones` (sin cambios de esquema). La UI recuerda las carpetas en
`%APPDATA%\GocDeployManager\carpetas-locales.json`. No está restringido por ambiente (también permite Producción).

## 3. Diferencias respecto al original

| Tema | Original | Fluent |
|---|---|---|
| Plataforma | .NET Framework 4.8 | .NET 10 (autocontenido en el paquete) |
| UI | Material Design (MaterialDesignThemes) | WPF UI (Fluent): Mica, `NavigationView`, tema del sistema |
| Navegación | Ventana principal + diálogos modales | Shell con menú lateral y páginas; detalle del historial en panel lateral; avisos en línea |
| Configuración de la app | `App.config` (rutas, conexión, tema) | `appsettings.json` + `appsettings.local.json` (no versionado) |
| Pestaña *General* | Editable (escribía `App.config`) | **Solo lectura**; TI edita los archivos de configuración |
| Tema | Claro/Oscuro en `App.config` | Sistema/Claro/Oscuro por usuario en `%APPDATA%` |
| Cadena de conexión | Contraseña `sa` en texto plano en el repo | Autenticación integrada por defecto; nada de credenciales en el repo |
| SQL | `System.Data.SqlClient` | `Microsoft.Data.SqlClient` |
| PBKDF2 | Constructor `Rfc2898DeriveBytes` | `Rfc2898DeriveBytes.Pbkdf2` (mismos bytes; hay test de compatibilidad) |
| Distribución | Binarios versionados en `version/` | ZIP autocontenido + instalador por usuario (`installer/`) |

## 4. Decisiones técnicas y trampas encontradas

- **SDK fijado** (`global.json`, 10.0.x, sin preliminares). La máquina de desarrollo tiene también el SDK 11 RC; sin el
  `global.json` el release se compilaría con una vista previa.
- **`Path.Combine` ya no valida caracteres inválidos** en .NET moderno (en Framework lanzaba `ArgumentException`). El
  orquestador dependía de eso; se agregó `CombinarRutaValidada` en `DeploymentOrchestrator` para conservar el
  comportamiento (dos tests lo cubren).
- **Licencia de PDF.** `PDFsharp` 6.x es **AGPL-3.0** (exige licencia comercial para software no abierto) y su
  `CheckLicense` falla sin ella. Se usa `PdfSharp 1.50.5147` (MIT, el mismo del original); funciona en .NET 10 con el aviso
  NU1701 silenciado. **Decisión legal pendiente** si se quiere una alternativa mantenida.
- **`System.Security.Cryptography.Pkcs`**: llega transitivo desde SqlClient con vulnerabilidad conocida en 9.0/10.0; se
  fijó la 11.0.0 en `Infrastructure`.
- **`ui:Card` desborda contenido con scroll**: mide a su hijo con alto infinito (tablas, listas, log, detalle). Se
  reemplazó, para esos casos, por `Border` con el estilo `PanelContenedor`. Cards de formularios sí siguen siendo `ui:Card`.
- **El `NavigationView` mide las páginas con alto infinito.** Cada página fija su alto al `ViewportHeight` del
  `ScrollViewer` ancestro (`Border Height="{Binding ViewportHeight, ...}"` con `Padding`; un `Margin` en el `Grid` raíz
  se suma al alto y desborda).
- **`ListBoxItem` seleccionado** con el acento del sistema daba texto oscuro sobre fondo saturado: estilo `ItemListaSutil`
  (fondo suave + barra de acento).
- **Colores semánticos** (éxito/error/advertencia) vienen de recursos del tema (`SystemFillColor*Brush`), no de
  valores fijos; en la UI se asignan con `SetResourceReference` para que sigan al tema.
- **`CommandParameter` de XAML llega como texto**: un `RelayCommand(bool)` falla en tiempo de ejecución.
- **Recurso `app.ico`** debe ser `<Resource>` y referenciarse con URI `pack://application:,,,/GocDeployManager;component/app.ico`.
- **JSON de configuración**: las barras `\` deben duplicarse (`\\`); un JSON inválido en `appsettings.local.json` impide
  arrancar (el mensaje lo dice).
- Un error no controlado en la UI muestra un cuadro «Error inesperado» en vez de cerrar la aplicación.

## 5. Instalador y distribución

No se usó Inno Setup ni WiX: no estaban instalados, y WiX 4+ tiene condiciones de licencia que no se quiso decidir.
Se optó por un instalador **sin dependencias, por usuario y sin administrador** (los permisos elevados eran justo el
problema que motivó la decisión de plataforma). Ver [manual-instalacion.md](manual-instalacion.md).

- `installer/publish.ps1` → `dotnet publish` autocontenido `win-x64` + scripts + ZIP en `artifacts/` (~69 MB).
  Nunca incluye `appsettings.local.json`.
- `installer/install.ps1` → copia a `%LOCALAPPDATA%\Programs\GocDeployManager`, accesos directos, registro en
  `HKCU\...\Uninstall`; en actualización conserva `appsettings.local.json` y `Data`.
- `installer/uninstall.ps1` → quita accesos y registro; conserva datos salvo `-EliminarDatos`. Se borra a sí mismo
  mediante un proceso `cmd` aparte.
- Los `.ps1` están en **ASCII** (sin tildes) a propósito: PowerShell 5.1 lee mal UTF-8 sin BOM.
- Probado de punta a punta en una carpeta de prueba: instalar, ejecutar lo instalado, actualizar (conserva config y
  datos), desinstalar (con y sin `-EliminarDatos`).

## 6. Cómo trabajar con este proyecto

- Compilar/probar: ver el [README](../README.md). Los tests de `Infrastructure` necesitan LocalDB.
- Entorno de desarrollo usado: base LocalDB `GocDeployFluentDev` (esquema de `sql/`), conexión en
  `appsettings.local.json` (ignorado por git), un usuario administrador de desarrollo creado con el servicio
  `UserManagementService`. Datos de ejemplo insertados con SQL; **no** son datos reales.
- Al agregar funcionalidad: lógica en `Application`/`Domain` con `Result<T>`, implementación en `Infrastructure`,
  cableado solo en `Bootstrapper`, UI en `UI`. Comentarios y nombres en español.
- Cuidado con el nombre `Application`: choca con el espacio de nombres `GocDeployManager.Application`; usar
  `System.Windows.Application`. Lo mismo con `TextBlock`/`TextBox` si se importan `Wpf.Ui.Controls` y
  `System.Windows.Controls`.
- Verificación visual usada: lanzar la app y manejarla con UI Automation (clics por coordenadas) y capturas de
  ventana. `SendKeys` solo con comprobación previa de que la ventana de la app tiene el foco.

## 7. Línea de tiempo

| Fecha | Hito |
|---|---|
| 2026-12-01 | Decisión de plataforma (C# + .NET 10 + WPF UI, instalación por PC) y proyecto nuevo `GocDeployManagerFluent` |
| 2026-12-01 | Capas de lógica en .NET 10; 110 tests en verde (Path.Combine, SqlClient, DPAPI package) |
| 2026-12-01 | UI: shell Fluent, login, Despliegue (MVVM), Configuración (5 pestañas), Historial (filtros, detalle, Excel/PDF) |
| 2026-12-01 | Tema Sistema/Claro/Oscuro; correcciones de layout (`ui:Card`, alto de páginas) |
| 2026-12-01 | Instalador por usuario, global.json, PBKDF2 sin API obsoleta (111 tests), documentación |
| 2026-12-10 | v2.1.0: despliegue desde **carpeta local** (sin git) para probar cambios no subidos; 115 tests |
| 2026-12-16 | v2.2.0: íconos de estado sobre la barra de progreso (destello animado `Destello`, verde/rojo al terminar) |
| 2026-12-30 | v2.3.0: respaldo automático antes de cada despliegue y reversión desde el Historial (`ZipRespaldoStore`, `RespaldoService`, `RespaldosWindow`); 128 tests |
| 2026-12-30 | v2.3.0: confirmación escrita en ambientes críticos (`AmbientesCriticos`, `ConfirmarCriticoWindow`); 143 tests |
| 2026-12-30 | v2.3.0: tiempos máximos en git/MSBuild y bloqueo por ambiente entre operadores (`EjecutorDeProcesos`, `SqlServerBloqueoDespliegue`); 160 tests |
| 2026-12-30 | v2.3.0: verificación previa al despliegue (git, MSBuild, destinos escribibles, espacio libre; `VerificadorEntorno`); 177 tests |
| 2026-12-30 | v2.3.0: reglas de exclusión editables y compartidas (tabla `ReglaExclusion`, pestaña Exclusiones); 214 tests |
| 2026-12-30 | v2.3.0: CI (`scripts/ci.ps1`, GitHub Actions) y pruebas de despliegue de punta a punta con herramientas reales; 221 tests |
| 2026-12-30 | v2.3.0: despliegue de varios sistemas en tres fases y reversión automática si falla una copia (`RestauradorDeRespaldos`); 234 tests |
| 2026-12-30 | v2.3.1: estado por sistema en la pantalla de despliegue y búsqueda/filtros del registro; 238 tests |
| 2026-12-30 | v2.3.2: aviso al terminar el despliegue (barra de tareas y sonido, `AvisoDeFin`) |
| 2026-12-30 | v2.3.3: copia diferencial (`FileDeployer`, `ResultadoArchivo`) y selector de carpeta en Ambientes; 248 tests |
| 2026-12-30 | v2.3.4: avisos por correo (SMTP) y Teams (webhook) al terminar despliegues y reversiones; `INotificadorDespliegue`; 284 tests |
| 2026-12-30 | v2.3.5: estado actual por sistema antes de desplegar, aviso permanente de ambiente crítico y confirmación escrita al revertir en ambientes críticos; 291 tests |
| 2026-12-30 | v2.3.6: pruebas automáticas de la interfaz (`tests/GocDeployManager.UI.Tests`, 23 pruebas sobre la aplicación WPF real); 314 tests |
| 2026-12-30 | v2.3.7: 8 temas nuevos (5 oscuros, 3 claros) con menú de temas; 27 pruebas de interfaz, 318 en total |
| 2026-12-30 | v2.4.0: actualización automática (origen en carpeta de red o URL, SHA-256, instalación sobre la misma carpeta) |

## 8. Pendientes y deuda conocida

**Sin validar todavía**
- **Despliegue real de punta a punta**: desde v2.3.0 hay una corrida automatica real (`tests/GocDeployManager.EndToEnd.Tests`:
  git.exe, MSBuild.exe de Framework, FileDeployer y LocalDB reales; Bitbucket se sustituye por un repositorio git local).
  **Sigue sin probarse** contra Bitbucket real (autenticacion, repos grandes), contra los repos reales de SIT/IDI/ProPag (sus
  proyectos .NET Framework, NuGet, rutas UNC de ambientes) ni con la interfaz.
- **Escritura desde Configuración** (guardar/eliminar ambientes, sistemas, ramas, usuarios): se verificó que las
  pantallas cargan y se ven bien; las operaciones se apoyan en servicios con tests, pero no se ejercitaron desde la UI.
- **Botones de exportación** del Historial: el exportador se probó aparte (Excel y PDF generan archivo); no se usó el
  cuadro de guardado.
- **Log de Despliegue en tema claro** (necesita un despliegue real con líneas de salida) y **seguimiento en vivo del
  tema de Windows** en modo Sistema.

**Decisiones o mejoras abiertas**
- **Licencia/alternativa para PDF** (ver sección 4).
- ~~Reglas de exclusión editables~~: resuelto en v2.3.0 (ver abajo).
- **Firma de código** del ejecutable y mecanismo de **actualización automática** (hoy: reinstalar el ZIP nuevo).
- ~~Tests de interfaz~~: resuelto en v2.3.6 (ver abajo); siguen pendientes la firma de código y la actualización automática.
- Heredados del original (siguen vigentes): (`GitClient`/`MsBuildRunner` ya tienen timeout desde v2.3.0); el fallo parcial con varios sistemas se resolvió en v2.3.0 (ver abajo);
  `FileDeployer` borra en el destino lo que no está en el origen
  (desde v2.3.0 con respaldo previo, ver abajo); los mensajes de error en pantalla muestran solo la primera línea (el detalle queda en el historial).
- **Seguridad del repo original**: su `App.config` versionado contiene la contraseña `sa` en texto plano y sigue en el
  historial de git. Conviene **rotarla**; este proyecto nuevo no la usa.

**Respaldo y reversión (v2.3.0)**
- Diseño: `IRespaldoStore` (Domain) → `ZipRespaldoStore` (ZIP + manifiesto `.json` en `Data\Respaldos\{ambiente}\{sistema}\`).
  Sin tablas nuevas: el esquema lo administra un DBA. El orquestador respalda **después** de compilar y **antes** de copiar;
  si falla el respaldo, aborta sin tocar el destino. Los ids de respaldo quedan en `Observaciones` del historial.
- `RespaldoService.Restaurar` lee el ZIP, respalda el estado actual (la reversión es reversible), copia con `FileDeployer`
  respetando exclusiones y registra una fila `REVERSIÓN` en el historial.
- **Pendientes**: los respaldos son locales al equipo que despliega (usar `Rutas:Respaldos` en una carpeta compartida para
  verlos desde otros equipos); no hay reversión automática si falla el sistema 2 de 3; no se probó la ventana
  `RespaldosWindow` con un despliegue real; destinos muy grandes aumentan el tiempo de despliegue (el ZIP se crea antes de copiar).

**Confirmación en ambientes críticos (v2.3.0)**
- «Crítico» se define por nombre en `appsettings` (`AmbientesCriticos`, por defecto `Producción`), no en la base: el esquema
  lo gestiona un DBA. Comparación sin mayúsculas ni tildes (`AmbientesCriticos`, con tests).
- La confirmación vive en `DespliegueViewModel.ConfirmarCritico` (delegado que asigna la vista). Si el delegado falta, un
  ambiente crítico **no se despliega** (falla cerrado). La ventana exige escribir el nombre del ambiente.
- Pendiente: ventana sin probar visualmente; el nombre del ambiente es la única marca (no hay señal visual en la pantalla
  principal de que el ambiente elegido es crítico).

**Timeouts y bloqueo por ambiente (v2.3.0)**
- `EjecutorDeProcesos` (Infrastructure) ejecuta git/MSBuild con salida en vivo y tiempo máximo opcional; al agotarse hace
  `Kill(entireProcessTree: true)` (MSBuild lanza procesos hijos que, si no, mantienen abiertos los flujos y bloquean la espera).
  Config `Tiempos:GitMinutos` (10) / `Tiempos:MsBuildMinutos` (30); 0 = sin límite. La copia de archivos (`FileDeployer`) **no** tiene timeout.
- Bloqueo: `IBloqueoDespliegue` → `SqlServerBloqueoDespliegue`, tabla `DespliegueEnCurso` (PK = ambiente, autocreada como
  `RamaConfigurada`). Latido cada 30 s, vencimiento 2 min, horas del servidor SQL (no de cada PC), `Serializable` +
  `UPDLOCK/HOLDLOCK` y reintento ante interbloqueo (1205). Lo toman el orquestador y `RespaldoService.Restaurar`.
- **Decisión: falla abierto.** Si la tabla no existe y no se puede crear (o la base no responde al pedir el bloqueo), se
  avisa en la salida y se despliega igual: de lo contrario una instalación sin permiso de `CREATE TABLE` no podría desplegar.
  Si se prefiere cerrar, basta tratar `NoDisponible` como `Ocupado` en el orquestador y en el servicio.
- Un despliegue rechazado por ambiente ocupado **no** se registra en el historial (no hubo despliegue); sí en el log.
- **Pendientes**: el bloqueo es por ambiente completo (dos sistemas distintos del mismo ambiente no pueden desplegarse a la
  vez); no hay botón para liberar a la fuerza un ambiente (hay que esperar 2 min o borrar la fila); la carpeta de clonado
  sigue siendo por equipo, no se bloquea entre instancias de la misma PC más allá del propio ambiente; sin probar con UI real.

**Verificación previa (v2.3.0)**
- `IVerificadorEntorno` → `VerificadorEntorno`. Se ejecuta tras tomar el bloqueo del ambiente y antes de clonar: git responde
  (`--version`, 15 s), MSBuild existe, cada destino (y la carpeta de clonado, si hay git) admite escritura y tiene al menos
  `Validacion:EspacioMinimoMB` libres. Reúne **todos** los problemas en un solo error («Verificación previa: a | b»), que
  queda en el historial como despliegue fallido (etapa «Verificación previa»). En despliegue desde carpeta local no se exige git ni clonado.
- La prueba de escritura crea y borra `.goc-prueba-<guid>.tmp` en el destino (o en su carpeta existente más cercana si aún no
  existe). El espacio libre usa `GetDiskFreeSpaceEx`, que sí funciona con rutas UNC; si no se puede obtener → solo advertencia.
- Añade un hito más al resumen de progreso («Verificando el entorno…»); el test de hitos se actualizó (8).
- **Pendientes**: no verifica el espacio de la carpeta de respaldos ni valida credenciales de Bitbucket / alcance del repositorio
  (un `git ls-remote` previo lo permitiría); la reversión (`RespaldoService`) no hace verificación previa; el espacio exigido es
  fijo, no estimado según el tamaño real del contenido a copiar.

**Reglas de exclusión editables (v2.3.0)**
- Antes: `Data\Config\ExclusionRules.json` **por equipo**, sin pantalla: cada PC podía proteger archivos distintos (y un equipo sin
  el archivo usaba solo `web.config`). Ahora: tabla `ReglaExclusion` compartida (`SqlServerExclusionRulesRepository`), pestaña
  *Configuración › Exclusiones* y `ReglasExclusionService` (valida, rechaza duplicados sin distinguir mayúsculas y patrones
  que coinciden con todo —`*`, `*.*`, `?`—; registra en el log quién cambió qué).
- Migración sin script: la tabla se autocrea (como `RamaConfigurada`) y se **siembra una sola vez** con el JSON del equipo que
  la crea (o `web.config` si no hay/está ilegible). Un JSON posterior de otro equipo se ignora. `JsonExclusionRulesRepository` se eliminó.
- Seguridad operativa: si las reglas no se pueden leer, el despliegue **no arranca** (falla como «Verificación previa», queda en el
  historial) y la reversión tampoco; antes la excepción saltaba en mitad del despliegue. Guardar una lista sin protección para
  `web.config` pide confirmación explícita.
- Pendientes: el patrón se compara solo con nombres de archivo (no hay exclusión de **carpetas**, p. ej. `App_Data`); sin
  historial de cambios más allá del log; la pantalla no se probó visualmente.

**CI y pruebas de punta a punta (v2.3.0)**
- `scripts/ci.ps1` (ASCII, PowerShell 5.1): verifica SDK/git/MSBuild Framework/LocalDB (crea `MSSQLLocalDB` si falta la instancia),
  compila Release, `dotnet test` de toda la solución con `.trx` por proyecto en `artifacts/test-results`, y `-Empaquetar` opcional.
  Se ejecutó completo en local: 221 tests en ~1 min. `.github/workflows/ci.yml`: compilar y probar en push/PR y, en master/main,
  publicar el ZIP. **El flujo de GitHub no se ha ejecutado**: este repositorio no tiene remoto. Supone un runner Windows con LocalDB
  (el script falla con un mensaje claro si no lo hay); si no la trae `windows-latest`, hay que instalarla o usar un runner propio.
  Si el remoto es Bitbucket, Pipelines no ofrece runners Windows alojados: haría falta un runner Windows propio que ejecute `ci.ps1`.
- `tests/GocDeployManager.EndToEnd.Tests` (6 escenarios, ~16 s): primer despliegue, segundo con `web.config` protegido y
  altas/bajas + respaldo + **reversión**, fallo de compilación (destino intacto, sin respaldo), rama inexistente, ambiente
  ocupado y destino inutilizable. Se omiten (`Assert.Ignore`) si no hay git o el MSBuild de Framework.
- La primera corrida real encontró un **defecto**: la verificación previa daba por bueno un destino que existía como *archivo*
  (o con un archivo en un tramo de la ruta) y el fallo aparecía tras clonar y compilar. Corregido en `VerificadorEntorno`.
- Las pruebas `[Explicit]` «Real» de Infrastructure (rutas de `D:\Desarrollo\...`) siguen fuera de la ejecución normal.

**Varios sistemas: todo o nada (v2.3.0)**
- `DeploymentOrchestrator` pasó de «por sistema: validar→clonar→compilar→respaldar→copiar» a **tres fases**: (1) preparar todos
  (validar, clonar, compilar; también se valida aquí la carpeta precompilada); (2) respaldar todos los destinos; (3) copiar.
  Un fallo en las fases 1-2 no toca ningún ambiente. El número de etapas de progreso no cambia (el indicador de la UI sigue válido),
  solo su orden: ahora todas las de Validación/Clonado/Compilación van antes que las de Despliegue.
- Si una copia falla (fase 3) se llama a `RevertirAutomaticamente`: restaura, en orden inverso, cada sistema cuya copia empezó
  —**incluido el que falló**, que pudo quedar a medias— con `RestauradorDeRespaldos` (extrae a una carpeta temporal y copia con
  `FileDeployer` respetando exclusiones; sin bloqueo ni historial propios porque el ambiente ya está reservado). El resumen
  («Se revirtió automáticamente: IDI, SIT», «NO se pudo revertir: …», «Sin contenido previo…») se agrega al error del
  despliegue, que queda como Fallido en el historial. `Despliegue:RevertirSiFalla=false` lo desactiva.
- `RespaldoService` (reversión manual) usa ahora el mismo `RestauradorDeRespaldos`.
- Probado con simulaciones (10 casos) y con herramientas reales (3): copia que falla a mitad del segundo sistema —provocada
  con una carpeta que ocupa el nombre de un archivo del despliegue—, compilación fallida del segundo y éxito de ambos.
- **Pendientes y límites**: un sistema sin contenido previo (primer despliegue) no tiene respaldo, así que no se puede
  revertir y sus archivos nuevos quedan; la reversión automática no cubre procesos externos que reaccionen a los archivos
  durante la ventana entre copia y reversión (p. ej. el sitio reiniciándose en IIS); no hay reversión si la aplicación se
  cierra a la fuerza a mitad de la fase 3 (el ambiente se libera por vencimiento del latido y quedan los respaldos para restaurar a mano).

**Estado por sistema y búsqueda en el registro (v2.3.1)**
- `MensajeSalidaDespliegue` admite un cambio de estado (`EstadoSistema` + `SistemaCodigo`, enum `EstadoSistemaDespliegue`) además
  de las líneas de salida; el orquestador lo emite en cada transición (`ReportarEstado`) y la pantalla lo traduce a un indicador
  por sistema sin escribirlo en el registro. Los mensajes de estado no son resumen, así que el progreso global no cambia.
- El registro se muestra con `ICollectionView` y filtro (texto, solo errores/advertencias, ocultar detalle); filtrar por sistema usa
  el prefijo `[Nombre]` que llevan sus líneas.
- **Pendiente / no verificado**: la pantalla se compiló pero no se abrió con un despliegue real; no hay tests de interfaz.

**Aviso al terminar el despliegue (v2.3.2)**
- `AvisoDeFin` (UI): si la ventana no está activa al terminar, `FlashWindowEx` hace parpadear el botón de la barra de tareas
  hasta que vuelva al frente, `TaskbarItemInfo` lo deja verde/rojo y suena `SystemSounds` (Asterisk/Hand). No usa toasts de
  Windows ni `NotifyIcon` para no añadir dependencias (WinForms/WinRT). Config: `Notificaciones:AlTerminar` y `:Sonido`.
- No verificado visualmente (no hay tests de interfaz): comprobar con la ventana minimizada y en segundo plano.

**Copia diferencial y selector de carpeta de destino (v2.3.3)**
- `FileDeployer(soloCambios)` ya no reescribe un archivo cuyo destino es idéntico: distinto tamaño → copia; mismo tamaño → se
  comparan los bytes (flujo en bloques, `FileShare.ReadWrite`). **La fecha de modificación no se usa de atajo**: una prueba
  existente lo demostró (dos versiones del mismo tamaño escritas casi a la vez tienen la misma fecha y se habría saltado un
  cambio real). El borrado de lo que sobra y las exclusiones no cambian; el resultado en disco es idéntico al de la copia completa.
- `IFileDeployer.Copiar` informa por archivo con `ResultadoArchivo` (`Copiado`/`Protegido`/`SinCambios`) en lugar de un `bool`;
  el orquestador resume «N copiado(s), M sin cambios, K protegido(s)» y no anota línea por archivo sin cambios.
  La restauración de respaldos usa el mismo `FileDeployer`, así que también es diferencial.
- Config `Despliegue:CopiaDiferencial` (true). Beneficio esperado: menos escritura en recursos de red y no tocar archivos en uso
  por IIS que no cambiaron; no medido en un ambiente real.
- Pestaña Configuración › Ambientes: botón **Examinar...** por fila para elegir la carpeta de destino (`OpenFolderDialog`).
  El selector de carpeta del despliegue desde carpeta local ya existía desde v2.2.0. Sin verificar visualmente.

**Avisos por correo y Teams (v2.3.4)**
- `INotificadorDespliegue` (Domain). Canales: `NotificadorCorreo` (`System.Net.Mail.SmtpClient`, UTF-8, sin dependencias nuevas) y
  `NotificadorTeams` (POST de una tarjeta adaptable al webhook). `NotificadorCompuesto` aplica la `PoliticaDeNotificacion`
  (`Notificaciones:Cuando`/`Ambientes`) y aísla cada canal; `NotificadorEnSegundoPlano` entrega sin hacer esperar al despliegue
  (ni retener el bloqueo del ambiente) y `Bootstrapper.EsperarAvisos` da 10 s al cerrar.
- El orquestador y `RespaldoService` avisan justo tras registrar el historial; un fallo del aviso solo se registra, nunca
  cambia el resultado. Un ambiente ocupado (rechazo sin historial) no avisa.
- `FormatoDeNotificacion` (Domain) arma el texto; solo la primera línea del error, acotada a 600 caracteres y con contraseñas
  enmascaradas (`://u:clave@`, `Password=`). La URL del webhook se oculta también de los mensajes de error de red.
- Configuración › General › Avisos: estado de cada canal y **Enviar mensaje de prueba**.
- **Límites**: la contraseña SMTP queda en texto plano en `appsettings.local.json` (hay modo sin contraseña con credenciales de
  Windows); no hay reintentos si el servidor falla; no hay avisos por despliegue «iniciado» ni por ambiente ocupado; Teams se
  probó contra un manejador HTTP falso, **no contra un webhook real**; el correo contra un servidor SMTP falso real pero **sin
  TLS ni autenticación reales**.

**Estado actual por sistema y aviso de ambiente crítico (v2.3.5)**
- `CalculadorEstadoActual` / `HistorialQueryService.EstadoActual`: por sistema de un ambiente, el último despliegue o reversión
  exitoso y si hubo un intento fallido posterior (historial de 180 días; sin tabla nueva). La pantalla de Despliegue lo muestra bajo cada
  sistema y lo refresca al elegir ambiente y al terminar un despliegue; la consulta va fuera del hilo de la interfaz y se
  descarta si cambió el ambiente. Si falla, se muestra «No se pudo consultar el historial» y no bloquea nada.
- Límite: refleja lo que **registró la aplicación**, no lo que hay realmente en la carpeta (un cambio manual en el destino no se ve).
- Ambiente crítico: `InfoBar` permanente, botón rojo con el nombre y `ConfirmarCriticoWindow` también para revertir respaldos
  (`ResumenDespliegue.Verbo`). Antes la reversión solo pedía Sí/No.
- Sin verificar visualmente (no hay tests de interfaz).

**Pruebas automáticas de la interfaz (v2.3.6)**
- `tests/GocDeployManager.UI.Tests`: un hilo STA con la `App` real (temas y estilos de WPF UI) y el `Bootstrapper` completo sobre una
  base LocalDB con el esquema del DBA, carpetas temporales y datos de ejemplo (`EntornoUi`). Las pantallas se muestran en
  ventanas fuera de pantalla (`Left=-30000`), por lo que **no abren nada visible**, pero requieren una sesión de escritorio.
- Para poder hacerlo: `Bootstrapper(IConfiguration, rutaBase)` (el constructor sin argumentos delega en él) y
  `CarpetaDePreferencias` (variable de entorno `GOCDEPLOY_PREFERENCIAS`), de modo que las pruebas nunca leen ni escriben el
  `%AppData%` real del usuario (comprobado).
- **Humo**: Despliegue, Historial, Configuración (las seis pestañas), Confirmar crítico, Respaldos, Login y el `ShellWindow` con
  navegación entre pantallas; fallan si la XAML no carga o si hay un **error de enlace de datos** (`EscuchaDeBindings` sobre
  `PresentationTraceSources`). Excepción documentada: el aviso transitorio del `ViewportHeight` de las páginas; el alto resultante
  se verifica en el shell real. Dejan capturas PNG en `artifacts\ui-screenshots`.
- **Comportamiento** (sobre git, MSBuild y LocalDB reales): aviso y botón de ambiente crítico; Producción sin confirmación, sin
  ventana de confirmación (falla cerrado) y con confirmación; la ventana de confirmación (nombre del ambiente sin tildes ni
  mayúsculas, verbo «Revertir»); estado actual por sistema y fallo posterior; despliegue completo desde la pantalla (estados por
  sistema, progreso, resultado, aviso al terminar, archivos en destino); compilación fallida del segundo sistema; no iniciar dos
  veces; validaciones; búsqueda y filtros del registro (con las líneas realmente visibles en el `ListBox`); filtro del Historial.
- Validación de que sirven: se anuló a propósito el aviso de ambiente crítico y la confirmación y 5 pruebas fallaron; se revirtió.
- **Límites**: no simulan clics de ratón ni teclado reales (se maneja el `ViewModel`, los controles por nombre y los eventos);
  no verifican el parpadeo de la barra de tareas ni el sonido (se comprueba que se invoca el aviso), ni los temas claro/oscuro
  (las capturas son del tema oscuro), ni el correo/Teams; no se ha ejecutado en GitHub Actions.

**Más temas (v2.3.7)**
- Además de Sistema, Claro y Oscuro (sin cambios; sus ids guardados en `preferencias.json` siguen valiendo), hay 5 temas oscuros
  (Océano, Bosque, Atardecer, Medianoche, Alto contraste) y 3 claros (Menta, Arena, Lavanda). Se eligen con el botón de tema de la
  barra de título, que ahora abre un menú agrupado con una muestra de color.
- `Tema/CatalogoDeTemas.cs` define cada tema (base clara u oscura, color de fondo y de acento); para agregar uno basta una línea.
  `Tema/PaletaDeFondos.cs` deriva de un solo color de fondo los pinceles de WPF UI (paneles, menús, cajas); las tarjetas y controles
  son translúcidos y se tiñen solos. Un tema propio desactiva Mica (que dejaría ver el fondo de pantalla); Claro/Oscuro/Sistema lo mantienen.
- Un id de tema desconocido en las preferencias vuelve a «Sistema». Las ventanas de confirmación y respaldos ahora también siguen el tema.
- 4 pruebas nuevas (`TemasTests`): catálogo, colores aplicados y sin residuos al volver a Claro/Oscuro, persistencia, y todas las
  pantallas con cada tema sin errores de enlace (capturas `tema-*.png`).
- No verificado: contraste fino de cada pantalla/diálogo con cada tema (solo se revisaron capturas de Despliegue de Océano, Arena y Alto contraste).

**Actualización automática (v2.4.0)**
- `Infrastructure/Actualizacion/ActualizadorDeAplicacion`: busca `actualizacion.json` en una carpeta o URL, compara versiones como números
  (2.10.0 > 2.9.0), descarga con progreso, exige y comprueba la huella SHA-256, extrae en una carpeta nueva y valida el paquete
  (install.ps1, exe, y que `version.txt` coincida con lo anunciado). Rechaza archivos con ruta o que no sean `.zip`.
- UI: barra «Hay una versión nueva» en la ventana principal (búsqueda en segundo plano al abrir, `Actualizacion:BuscarAlIniciar`),
  botón *Actualizar ahora* (bloqueado con un despliegue en curso, antes y después de descargar) y tarjeta en Configuración › General.
  La app lanza `install.ps1` del paquete nuevo con `-Destino` = su carpeta, `-SinAccesos -Reiniciar` y se cierra; el instalador la
  reabre. Los restos en `%TEMP%\GocDeployManager-actualizacion` se borran en el siguiente inicio.
- `publish.ps1`: genera `artifacts\actualizacion.json` y, con `-Publicar <carpeta>`, copia ZIP y manifiesto (éste al final). `-Notas`.
- Verificado de verdad: el actualizador contra el paquete real de 2.4.0; y `install.ps1` instalando 2.3.7 en una carpeta con espacios,
  actualizándola a 2.4.0 con los argumentos exactos que usa la app (versión cambiada, `appsettings.local.json` conservado, app reabierta,
  y cierre de la versión abierta). 19 pruebas del actualizador (carpeta y HTTP simulado) y 8 de interfaz.
- **No verificado**: el clic real en «Actualizar ahora» de punta a punta (la prueba no lo ejecuta porque cerraría el proceso de pruebas); el
  origen por HTTP contra un servidor real (solo simulado); ni el comportamiento con antivirus/permisos de la red de la empresa.
