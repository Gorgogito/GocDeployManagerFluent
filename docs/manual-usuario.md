# Manual de usuario

GocDeployManager despliega sistemas del GOC desde Bitbucket a un ambiente, en un solo paso, y deja registro de cada
despliegue. Reemplaza los `.bat` manuales de compilación y despliegue.

## 1. Roles

| Rol | Puede |
|---|---|
| **Administrador** | Desplegar, consultar el historial y administrar (usuarios, ambientes, sistemas, ramas) |
| **Operador** | Desplegar y consultar el historial |
| **Consulta** | Solo consultar el historial |

Las capturas muestran datos de ejemplo.

## 2. Iniciar sesión

![Login](img/login.png)

Escriba su usuario y contraseña y presione **Enter** o *Ingresar*. En la primera ejecución, con la base vacía, se
pide crear el usuario administrador.

Para desplegar, su usuario debe tener cargadas sus **credenciales de Bitbucket** (las configura un administrador, ver
[6.1](#61-usuarios)).

## 3. Pantalla principal

A la izquierda está el menú: **Despliegue**, **Historial** y, al final, **Configuración** (solo administradores).
En la barra superior, el botón de la derecha cambia el [tema](#7-tema-claro-y-oscuro).

## 4. Desplegar

![Despliegue](img/despliegue.png)

1. **Tipo** — qué se va a desplegar:

   | Tipo | Referencia | Rama usada |
   |---|---|---|
   | **GOC** | Número de GOC, p. ej. `GOC-12345` | `feature/GOC-12345` |
   | **Rama estándar** | Una rama de la lista configurada (p. ej. `master`, `develop`) | La elegida |
   | **Otra rama** | Nombre libre, p. ej. `feature/mi-rama` | La escrita (se valida con las reglas de nombres de git) |

2. **Ambiente** — destino del despliegue (Desarrollo, Testing, Producción…).
3. **Sistemas** — marque los que desea desplegar. *Todos* y *Ninguno* marcan o desmarcan la lista completa.
4. Presione **Iniciar despliegue**.

Mientras corre:

- La **barra de progreso** avanza por etapas (validación, clonado, compilación y despliegue de cada sistema).
- Se muestra el **tiempo transcurrido**.
- El panel inferior muestra la **salida en tiempo real**: encabezados de etapa de color, y líneas de git y MSBuild
  (verde = éxito, rojo = error, amarillo = advertencia, gris = detalle técnico).
- Puede cambiar a otra sección: el despliegue continúa y al volver verá el avance.

Al terminar aparece un aviso de **éxito** o de **error** (con la primera línea del error). El detalle completo queda en
el [Historial](#5-historial).

**Importante**

- Una vez iniciado, el despliegue **no se puede cancelar**.
- El destino es un **espejo** del origen: se sobrescriben los archivos y **se borran** los del destino que no estén
  en el origen, salvo los protegidos por las reglas de exclusión (p. ej. `web.config`).
- Ante el **primer error se detiene todo**; los sistemas ya desplegados antes del fallo no se revierten.
- Desplegar una rama que no es de GOC (rama estándar u otra rama) **no pide confirmación adicional**.

## 5. Historial

![Historial](img/historial.png)

Lista los despliegues realizados. Filtre por **GOC o rama**, **ambiente**, **sistema**, **resultado** y rango de
**fechas** (Enter en el campo de texto o *Buscar*; *Limpiar* quita los filtros).

- Seleccione una fila para ver su **detalle** a la derecha: rama, ambiente, sistemas, usuario de la aplicación,
  usuario de Windows y equipo, tiempos, errores completos y observaciones.
- **Exportar a Excel** o **Exportar a PDF** exporta los resultados que está viendo (con el filtro aplicado).

Todos los roles pueden consultar el historial.

## 6. Configuración (administradores)

### 6.1 Usuarios

![Usuarios](img/config-usuarios.png)

- **Nuevo usuario**: usuario, nombre, rol y contraseña inicial.
- Con un usuario seleccionado: cambiar **rol**, **activar/desactivar**, **resetear contraseña** y cargar sus
  **credenciales de Bitbucket** (usuario y contraseña de aplicación). La contraseña de Bitbucket se guarda cifrada
  con la protección de Windows (DPAPI).

### 6.2 Ambientes

![Ambientes](img/config-ambientes.png)

Cada ambiente define qué sistemas admite y la **ruta de destino** de cada uno. Seleccione un ambiente (o *Nuevo*),
edite la tabla con *Agregar sistema* / *Quitar* y presione **Guardar ambiente**. *Eliminar* pide confirmación.

### 6.3 Sistemas

Para cada sistema (por código): **URL del repositorio** de Bitbucket, **carpeta precompilada** (relativa al repo,
de donde se copian los archivos) y los **pasos de build**: orden, carpeta del proyecto y parámetros de MSBuild.
El código se guarda en mayúsculas. *Eliminar* pide confirmación y advierte que los ambientes que lo referencian no
podrán desplegarlo.

### 6.4 Ramas

![Ramas](img/config-ramas.png)

Lista de **ramas estándar** que aparecen al desplegar con el tipo «Rama estándar». El orden de la lista es el orden en
que se muestran. Edite el nombre en la tabla, use *Agregar* / *Eliminar* y **Guardar**.

### 6.5 General

Muestra, solo lectura, las carpetas de trabajo, las rutas de MSBuild y Git y la conexión a la base (con la contraseña
oculta). Estos valores los configura TI en `appsettings.json` / `appsettings.local.json`; ver la
[guía de instalación](manual-instalacion.md).

## 7. Tema claro y oscuro

![Tema claro](img/historial-claro.png)

El botón de la barra superior alterna entre **Sistema** (sigue el tema de Windows), **Claro** y **Oscuro**. El ícono
indica el modo actual y el cuadro emergente, cuál sigue. La elección se recuerda para su usuario de Windows.

## 8. Preguntas frecuentes

**«Tu usuario no tiene credenciales de Bitbucket configuradas».** Pida a un administrador que las cargue en
*Configuración › Usuarios*.

**La lista «Rama estándar» está vacía.** Un administrador debe cargarlas en *Configuración › Ramas*.

**¿Dónde veo por qué falló un despliegue?** En el panel de salida al terminar y, completo, en el *Historial*
(detalle › Errores).

**No veo «Configuración».** Es solo para el rol Administrador.

**Un sistema no aparece al elegir el ambiente.** El ambiente no lo incluye: un administrador debe agregarlo en
*Configuración › Ambientes*.
