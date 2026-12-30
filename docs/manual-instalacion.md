# Guía de instalación (TI)

## Requisitos del equipo del usuario

| Requisito | Detalle |
|---|---|
| Sistema operativo | Windows 10 / 11, 64 bits |
| .NET | **No hace falta instalarlo**: el paquete incluye el runtime |
| Git | `git.exe` en el `PATH` |
| MSBuild | `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe` (MSBuild de .NET Framework 4, instalación estándar de Visual Studio). Configurable (`RutaMsBuildExe`) |
| Red | Acceso al SQL Server de la aplicación, a Bitbucket y a las rutas de destino de los despliegues |
| Permisos | **No requiere administrador** para instalar. Los despliegues se ejecutan con la sesión del propio usuario, que debe tener escritura en las carpetas destino |

> El modelo es una instalación por usuario: cada operador despliega con **sus** permisos de Windows. No hay una cuenta
> de servicio compartida.

## Base de datos (una sola vez, la ejecuta un DBA)

1. Cree la base (por ejemplo `GocDeployManager`).
2. Ejecute [`sql/schema-sql-server.sql`](../sql/schema-sql-server.sql). Es idempotente: puede ejecutarse varias veces.
3. Otorgue a los usuarios de la aplicación permisos de lectura/escritura sobre las tablas. **La aplicación nunca
   crea ni modifica tablas**, salvo `RamaConfigurada`, que se crea sola (con `master` y `develop`) la primera vez si el
   login tiene permiso; si no lo tiene, el error pedirá ejecutar el script.

Se recomienda **autenticación integrada de Windows** (`Integrated Security=true`) para no guardar contraseñas.

## Instalar

1. Descomprima **todo** `GocDeployManager-<versión>.zip` en una carpeta cualquiera.
2. Ejecute `Instalar.cmd` (doble clic) o, para dejar la conexión configurada:

```bat
Instalar.cmd -CadenaConexion "Server=SERVIDOR\INSTANCIA;Database=GocDeployManager;Integrated Security=true;TrustServerCertificate=true;"
```

Opciones de `install.ps1` (se pasan a través de `Instalar.cmd`):

| Parámetro | Efecto |
|---|---|
| `-CadenaConexion "<cadena>"` | Escribe la conexión en `appsettings.local.json` |
| `-Destino "<carpeta>"` | Instala en otra carpeta (por defecto `%LOCALAPPDATA%\Programs\GocDeployManager`) |
| `-AccesoDirectoEscritorio` | Crea además un acceso directo en el escritorio |
| `-SinAccesos` | No crea accesos directos (despliegue automatizado) |

La instalación:

- copia la aplicación a `%LOCALAPPDATA%\Programs\GocDeployManager`;
- crea el acceso directo del menú Inicio;
- registra la desinstalación en *Aplicaciones instaladas* (solo para ese usuario, en `HKCU`).

### Instalación masiva (scripting)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 `
  -CadenaConexion "Server=SERVIDOR\INSTANCIA;Database=GocDeployManager;Integrated Security=true;TrustServerCertificate=true;" `
  -AccesoDirectoEscritorio
```

Debe ejecutarse en el contexto de cada usuario (instala en su perfil).

## Primer arranque

Con la base vacía, el login ofrece **crear el usuario administrador**. Después, en *Configuración*, el administrador carga
sistemas, ambientes, ramas y usuarios (ver el [manual de usuario](manual-usuario.md)).

## Configuración del equipo

Los archivos junto al ejecutable:

| Archivo | Uso |
|---|---|
| `appsettings.json` | Valores por defecto. **Se reemplaza al actualizar; no editar** |
| `appsettings.local.json` | Configuración de este equipo. **Se conserva al actualizar** |

Claves disponibles (todas opcionales en el archivo local, salvo la conexión):

```json
{
  "CadenaConexionSqlServer": "Server=SERVIDOR\\INSTANCIA;Database=GocDeployManager;Integrated Security=true;TrustServerCertificate=true;",
  "RutaMsBuildExe": "C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\MSBuild.exe",
  "RutaGitExe": "git.exe",
  "Rutas": {
    "Clonado": ".\\Data\\Clonado",
    "Temporales": ".\\Data\\Temp",
    "Logs": ".\\Data\\Logs",
    "Configuracion": ".\\Data\\Config",
    "Respaldos": ".\\Data\\Respaldos"
  },
  "AmbientesCriticos": [ "Producción" ],
  "Despliegue": { "RevertirSiFalla": true, "CopiaDiferencial": true },
  "Notificaciones": { "AlTerminar": true, "Sonido": true },
  "Validacion": { "EspacioMinimoMB": 500 },
  "Respaldos": {
    "Conservar": 5
  }
}
```

