using System;
using System.Collections.Generic;
using System.Linq;
using GocDeployManager.Application.Deploy;
using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using GocDeployManager.Domain.Entities;
using Moq;
using NUnit.Framework;

namespace GocDeployManager.Application.Tests
{
    /// <summary>Despliegue de varios sistemas a la vez: todo o nada.</summary>
    [TestFixture]
    public class VariosSistemasTests
    {
        private readonly Sistema _sit = new Sistema("SIT", "SIT");
        private readonly Sistema _idi = new Sistema("IDI", "IDI");
        private Mock<IGitClient> _git;
        private Mock<IMsBuildRunner> _msbuild;
        private Mock<IFileDeployer> _deployer;
        private Mock<IRespaldoStore> _respaldos;
        private Mock<IDeployHistoryRepository> _historial;
        private Despliegue _registrado;
        private Ambiente _ambiente;
        private List<string> _orden;

        // Un despliegue copia desde ...\Salida; una restauración, desde una carpeta temporal "Reversion-...".
        private static bool EsDespliegue(string origen) => origen.Contains("Salida");

        [SetUp]
        public void SetUp()
        {
            _orden = new List<string>();
            _git = new Mock<IGitClient>();
            _msbuild = new Mock<IMsBuildRunner>();
            _deployer = new Mock<IFileDeployer>();
            _respaldos = new Mock<IRespaldoStore>();
            _historial = new Mock<IDeployHistoryRepository>();
            _historial.Setup(h => h.Registrar(It.IsAny<Despliegue>())).Callback<Despliegue>(d => _registrado = d);

            _git.Setup(g => g.ClonarORama(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action<string>>()))
                .Returns(Result.Ok());
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.IsAny<string>(), It.IsAny<Action<string>>())).Returns(Result.Ok("ok"));
            _deployer.Setup(d => d.Copiar(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Callback<string, string, IReadOnlyList<string>, Action<string, ResultadoArchivo>>((o, d, p, a) => _orden.Add((EsDespliegue(o) ? "copia " : "restaura ") + Codigo(d)))
                .Returns(Result.Ok());
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns<string, string, string, string, string>((amb, sis, ruta, refe, usu) =>
                {
                    _orden.Add("respalda " + sis);
                    return Result.Ok(new Respaldo("id-" + sis, DateTime.Now, amb, sis, ruta, refe, usu, 3, 1024, @"C:\r\" + sis + ".zip"));
                });
            _respaldos.Setup(r => r.ExtraerA(It.IsAny<Respaldo>(), It.IsAny<string>())).Returns(Result.Ok());

            _ambiente = new Ambiente("Produccion", new[]
            {
                new AmbienteSistema(_sit, @"\\srv\SIT"),
                new AmbienteSistema(_idi, @"\\srv\IDI"),
            });
        }

        private static string Codigo(string destino) => destino.EndsWith("SIT") ? "SIT" : "IDI";

        private DeploymentOrchestrator Orquestador(bool revertirSiFalla = true, INotificadorDespliegue notificador = null)
        {
            var sistemas = new Mock<ISistemaRepository>();
            foreach (var s in new[] { _sit, _idi })
                sistemas.Setup(r => r.ObtenerConfiguracion(s)).Returns(Result.Ok(new ConfiguracionSistema(s, "https://bitbucket.org/org/r.git", "Salida",
                    new SecuenciaDeBuild(s, new[] { new PasoDeBuild(1, "Proyecto") }))));
            var exclusiones = new Mock<IExclusionRulesRepository>();
            exclusiones.Setup(r => r.ObtenerPatrones()).Returns(new List<string> { "web.config" });

            return new DeploymentOrchestrator(_git.Object, _msbuild.Object, _deployer.Object, sistemas.Object, exclusiones.Object,
                _historial.Object, _respaldos.Object, Bloqueos.Libre().Object, Entornos.Correcto().Object, new Mock<IAppLogger>().Object,
                revertirSiFalla: revertirSiFalla, notificador: notificador);
        }

        private SolicitudDespliegue Solicitud() => new SolicitudDespliegue(
            ReferenciaDespliegue.DesdeGoc(Goc.Crear("GOC-00001").Value), _ambiente, new[] { _sit, _idi },
            "ana", "ana.win", "PC-01", "bb", "clave", @"C:\Clonado");

        private void FallaLaCopiaDe(string codigo) =>
            _deployer.Setup(d => d.Copiar(It.Is<string>(o => EsDespliegue(o)), It.Is<string>(d2 => Codigo(d2) == codigo), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string, ResultadoArchivo>>()))
                .Callback(() => _orden.Add("copia " + codigo))
                .Returns(Result.Fail("disco lleno"));

        [Test]
        public void Exito_SeRespaldanTodosAntesDeCopiarElPrimero_YSeAnotanLosDosRespaldos()
        {
            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsSuccess, Is.True);
            Assert.That(_orden, Is.EqualTo(new[] { "respalda SIT", "respalda IDI", "copia SIT", "copia IDI" }));
            Assert.That(_registrado.Observaciones, Does.Contain("SIT = id-SIT").And.Contain("IDI = id-IDI"));
        }

        [Test]
        public void SiLaCompilacionDelSegundoFalla_NoSeRespaldaNiSeCopiaNingunSistema()
        {
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.Is<string>(r => r.Contains("IDI")), It.IsAny<Action<string>>()))
                .Returns(Result.Fail<string>("error CS1002"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("IDI").And.Contain("Build"));
            Assert.That(_orden, Is.Empty, "ni respaldos ni copias: el primer sistema no se despliega");
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
        }

        [Test]
        public void SiNoSePuedeRespaldarElSegundo_NoSeCopiaNingunSistema()
        {
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), "IDI", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Fail<Respaldo>("archivo bloqueado"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("Respaldo").And.Contain("No se desplegó nada"));
            Assert.That(_orden.Any(o => o.StartsWith("copia") || o.StartsWith("restaura")), Is.False);
        }

