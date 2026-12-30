# Manual de usuario

GocDeployManager despliega sistemas del GOC desde Bitbucket (o desde una carpeta del equipo) a un ambiente, en un solo paso, y deja registro de cada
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
   | **Carpeta local** | Una carpeta por sistema | Ninguna: ver [4.1](#41-desplegar-desde-una-carpeta-local) |

2. **Ambiente** — destino del despliegue (Desarrollo, Testing, Producción…).
3. **Sistemas** — marque los que desea desplegar. *Todos* y *Ninguno* marcan o desmarcan la lista completa.
4. Presione **Iniciar despliegue**. Si el ambiente es crítico (por defecto **Producción**), aparece una ventana de
   confirmación con el origen y las carpetas que se reemplazarán; para continuar hay que **escribir el nombre del
   ambiente** (no distingue mayúsculas ni tildes). *Cancelar* no hace nada.

Mientras corre:

- La **barra de progreso** avanza por etapas (validación, clonado, compilación y despliegue de cada sistema).
- Se muestra el **tiempo transcurrido**.
- Sobre la barra se ve la fase actual con un **destello naranja animado**; al terminar cambia a un ícono verde (éxito)
  o rojo (error).
- El panel inferior muestra la **salida en tiempo real**: encabezados de etapa de color, y líneas de git y MSBuild
  (verde = éxito, rojo = error, amarillo = advertencia, gris = detalle técnico).
- Puede cambiar a otra sección: el despliegue continúa y al volver verá el avance.

Al terminar aparece un aviso de **éxito** o de **error** (con la primera línea del error). El detalle completo queda en
el [Historial](#5-historial).

**Antes de iniciar**

- Junto a cada sistema se muestra **qué hay hoy** en el ambiente elegido, según el historial (últimos 180 días): el GOC del
  último despliegue exitoso, la fecha, quién lo hizo, o «Revertido» si el último cambio fue una reversión. Si hubo un intento
  **posterior fallido** se avisa en ámbar. Es informativo: si el historial no responde, igual puede desplegar.
- Si el ambiente es **crítico** (p. ej. Producción) aparece un aviso permanente encima del formulario y el botón cambia a
  rojo con el nombre del ambiente («Iniciar despliegue en PRODUCCIÓN»). Al iniciar se pide escribir el nombre del ambiente.
  Lo mismo aplica a **revertir** un respaldo desde Historial › Respaldos y reversión: en un ambiente crítico se pide escribir
  el nombre del ambiente en lugar del simple Sí/No.

**Seguir el despliegue**

- Bajo la barra de progreso hay un indicador por sistema: *Pendiente → Validando → Clonando → Compilando → Listo para
  copiar → Copiando → Desplegado*. Si algo falla, el sistema que falló se marca *Falló*, los ya copiados que se
  devolvieron *Revertido*, y los que no se tocaron *Sin cambios*. **Sin revertir: revisar** significa que el sistema quedó
  modificado y hay que restaurarlo a mano (ver Respaldos y reversión).
- Haga clic en un sistema para ver solo las líneas del registro que le corresponden; otro clic quita el filtro.
- Sobre el registro hay un cuadro de **búsqueda** (no distingue mayúsculas), las casillas *Solo errores y advertencias* y
  *Ocultar detalle* (la salida de git/MSBuild), el contador de líneas visibles, *Quitar filtros* y *Copiar* (copia al
  portapapeles lo que se ve). El filtro no borra nada: al quitarlo vuelve todo el registro.
- **Aviso al terminar.** Si deja de mirar la aplicación (otra ventana al frente o minimizada), al terminar el botón de la
  barra de tareas parpadea hasta que vuelva y queda en **verde** (éxito) o **rojo** (error), con un sonido distinto para cada
  caso. Si la ventana ya está al frente no hace nada. Se desactiva con `Notificaciones:AlTerminar` o solo el sonido con
  `Notificaciones:Sonido` (`false`).


**Importante**

- Una vez iniciado, el despliegue **no se puede cancelar**.
- El destino es un **espejo** del origen: se sobrescriben los archivos y **se borran** los del destino que no estén
  en el origen, salvo los protegidos por las reglas de exclusión (p. ej. `web.config`).
  Los archivos que ya están **idénticos** en el destino no se reescriben (copia diferencial): el despliegue es más rápido
  en carpetas de red y no toca lo que no cambió; el resultado final es el mismo. El registro lo informa como
  «N copiado(s), M sin cambios, K protegido(s)». Se desactiva con `Despliegue:CopiaDiferencial` = `false`.
- **Todo o nada.** Con varios sistemas, primero se clonan y compilan **todos** y se respalda el destino de **todos**; solo
  entonces se copia. Si falla la compilación o un respaldo, no se toca ningún ambiente. Si falla una **copia**, los
  sistemas ya copiados (y el que falló, que pudo quedar a medias) se **devuelven automáticamente a su estado anterior**
  con sus respaldos; el mensaje final dice qué se revirtió. Si alguna reversión no se puede hacer, indica cuál
  restaurar a mano desde [Respaldos y reversión](#51-respaldos-y-reversión). Un sistema que no tenía contenido previo
  (primer despliegue) no tiene respaldo: sus archivos nuevos se quedan en el destino.
- Desplegar una rama que no es de GOC (rama estándar u otra rama) **no pide confirmación adicional**, salvo en los
  ambientes críticos (p. ej. Producción), que siempre la piden.

### 4.1 Desplegar desde una carpeta local

Sirve para **probar cambios que todavía no ha subido al repositorio**: compila la carpeta que usted indique y la
despliega, sin descargar nada de Git y sin pedir credenciales de Bitbucket.

1. En **Tipo** elija **Carpeta local**.
2. Elija el **ambiente** y marque los **sistemas**.
3. Para cada sistema marcado, indique con *Examinar...* la **carpeta raíz de su repositorio** (la que contiene las
   carpetas de los proyectos configurados en los pasos de build). La aplicación la recuerda para la próxima vez.
4. Presione **Iniciar despliegue**.

Tenga en cuenta:

- Se compila **en esa misma carpeta** (`Clean,Build`), igual que si compilara usted. Se despliega lo que quede en la
  carpeta precompilada del sistema.
- Antes de empezar se revisan todas las carpetas; si alguna no existe o no contiene los proyectos, **no se despliega
  ningún sistema**. SIT y ProPag usan los mismos nombres de proyecto: verifique que cada carpeta sea la correcta.
- Aplican las mismas reglas de copia: espejo del origen y archivos protegidos.
- En el historial figura como **Carpeta local**, con las rutas usadas en *Observaciones*. Ese código puede no existir
  en el repositorio, así que úselo para pruebas.

## 5. Historial

![Historial](img/historial.png)

Lista los despliegues realizados. Filtre por **GOC o rama**, **ambiente**, **sistema**, **resultado** y rango de
**fechas** (Enter en el campo de texto o *Buscar*; *Limpiar* quita los filtros).

- Seleccione una fila para ver su **detalle** a la derecha: rama, ambiente, sistemas, usuario de la aplicación,
  usuario de Windows y equipo, tiempos, errores completos y observaciones.
- **Exportar a Excel** o **Exportar a PDF** exporta los resultados que está viendo (con el filtro aplicado).

### 5.1 Respaldos y reversión

Antes de reemplazar los archivos de un sistema, la aplicación guarda **un respaldo de lo que había** en el ambiente
(un ZIP por sistema). Si el respaldo no se puede crear, **el sistema no se despliega**. En el primer despliegue, cuando
el destino está vacío, no hay nada que respaldar.

Para volver atrás, pulse **Respaldos y reversión** (abajo en el Historial; si hay un despliegue seleccionado, se filtra
por su ambiente y sistema):

1. Elija el respaldo. La columna **Estado anterior a** indica el GOC o rama cuyo despliegue lo reemplazó: restaurar ese
   respaldo deja el sistema como estaba **antes** de ese despliegue.
2. Pulse **Restaurar este respaldo** y confirme. Antes de restaurar se respalda el estado actual, de modo que la
   reversión también se puede deshacer.
3. La reversión queda en el Historial con el GOC `REVERSIÓN` y el respaldo usado.

Notas: los archivos protegidos (`web.config`, ver reglas de exclusión) no se tocan al restaurar. Si un despliegue de
varios sistemas falló al copiar, la aplicación ya revierte sola lo copiado; use esta pantalla solo si el mensaje indica que
alguna reversión automática no se pudo hacer. Solo pueden restaurar los
roles Administrador y Operador. Se conservan los **5 respaldos más recientes** por ambiente y sistema (configurable).
Los respaldos se guardan en el equipo desde el que se desplegó (`Data\Respaldos`).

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
edite la tabla (el botón **Examinar...** de cada fila abre el selector de carpetas; también puede escribir una ruta de red) con *Agregar sistema* / *Quitar* y presione **Guardar ambiente**. *Eliminar* pide confirmación.

### 6.3 Sistemas

Para cada sistema (por código): **URL del repositorio** de Bitbucket, **carpeta precompilada** (relativa al repo,
de donde se copian los archivos) y los **pasos de build**: orden, carpeta del proyecto y parámetros de MSBuild.
El código se guarda en mayúsculas. *Eliminar* pide confirmación y advierte que los ambientes que lo referencian no
podrán desplegarlo.

### 6.4 Ramas

![Ramas](img/config-ramas.png)

Lista de **ramas estándar** que aparecen al desplegar con el tipo «Rama estándar». El orden de la lista es el orden en
que se muestran. Edite el nombre en la tabla, use *Agregar* / *Eliminar* y **Guardar**.

### 6.5 Exclusiones

Archivos que el despliegue **nunca sobrescribe ni borra si ya existen** en el ambiente; el caso típico es `web.config`, que
tiene la configuración propia de cada ambiente. Si el archivo no existe en el destino, sí se copia.

- Cada fila es un **patrón de nombre de archivo** (sin carpetas), con `*` (cualquier texto) y `?` (un carácter):
  `web.config`, `*.config`, `appsettings.*.json`. Aplica en cualquier subcarpeta y también al restaurar un respaldo.
- Use *Agregar* / *Eliminar* y **Guardar** (*Descartar cambios* recarga lo guardado). Rige desde el próximo despliegue.
- No se aceptan patrones que coincidan con todo (`*`, `*.*`, `?`): el despliegue dejaría de actualizar el ambiente.
- Si la lista deja de proteger `web.config`, la aplicación pide confirmación: cada despliegue lo sobrescribiría en todos los ambientes.
- Las reglas son **las mismas para todos los operadores** (se guardan en la base) y cada cambio queda en el log con el usuario.
  Antes eran un archivo `ExclusionRules.json` por equipo; ese archivo ya no se usa (solo sirvió para sembrar la lista la primera vez).

### 6.6 General

Muestra, solo lectura, las carpetas de trabajo, las rutas de MSBuild y Git y la conexión a la base (con la contraseña
oculta). Estos valores los configura TI en `appsettings.json` / `appsettings.local.json`; ver la
[guía de instalación](manual-instalacion.md).

La tarjeta **Avisos por correo o Teams** indica si cada canal está activo, a quién avisa y cuándo, y tiene el botón
**Enviar mensaje de prueba** (sale por todos los canales activos, aunque la política diga «solo fallos»). Si un aviso no
llega, el despliegue no se ve afectado; el motivo queda en el log.

## 7. Tema claro y oscuro

![Tema claro](img/historial-claro.png)

El botón de la barra superior alterna entre **Sistema** (sigue el tema de Windows), **Claro** y **Oscuro**. El ícono
indica el modo actual y el cuadro emergente, cuál sigue. La elección se recuerda para su usuario de Windows.

## 8. Preguntas frecuentes

**«Tu usuario no tiene credenciales de Bitbucket configuradas».** Pida a un administrador que las cargue en
*Configuración › Usuarios*.

**La lista «Rama estándar» está vacía.** Un administrador debe cargarlas en *Configuración › Ramas*.

**¿Qué es «Verificación previa» y por qué falló?** Antes de clonar o compilar, la aplicación comprueba que git y MSBuild
existen, que cada carpeta de destino es accesible y se puede escribir en ella (crea y borra un archivo temporal
`.goc-prueba-….tmp`) y que hay espacio libre (500 MB por defecto). Todos los problemas se muestran juntos y no se toca
ningún ambiente. Corrija lo indicado (permisos, conexión con el servidor, espacio, rutas de `appsettings.local.json`) y
reintente.

**¿Qué significa «El ambiente X está siendo desplegado por …»?** Solo una persona a la vez puede desplegar (o revertir) en
un ambiente. Espere a que termine e inténtelo de nuevo. Si esa persona cerró la aplicación a la fuerza o apagó el equipo,
el ambiente se libera solo a los 2 minutos. Esta negativa no queda en el Historial porque no hubo despliegue.

**¿Por qué un despliegue terminó con «superó el tiempo máximo»?** git y MSBuild tienen un límite (10 y 30 minutos por
defecto, ver *Tiempos* en el manual de instalación). Al agotarse se cancelan, el despliegue falla y queda en el Historial;
no se toca el ambiente si ocurrió antes de copiar. Revise la red o las credenciales y reintente.

**¿Dónde veo por qué falló un despliegue?** En el panel de salida al terminar y, completo, en el *Historial*
(detalle › Errores).

**No veo «Configuración».** Es solo para el rol Administrador.

**Un sistema no aparece al elegir el ambiente.** El ambiente no lo incluye: un administrador debe agregarlo en
*Configuración › Ambientes*.