Las rutas relativas se resuelven desde la carpeta de instalación. Los cambios se aplican al reiniciar la aplicación.
La pestaña *Configuración › General* muestra los valores efectivos (con la contraseña de la conexión oculta).

`Despliegue:RevertirSiFalla` (`true`) activa la reversión automática cuando una copia falla en un despliegue de uno o
varios sistemas; con `false` el ambiente queda como esté y el mensaje indica qué respaldos restaurar a mano.


`Despliegue:CopiaDiferencial` (`true`): no reescribe en el destino los archivos idénticos (mismo tamaño y mismos bytes). Con `false` se copia todo siempre, como antes de la v2.3.3.
`Validacion:EspacioMinimoMB` (500) es el espacio libre mínimo exigido en cada carpeta de destino y en la de clonado antes
de desplegar; `0` desactiva la comprobación. Si no se puede determinar el espacio (p. ej. un recurso compartido sin
permiso de consulta) solo se muestra una advertencia.

`Tiempos:GitMinutos` (10) y `Tiempos:MsBuildMinutos` (30) son el tiempo máximo de cada comando git y de cada paso de
MSBuild; al superarlo se cancela el proceso (y sus hijos) y el despliegue falla. `0` desactiva el límite.

El bloqueo por ambiente usa la tabla `DespliegueEnCurso` de la base (una fila por ambiente en uso). La aplicación la crea
sola si el login puede (o la crea el script `sql/schema-sql-server.sql`). Si no existe y no se puede crear, la
aplicación **avisa en la salida y despliega sin exclusión entre operadores**.

`AmbientesCriticos` es la lista de ambientes que exigen confirmación escrita antes de desplegar (por defecto
`["Producción"]`; compara por nombre sin distinguir mayúsculas ni tildes). Para cambiarla, en `appsettings.local.json`
defina la lista **completa** (los arreglos de configuración se combinan por posición: una lista más corta que la
predeterminada deja las entradas sobrantes).

`Rutas:Respaldos` es dónde se guardan los respaldos previos a cada despliegue (puede apuntar a una carpeta compartida para
que todo el equipo vea los mismos) y `Respaldos:Conservar` cuántos se guardan por ambiente y sistema (5 por defecto).

### Avisos por correo o Teams (opcional)

Al terminar un despliegue (o una reversión) la aplicación puede avisar por correo, por un canal de Teams o por ambos.
Están **apagados por defecto**. Se configuran en `appsettings.local.json` de cada equipo (no en `appsettings.json`, porque
llevan secretos):

```json
"Notificaciones": {
  "Cuando": "SoloFallos",
  "Ambientes": [ "Producción" ],
  "Correo": {
    "Habilitado": true,
    "Servidor": "smtp.empresa.com", "Puerto": 25, "UsarSsl": false,
    "Usuario": "", "Contrasena": "",
    "De": "goc-deploy@empresa.com",
    "Para": [ "equipo-ti@empresa.com" ]
  },
  "Teams": { "Habilitado": true, "WebhookUrl": "https://....logic.azure.com/workflows/..." }
}
```

- `Cuando`: `Siempre` (por defecto) o `SoloFallos`. `Ambientes`: lista de ambientes que avisan (vacía = todos).
- **Correo**: si `Usuario` está vacío se usan las credenciales de Windows de quien ejecuta la aplicación (típico de un relay
  interno o Exchange integrado). Con usuario, la `Contrasena` queda **en texto plano** en ese archivo: prefiera un relay sin
  contraseña o una cuenta de servicio de solo envío, y no versione el archivo.
- **Teams**: cree en el canal un flujo de Power Automate «Cuando se recibe una solicitud de webhook de Teams» (o un conector
  entrante) y pegue su URL (`https`). Esa URL es un secreto: quien la tenga puede escribir en el canal.
- El mensaje lleva resultado, GOC/rama, ambiente, sistemas, usuario, equipo, duración, observaciones (respaldos) y, si
  falló, **solo la primera línea del error** sin contraseñas. El detalle completo queda en el Historial.