        [Test]
        public void SiFallaLaCopiaDelSegundo_SeRevierteElSegundoYElPrimero_ConSusRespaldos()
        {
            FallaLaCopiaDe("IDI");

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(_orden, Is.EqualTo(new[]
            {
                "respalda SIT", "respalda IDI", "copia SIT", "copia IDI", // la del IDI falla
                "restaura IDI", "restaura SIT",                           // en orden inverso
            }));
            _respaldos.Verify(r => r.ExtraerA(It.Is<Respaldo>(x => x.Id == "id-SIT"), It.IsAny<string>()), Times.Once);
            _respaldos.Verify(r => r.ExtraerA(It.Is<Respaldo>(x => x.Id == "id-IDI"), It.IsAny<string>()), Times.Once);
            Assert.That(resultado.Error, Does.Contain("disco lleno").And.Contain("Se revirtió automáticamente: IDI, SIT"));
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
            Assert.That(_registrado.Errores, Does.Contain("Se revirtió automáticamente"));
        }

        [Test]
        public void LaReversionRespetaLasReglasDeExclusion()
        {
            FallaLaCopiaDe("IDI");

            Orquestador().EjecutarDespliegue(Solicitud());

            _deployer.Verify(d => d.Copiar(It.Is<string>(o => !EsDespliegue(o)), It.IsAny<string>(),
                It.Is<IReadOnlyList<string>>(p => p.Contains("web.config")), It.IsAny<Action<string, ResultadoArchivo>>()), Times.Exactly(2));
        }

        [Test]
        public void SiFallaLaPrimeraCopia_SoloSeRevierteElPrimero_YElSegundoNiSeIntenta()
        {
            FallaLaCopiaDe("SIT");

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(_orden, Is.EqualTo(new[] { "respalda SIT", "respalda IDI", "copia SIT", "restaura SIT" }));
        }

