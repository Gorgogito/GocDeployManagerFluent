-- GocDeployManager — esquema de base de datos para SQL Server.
-- Ejecutar una sola vez contra la base destino antes de usar la aplicación
-- (Desarrollo/Testing/Producción tienen bases independientes). El script es
-- idempotente: puede volver a ejecutarse sin error si las tablas ya existen.
--
-- La aplicación NUNCA crea ni modifica estas tablas — solo lee/escribe datos.
-- Si el login que usa la app no tiene permisos de CREATE TABLE, este script
-- debe ejecutarlo alguien con permisos (DBA / administrador del servidor).

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AppUser')
BEGIN
    CREATE TABLE AppUser (
        NombreUsuario                  NVARCHAR(100)   NOT NULL PRIMARY KEY,
        NombreVisible                  NVARCHAR(200)   NOT NULL,
        Rol                             NVARCHAR(50)    NOT NULL,
        Activo                          BIT             NOT NULL,
        HashContrasena                  NVARCHAR(200)   NOT NULL,
        SalContrasena                   NVARCHAR(200)   NOT NULL,
        UsuarioBitbucket                NVARCHAR(200)   NULL,
        ContrasenaBitbucketProtegida    NVARCHAR(MAX)   NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DeployHistory')
BEGIN
    CREATE TABLE DeployHistory (
        Id                              INT             IDENTITY(1,1) PRIMARY KEY,
        FechaHora                       DATETIME2       NOT NULL,
        UsuarioAplicacion               NVARCHAR(100)   NOT NULL,
        UsuarioWindows                  NVARCHAR(100)   NOT NULL,
        Equipo                          NVARCHAR(100)   NOT NULL,
        Goc                             NVARCHAR(50)    NOT NULL,
        Rama                            NVARCHAR(200)   NOT NULL,
        Ambiente                        NVARCHAR(100)   NOT NULL,
        Sistemas                        NVARCHAR(500)   NOT NULL,
        TiempoCompilacionSegundos       FLOAT           NOT NULL,
        TiempoDespliegueSegundos        FLOAT           NOT NULL,
        Resultado                       NVARCHAR(50)    NOT NULL,
        Errores                         NVARCHAR(MAX)   NULL,
        Observaciones                   NVARCHAR(MAX)   NULL
    );
END
GO

-- Ambientes y Sistemas (2026-07-31) — antes vivían en Ambientes.json/
-- Sistemas.json bajo Data\Config, un archivo por laptop. Al ser datos que
-- deben ser iguales para todos los usuarios (no una preferencia personal),
-- pasan a la base compartida igual que el resto. Los datos que ya existan
-- en esos JSON se migran una única vez con
-- "GocDeployManager.UI.exe --migrar-configuracion" (ver manual del usuario).
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Ambiente')
BEGIN
    CREATE TABLE Ambiente (
        Nombre                      NVARCHAR(100)   NOT NULL PRIMARY KEY
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AmbienteSistema')
BEGIN
    CREATE TABLE AmbienteSistema (
        Id              INT             IDENTITY(1,1) PRIMARY KEY,
        AmbienteNombre  NVARCHAR(100)   NOT NULL,
        SistemaCodigo   NVARCHAR(50)    NOT NULL,
        SistemaNombre   NVARCHAR(100)   NOT NULL,
        RutaDestino     NVARCHAR(500)   NOT NULL,
        CONSTRAINT FK_AmbienteSistema_Ambiente
            FOREIGN KEY (AmbienteNombre) REFERENCES Ambiente (Nombre) ON DELETE CASCADE,
        CONSTRAINT UQ_AmbienteSistema_AmbienteYSistema UNIQUE (AmbienteNombre, SistemaCodigo)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ConfiguracionSistema')
BEGIN
    CREATE TABLE ConfiguracionSistema (
        Codigo              NVARCHAR(50)    NOT NULL PRIMARY KEY,
        Nombre              NVARCHAR(100)   NOT NULL,
        RepositorioUrl      NVARCHAR(500)   NOT NULL,
        CarpetaPrecompilada NVARCHAR(500)   NOT NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'PasoDeBuild')
BEGIN
    CREATE TABLE PasoDeBuild (
        Id                  INT             IDENTITY(1,1) PRIMARY KEY,
        SistemaCodigo       NVARCHAR(50)    NOT NULL,
        Orden               INT             NOT NULL,
        CarpetaProyecto     NVARCHAR(200)   NOT NULL,
        ParametrosMsBuild   NVARCHAR(500)   NULL,
        CONSTRAINT FK_PasoDeBuild_ConfiguracionSistema
            FOREIGN KEY (SistemaCodigo) REFERENCES ConfiguracionSistema (Codigo) ON DELETE CASCADE,
        CONSTRAINT UQ_PasoDeBuild_SistemaYOrden UNIQUE (SistemaCodigo, Orden)
    );
END
GO

-- Ramas estándar (master, develop...) que se ofrecen en la pantalla principal.
-- Opcional: si no existe, la aplicación la crea sola al usar la pestaña
-- "Ramas" (requiere permiso de CREATE TABLE); aquí se deja para quien prefiera
-- que la cree el DBA.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'RamaConfigurada')
BEGIN
    CREATE TABLE RamaConfigurada (
        Orden   INT             NOT NULL PRIMARY KEY,
        Nombre  NVARCHAR(200)   NOT NULL UNIQUE
    );
    INSERT INTO RamaConfigurada (Orden, Nombre) VALUES (1, 'master'), (2, 'develop');
END
GO

-- Despliegues en curso (bloqueo por ambiente): evita que dos operadores desplieguen o reviertan a la vez en el mismo
-- ambiente. Un registro por ambiente mientras dura el despliegue; el dueño renueva LatidoUtc cada 30 s y, si deja de
-- hacerlo 2 minutos (equipo apagado, aplicación cerrada a la fuerza), otro operador puede tomar el ambiente.
-- Opcional: si no existe, la aplicación la crea sola (requiere CREATE TABLE); aquí se deja para quien prefiera
-- que la cree el DBA. Sin la tabla ni permisos, la aplicación avisa y despliega sin exclusión entre operadores.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DespliegueEnCurso')
BEGIN
    CREATE TABLE DespliegueEnCurso (
        Ambiente            NVARCHAR(100)       NOT NULL PRIMARY KEY,
        Token               UNIQUEIDENTIFIER    NOT NULL,
        UsuarioAplicacion   NVARCHAR(100)       NOT NULL,
        Equipo              NVARCHAR(100)       NOT NULL,
        InicioUtc           DATETIME2           NOT NULL,
        LatidoUtc           DATETIME2           NOT NULL
    );
END
GO
GO

-- Reglas de exclusión (archivos que el despliegue nunca sobrescribe si ya existen en el destino, p. ej. web.config).
-- Antes eran un ExclusionRules.json por equipo; ahora son iguales para todos los operadores y se editan en
-- Configuración › Exclusiones. Opcional: si no existe, la aplicación la crea sola (requiere CREATE TABLE) y la siembra
-- una única vez con el ExclusionRules.json del equipo que la crea (o con web.config si no hay archivo).
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ReglaExclusion')
BEGIN
    CREATE TABLE ReglaExclusion (
        Orden   INT             NOT NULL PRIMARY KEY,
        Patron  NVARCHAR(200)   NOT NULL UNIQUE
    );
    INSERT INTO ReglaExclusion (Orden, Patron) VALUES (1, 'web.config');
END
GO