- El envío es en segundo plano y **nunca afecta al despliegue**: si el servidor de correo no responde, el despliegue termina
  igual y el motivo queda en el log (`Data\Logs`). Al cerrar la aplicación espera hasta 10 s a los avisos pendientes.
- Verifique la configuración en **Configuración › General › Avisos** con *Enviar mensaje de prueba*.
- Los cambios se aplican al reiniciar la aplicación.

La preferencia de tema del usuario se guarda en `%APPDATA%\GocDeployManager\preferencias.json`.

## Actualizar

### Manual

Descomprima el ZIP nuevo y ejecute `Instalar.cmd` otra vez. Si la aplicación está abierta, se cierra. Se conservan
`appsettings.local.json` y la carpeta `Data` (clonados, logs, respaldos).

### Automática (desde 2.4.0)

TI publica cada versión en una carpeta —normalmente un recurso compartido de red— o en una URL `http(s)`, y las
aplicaciones instaladas avisan solas.

1. Al generar el instalador, publique en el origen:
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\publish.ps1 -Notas "Qué cambió" -Publicar \\servidor\goc\actualizaciones
   ```
   Se copian el ZIP y `actualizacion.json` (versión, archivo, huella SHA-256, notas); el manifiesto va al final para que nadie vea una
   versión anunciada sin su paquete. Con una URL, suba esos dos archivos a la misma carpeta web.
2. En cada equipo, en `appsettings.local.json`:
   ```json
   { "Actualizacion": { "Origen": "\\\\servidor\\goc\\actualizaciones", "BuscarAlIniciar": true } }
   ```
   Sin `Origen` la función está apagada. Los usuarios necesitan solo lectura en el origen.
3. Al abrir la aplicación aparece una barra «Hay una versión nueva». **Actualizar ahora** descarga el paquete, comprueba su huella
   SHA-256, lo extrae, cierra la aplicación, instala sobre la misma carpeta (se conservan `appsettings.local.json` y `Data`) y la
   vuelve a abrir. *Configuración › General › Actualizaciones* muestra la versión y permite buscar a mano.

Garantías y límites:
- Nunca se actualiza sola: el usuario pulsa el botón. No se instala con un despliegue en curso.
- Si el origen no responde, la aplicación sigue normal (solo queda un aviso en el log).
- Si la huella no coincide, el paquete está incompleto o es de otra versión, no se instala nada y la versión actual queda intacta.
- La huella protege contra descargas dañadas, **no** contra un origen comprometido: quien pueda escribir en el origen puede
  publicar código que los equipos ejecutarán. Restrinja la escritura del origen a TI (el paquete no está firmado digitalmente).
- Una copia compilada en desarrollo (sin `uninstall.ps1` junto al `.exe`) avisa de la versión nueva, pero no se actualiza sola.

## Desinstalar

Desde *Aplicaciones instaladas* de Windows, o con `Desinstalar.cmd` en la carpeta de instalación. Por defecto se
conservan la configuración local y `Data`; para borrarlas también (y las preferencias del usuario):

```bat
Desinstalar.cmd -EliminarDatos
```

## Solución de problemas

| Síntoma | Causa probable |
|---|---|
| Al abrir: «No se pudo iniciar GocDeployManager… Failed to load configuration…» | `appsettings.local.json` con JSON inválido (por ejemplo, barras `\` sin duplicar dentro de una cadena: debe ser `\\`) |
| En el login: «No se pudo conectar con la base de datos» | Cadena de conexión incorrecta, servidor inaccesible o sin permisos; revise `appsettings.local.json` |
| Error de tabla inexistente | No se ejecutó `sql/schema-sql-server.sql` en esa base |
| «Tu usuario no tiene credenciales de Bitbucket configuradas» | Un administrador debe cargarlas en *Configuración › Usuarios* |
| Falla el clonado | `git.exe` no está en el `PATH`, o credenciales de Bitbucket inválidas |
| Falla la compilación | MSBuild de .NET Framework 4 no está en la ruta configurada |
| Falla la copia al destino | El usuario de Windows no tiene escritura en la ruta destino del ambiente |

Los logs están en `Data\Logs`, junto a la aplicación. El detalle completo de cada despliegue queda en el *Historial*.
