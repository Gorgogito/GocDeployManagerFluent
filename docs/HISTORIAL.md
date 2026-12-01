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
| `Infrastructure` | `GitClient`, `MsBuildRunner`, `FileDeployer`, repos `SqlServer*`, `JsonExclusionRulesRepository` |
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

## 8. Pendientes y deuda conocida

**Sin validar todavía**
- **Despliegue real de punta a punta** (Bitbucket + git + MSBuild + copia): solo se probó el flujo de pantalla y la
  validación; los servicios de infraestructura tienen tests propios, pero falta una corrida real con un repo.
- **Escritura desde Configuración** (guardar/eliminar ambientes, sistemas, ramas, usuarios): se verificó que las
  pantallas cargan y se ven bien; las operaciones se apoyan en servicios con tests, pero no se ejercitaron desde la UI.
- **Botones de exportación** del Historial: el exportador se probó aparte (Excel y PDF generan archivo); no se usó el
  cuadro de guardado.
- **Log de Despliegue en tema claro** (necesita un despliegue real con líneas de salida) y **seguimiento en vivo del
  tema de Windows** en modo Sistema.

**Decisiones o mejoras abiertas**
- **Licencia/alternativa para PDF** (ver sección 4).
- **Reglas de exclusión**: `ExclusionRules.json` sigue siendo un archivo local sin pantalla de edición (igual que en el original).
- **Firma de código** del ejecutable y mecanismo de **actualización automática** (hoy: reinstalar el ZIP nuevo).
- **Tests de interfaz**: no hay; la verificación visual fue manual.
- Heredados del original (siguen vigentes): `GitClient`/`MsBuildRunner` usan `WaitForExit()` sin timeout; el primer
  error aborta todo y no se revierte lo ya desplegado; `FileDeployer` borra en el destino lo que no está en el origen
  sin respaldo previo; los mensajes de error en pantalla muestran solo la primera línea (el detalle queda en el historial).
- **Seguridad del repo original**: su `App.config` versionado contiene la contraseña `sa` en texto plano y sigue en el
  historial de git. Conviene **rotarla**; este proyecto nuevo no la usa.