        [Test]
        public void SiLaReversionDeUnSistemaFalla_SeSigueConLosDemas_YSeIndicaCualRestaurarAMano()
        {
            FallaLaCopiaDe("IDI");
            _respaldos.Setup(r => r.ExtraerA(It.Is<Respaldo>(x => x.Id == "id-SIT"), It.IsAny<string>())).Returns(Result.Fail("zip dañado"));

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(resultado.Error, Does.Contain("Se revirtió automáticamente: IDI")
                .And.Contain("NO se pudo revertir: SIT (respaldo id-SIT)")
                .And.Contain("Historial › Respaldos y reversión"));
        }

        [Test]
        public void SiElSistemaQueFallaNoTeniaContenidoPrevio_NoHayConQueRevertirlo_YSeAvisa()
        {
            _respaldos.Setup(r => r.Crear(It.IsAny<string>(), "IDI", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Result.Ok<Respaldo>(null));
            FallaLaCopiaDe("IDI");

            var resultado = Orquestador().EjecutarDespliegue(Solicitud());

            Assert.That(resultado.Error, Does.Contain("Se revirtió automáticamente: SIT")
                .And.Contain("Sin contenido previo").And.Contain("IDI"));
            Assert.That(_orden.Count(o => o == "restaura IDI"), Is.EqualTo(0));
        }

        [Test]
        public void ConLaReversionAutomaticaDesactivada_NoSeRestauraNada_YSeIndicaQueHacer()
        {
            FallaLaCopiaDe("IDI");

            var resultado = Orquestador(revertirSiFalla: false).EjecutarDespliegue(Solicitud());

            Assert.That(resultado.IsFailure, Is.True);
            Assert.That(_orden.Any(o => o.StartsWith("restaura")), Is.False);
            _respaldos.Verify(r => r.ExtraerA(It.IsAny<Respaldo>(), It.IsAny<string>()), Times.Never);
            Assert.That(resultado.Error, Does.Contain("Reversión automática desactivada").And.Contain("id-SIT").And.Contain("id-IDI"));
        }


        private sealed class Captura : IProgress<MensajeSalidaDespliegue>
        {
            public List<MensajeSalidaDespliegue> Mensajes { get; } = new List<MensajeSalidaDespliegue>();
            public void Report(MensajeSalidaDespliegue value) => Mensajes.Add(value);
            public IEnumerable<string> Estados(string codigo) =>
                Mensajes.Where(m => m.EstadoSistema.HasValue && m.SistemaCodigo == codigo).Select(m => m.EstadoSistema.Value.ToString());
        }

        [Test]
        public void Estados_ConExito_CadaSistemaPasaPorSusFasesYTerminaDesplegado()
        {
            var captura = new Captura();

            Orquestador().EjecutarDespliegue(Solicitud(), captura);

            Assert.That(captura.Estados("SIT"), Is.EqualTo(new[] { "Validando", "Clonando", "Compilando", "Preparado", "Respaldando", "Preparado", "Copiando", "Desplegado" }));
            Assert.That(captura.Estados("IDI").Last(), Is.EqualTo("Desplegado"));
        }

        [Test]
        public void Estados_SiFallaLaCompilacionDelSegundo_ElSegundoFallaYElPrimeroQuedaPreparadoSinDesplegar()
        {
            _msbuild.Setup(m => m.EjecutarPaso(It.IsAny<PasoDeBuild>(), It.Is<string>(r => r.Contains("IDI")), It.IsAny<Action<string>>()))
                .Returns(Result.Fail<string>("error CS1002"));
            var captura = new Captura();

            Orquestador().EjecutarDespliegue(Solicitud(), captura);

            Assert.That(captura.Estados("IDI").Last(), Is.EqualTo("Fallido"));
            Assert.That(captura.Estados("SIT").Last(), Is.EqualTo("Preparado"));
        }

        [Test]
        public void Estados_SiFallaLaCopiaDelSegundo_ElSegundoFallaYAmbosSeRevierten()
        {
            FallaLaCopiaDe("IDI");
            var captura = new Captura();

            Orquestador().EjecutarDespliegue(Solicitud(), captura);

            Assert.That(captura.Estados("SIT").Skip(captura.Estados("SIT").Count() - 2), Is.EqualTo(new[] { "Desplegado", "Revertido" }));
            Assert.That(captura.Estados("IDI").TakeLast(2), Is.EqualTo(new[] { "Fallido", "Revertido" }));
        }

        [Test]
        public void Estados_SiNoSePudoRevertir_QuedaSinRevertir()
        {
            FallaLaCopiaDe("IDI");
            _respaldos.Setup(r => r.ExtraerA(It.Is<Respaldo>(x => x.Id == "id-SIT"), It.IsAny<string>())).Returns(Result.Fail("zip dañado"));
            var captura = new Captura();

            Orquestador().EjecutarDespliegue(Solicitud(), captura);

            Assert.That(captura.Estados("SIT").Last(), Is.EqualTo("SinRevertir"));
            Assert.That(captura.Estados("IDI").Last(), Is.EqualTo("Revertido"));
        }

        [Test]
        public void Aviso_UnDespliegueExitosoNotificaElRegistroDelHistorial()
        {
            var avisos = new List<Despliegue>();
            var notificador = new Mock<INotificadorDespliegue>();
            notificador.Setup(n => n.Notificar(It.IsAny<Despliegue>())).Callback<Despliegue>(avisos.Add).Returns(Result.Ok());

            Orquestador(notificador: notificador.Object).EjecutarDespliegue(Solicitud());

            Assert.That(avisos, Has.Count.EqualTo(1));
            Assert.That(avisos[0], Is.SameAs(_registrado), "se avisa del mismo registro que quedó en el historial");
            Assert.That(avisos[0].Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
        }

        [Test]
        public void Aviso_UnDespliegueFallidoTambienNotifica()
        {
            FallaLaCopiaDe("IDI");
            var avisos = new List<Despliegue>();
            var notificador = new Mock<INotificadorDespliegue>();
            notificador.Setup(n => n.Notificar(It.IsAny<Despliegue>())).Callback<Despliegue>(avisos.Add).Returns(Result.Ok());

            Orquestador(notificador: notificador.Object).EjecutarDespliegue(Solicitud());

            Assert.That(avisos, Has.Count.EqualTo(1));
            Assert.That(avisos[0].Resultado, Is.EqualTo(ResultadoDespliegue.Fallido));
        }

        [Test]
        public void Aviso_SiElNotificadorFallaOLanza_ElDespliegueSigueSiendoExitoso()
        {
            var falla = new Mock<INotificadorDespliegue>();
            falla.Setup(n => n.Notificar(It.IsAny<Despliegue>())).Returns(Result.Fail("SMTP caído"));
            Assert.That(Orquestador(notificador: falla.Object).EjecutarDespliegue(Solicitud()).IsSuccess, Is.True);

            var lanza = new Mock<INotificadorDespliegue>();
            lanza.Setup(n => n.Notificar(It.IsAny<Despliegue>())).Throws(new InvalidOperationException("kaboom"));
            SetUp();
            Assert.That(Orquestador(notificador: lanza.Object).EjecutarDespliegue(Solicitud()).IsSuccess, Is.True);
            Assert.That(_registrado.Resultado, Is.EqualTo(ResultadoDespliegue.Exitoso));
        }

        [Test]
        public void Aviso_SinNotificadorConfigurado_NoHaceNada()
        {
            Assert.That(Orquestador().EjecutarDespliegue(Solicitud()).IsSuccess, Is.True);
        }
        [Test]
        public void SiLaCopiaDeUnSoloSistemaFalla_TambienSeRevierteLoQueQuedoAMedias()
        {
            var solicitud = new SolicitudDespliegue(ReferenciaDespliegue.DesdeGoc(Goc.Crear("GOC-00001").Value), _ambiente, new[] { _sit },
                "ana", "ana.win", "PC-01", "bb", "clave", @"C:\Clonado");
            FallaLaCopiaDe("SIT");

            var resultado = Orquestador().EjecutarDespliegue(solicitud);

            Assert.That(resultado.Error, Does.Contain("Se revirtió automáticamente: SIT"));
            Assert.That(_orden, Is.EqualTo(new[] { "respalda SIT", "copia SIT", "restaura SIT" }));
        }
    }
}
