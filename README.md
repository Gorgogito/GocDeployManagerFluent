# GocDeployManager (versión Fluent, .NET 10)

Aplicación de escritorio Windows que despliega sistemas del GOC en un ambiente (Desarrollo, Testing, Producción)
a partir de una rama de Bitbucket. Por cada sistema seleccionado:

`Validación → git clone/fetch → MSBuild (Clean,Build) → copia de archivos al destino`

y registra siempre el resultado en un historial en SQL Server.

Esta es la **reescritura visual** de la aplicación original (WPF sobre .NET Framework 4.8 con Material Design). La
lógica de negocio es la misma; cambia la plataforma (.NET 10) y la interfaz (WPF UI, estilo Fluent de Windows 11).

![Despliegue](docs/img/despliegue.png)

## Documentación

| Documento | Para quién |
|---|---|
| [docs/manual-usuario.md](docs/manual-usuario.md) | Operadores y administradores de la aplicación |
| [docs/manual-instalacion.md](docs/manual-instalacion.md) | TI: requisitos, instalación, configuración, actualización |
| [docs/HISTORIAL.md](docs/HISTORIAL.md) | Desarrollo: arquitectura, decisiones, estado y pendientes |
| [installer/LEEME.txt](installer/LEEME.txt) | Va dentro del ZIP de distribución |

## Compilar y probar

Requiere el **SDK de .NET 10** (`global.json` lo fija; no usa SDKs de vista previa).

```powershell
dotnet build GocDeployManager.slnx
dotnet test  GocDeployManager.slnx
```

Los tests de `Infrastructure` usan **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`) y git/MSBuild reales; en un equipo
sin LocalDB esos tests no pasan. No hay tests de interfaz.

## Ejecutar en desarrollo

1. Cree una base (por ejemplo en LocalDB) y ejecute [sql/schema-sql-server.sql](sql/schema-sql-server.sql).
2. Cree `src/GocDeployManager.UI/appsettings.local.json` (no se versiona) con su conexión:

```json
{
  "CadenaConexionSqlServer": "Server=(localdb)\\MSSQLLocalDB;Database=GocDeployDev;Integrated Security=true;TrustServerCertificate=true;"
}
```

3. `dotnet run --project src/GocDeployManager.UI`. En el primer arranque con la base vacía, el login pide crear el
   usuario administrador.

## Generar el paquete de distribución

```powershell
.\installer\publish.ps1
```

Produce `artifacts\GocDeployManager-<versión>.zip` (autocontenido, incluye el runtime de .NET). Ver
[docs/manual-instalacion.md](docs/manual-instalacion.md). La versión se define en
`src/GocDeployManager.UI/GocDeployManager.UI.csproj` (`<Version>`).

## Estructura

```
src/
  GocDeployManager.Common/          Guard, Result / Result<T>
  GocDeployManager.Domain/          Entidades e interfaces
  GocDeployManager.Application/     Casos de uso (DeploymentOrchestrator, servicios de gestión)
  GocDeployManager.Infrastructure/  Git, MSBuild, copia de archivos, repositorios SQL Server
  GocDeployManager.Services/        Logging (NLog), contraseñas (PBKDF2), credenciales (DPAPI)
  GocDeployManager.UI/              WPF UI (Fluent): Login, Shell, Despliegue, Historial, Configuración, Tema
tests/                              Domain.Tests, Application.Tests, Infrastructure.Tests
sql/                                Esquema de la base (lo ejecuta un DBA)
installer/                          Scripts de publicación e instalación
docs/                               Manuales e historial técnico
```

El código, los nombres y los mensajes están en **español**; se mantiene ese estilo.
