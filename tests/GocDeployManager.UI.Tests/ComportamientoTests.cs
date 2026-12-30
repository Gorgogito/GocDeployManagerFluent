using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GocDeployManager.Domain.Entities;
using GocDeployManager.UI.Shell.Pages;
using NUnit.Framework;

namespace GocDeployManager.UI.Tests
{
    /// <summary>La aplicación real manejada como la manejaría un operador: ViewModel y pantallas sobre LocalDB, git y MSBuild reales.</summary>
    [TestFixture]
    public class ComportamientoTests
    {
        private EntornoUi _e;

        [SetUp]
        public void SetUp()
        {
            if (!EntornoUi.HerramientasDisponibles())
                Assert.Ignore("Se necesita git y el MSBuild de .NET Framework para armar el entorno de pruebas.");
            _e = new EntornoUi();
            HiloUi.Bindings.Limpiar();
        }

        [TearDown]
        public void TearDown() => _e?.Dispose();

        private DespliegueViewModel NuevoVm() => HiloUi.Ejecutar(() => new DespliegueViewModel(_e.Bootstrapper, _e.Sesion));

        private static SistemaSeleccion Sistema(DespliegueViewModel vm, string nombre) => vm.Sistemas.First(s => s.Nombre == nombre);

        private void ElegirAmbiente(DespliegueViewModel vm, string nombre) =>
            HiloUi.Ejecutar(() => vm.AmbienteSeleccionado = vm.Ambientes.First(a => a.Nombre == nombre));

        /// <summary>Despliegue desde carpeta local (sin git) de los sistemas indicados al ambiente elegido.</summary>
        private void PrepararCarpetaLocal(DespliegueViewModel vm, string ambiente, params string[] sistemas)
        {
            ElegirAmbiente(vm, ambiente);
            HiloUi.Ejecutar(() =>
            {
                vm.TipoIndex = 3;
                foreach (var s in vm.Sistemas)
                {
                    s.Seleccionado = sistemas.Contains(s.Nombre);
                    s.CarpetaLocal = s.Nombre == "SIT" ? _e.ProyectoSit.Ruta : _e.ProyectoIdi.Ruta;
                }
            });
        }

        private void Desplegar(DespliegueViewModel vm) => HiloUi.EjecutarAsync(() => vm.IniciarCommand.ExecuteAsync(null)).GetAwaiter().GetResult();

        // ── Ambiente crítico ──

        [Test]
        public void AmbienteCritico_SeAvisaYElBotonCambia_SoloEnProduccion()
        {
            var vm = NuevoVm();

            ElegirAmbiente(vm, "Producción");
            Assert.That(vm.EsAmbienteCritico, Is.True);
            Assert.That(vm.TextoBoton, Is.EqualTo("Iniciar despliegue en PRODUCCIÓN"));
            Assert.That(vm.AparienciaBoton, Is.EqualTo(Wpf.Ui.Controls.ControlAppearance.Danger));

            ElegirAmbiente(vm, "SIT");
            Assert.That(vm.EsAmbienteCritico, Is.False);
            Assert.That(vm.TextoBoton, Is.EqualTo("Iniciar despliegue"));
            Assert.That(vm.AparienciaBoton, Is.EqualTo(Wpf.Ui.Controls.ControlAppearance.Primary));
        }

        [Test]
        public void AmbienteCritico_ElAvisoDeLaPantallaSeAbreYSeCierraAlCambiarDeAmbiente()
        {
            var vista = HiloUi.Ejecutar(() => new DespliegueView(_e.Bootstrapper, _e.Sesion));
            HiloUi.EnVentana(vista, v =>
            {
                var vm = (DespliegueViewModel)vista.DataContext;
                var aviso = ArbolVisual.Primero<Wpf.Ui.Controls.InfoBar>(vista, b => b.Title == "Ambiente crítico");
                Assert.That(aviso, Is.Not.Null);

                vm.AmbienteSeleccionado = vm.Ambientes.First(a => a.Nombre == "Producción");
                HiloUi.Reposar();
                Assert.That(aviso.IsOpen, Is.True);

                vm.AmbienteSeleccionado = vm.Ambientes.First(a => a.Nombre == "SIT");
                HiloUi.Reposar();
                Assert.That(aviso.IsOpen, Is.False);
                return 0;
            });
        }

        [Test]
        public void Produccion_SiElOperadorNoConfirma_NoSeDesplegaNada()
        {
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "Producción", "SIT");
            vm.ConfirmarCritico = _ => false;

            Desplegar(vm);

            Assert.That(vm.MensajeError, Does.Contain("cancelado").And.Contain("Producción"));
            Assert.That(vm.EstaDesplegando, Is.False);
            Assert.That(Directory.Exists(_e.DestinoProduccionSit), Is.False, "no se creó ni tocó el destino");
            Assert.That(_e.Bootstrapper.Historial.Buscar(new GocDeployManager.Domain.Abstractions.FiltroHistorial()).Count, Is.EqualTo(3), "y no se registró nada");
        }

        [Test]
        public void Produccion_SinVentanaDeConfirmacion_SeFallaCerrado()
        {
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "Producción", "SIT");
            vm.ConfirmarCritico = null;

            Desplegar(vm);

            Assert.That(vm.MensajeError, Does.Contain("cancelado"));
            Assert.That(Directory.Exists(_e.DestinoProduccionSit), Is.False);
        }

        [Test]
        public void Produccion_ConConfirmacion_MuestraElResumenYDespliega()
        {
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "Producción", "SIT");
            ResumenDespliegue visto = null;
            vm.ConfirmarCritico = r => { visto = r; return true; };

            Desplegar(vm);

            Assert.That(visto, Is.Not.Null);
            Assert.That(visto.Ambiente, Is.EqualTo("Producción"));
            Assert.That(visto.EsCarpetaLocal, Is.True);
            Assert.That(visto.Sistemas.Select(s => s.Nombre), Is.EqualTo(new[] { "SIT" }));
            Assert.That(visto.Sistemas[0].Destino, Is.EqualTo(_e.DestinoProduccionSit));
            Assert.That(vm.Estado, Is.EqualTo(EstadoEtapa.Exitoso), vm.MensajeResultado);
            Assert.That(File.ReadAllText(Path.Combine(_e.DestinoProduccionSit, "index.html")), Is.EqualTo("version 1"));
        }

        [Test]
        public void VentanaDeConfirmacion_ElBotonSoloSeActivaConElNombreDelAmbiente_SinImportarTildesNiMayusculas()
        {
            var resumen = new ResumenDespliegue { Ambiente = "Producción", Origen = "x", Sistemas = new[] { ("SIT", "d") } };
            HiloUi.Ejecutar(() =>
            {
                var ventana = new ConfirmarCriticoWindow(resumen) { Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                ventana.Show();
                try
                {
                    var caja = (Wpf.Ui.Controls.TextBox)ventana.FindName("txtConfirmacion");
                    var boton = (Wpf.Ui.Controls.Button)ventana.FindName("btnConfirmar");
                    Assert.That(boton.IsEnabled, Is.False, "empieza deshabilitado");

                    caja.Text = "Produc"; Assert.That(boton.IsEnabled, Is.False);
                    caja.Text = "SIT"; Assert.That(boton.IsEnabled, Is.False);
                    caja.Text = "produccion"; Assert.That(boton.IsEnabled, Is.True, "sin tildes ni mayúsculas");
                    caja.Text = "PRODUCCIÓN"; Assert.That(boton.IsEnabled, Is.True);
                    caja.Text = ""; Assert.That(boton.IsEnabled, Is.False);
                }
                finally { ventana.Close(); }
            });
        }

        [Test]
        public void VentanaDeConfirmacion_ParaRevertir_LlevaElVerboDeLaAccion()
        {
            var resumen = new ResumenDespliegue { Verbo = "Revertir", Ambiente = "Producción", Origen = "Respaldo", Sistemas = new[] { ("SIT", "d") } };
            HiloUi.Ejecutar(() =>
            {
                var ventana = new ConfirmarCriticoWindow(resumen) { Left = -30000, Top = 0, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                ventana.Show();
                try
                {
                    Assert.That(((TextBlock)ventana.FindName("lblTitulo")).Text, Is.EqualTo("Revertir en Producción"));
                    Assert.That(((Wpf.Ui.Controls.Button)ventana.FindName("btnConfirmar")).Content, Is.EqualTo("Revertir"));
                    HiloUi.Capturar(ventana, "confirmar-revertir");
                }
                finally { ventana.Close(); }
            });
        }

        // ── Estado actual por sistema ──

        [Test]
        public void EstadoActual_MuestraLoQueHayHoyEnCadaSistema_YAvisaDelFalloPosterior()
        {
            var vm = NuevoVm();
            ElegirAmbiente(vm, "Producción");

            Assert.That(HiloUi.EsperarHasta(() => !Sistema(vm, "SIT").EstadoActual.StartsWith("Consultando")), Is.True);

            Assert.That(Sistema(vm, "SIT").EstadoActual, Does.StartWith("Actual: GOC-00099").And.Contain("ana"));
            Assert.That(Sistema(vm, "SIT").HayAdvertencia, Is.False);
            Assert.That(Sistema(vm, "IDI").EstadoActual, Does.StartWith("Actual: GOC-00100").And.Contain("el último intento falló (GOC-00101"));
            Assert.That(Sistema(vm, "IDI").HayAdvertencia, Is.True);
        }

        [Test]
        public void EstadoActual_UnAmbienteSinHistorial_DiceQueNoHayDespliegues()
        {
            var vm = NuevoVm();
            ElegirAmbiente(vm, "SIT");

            HiloUi.EsperarHasta(() => !Sistema(vm, "SIT").EstadoActual.StartsWith("Consultando"));

            Assert.That(Sistema(vm, "SIT").EstadoActual, Is.EqualTo("Sin despliegues registrados"));
        }

        // ── Despliegue de punta a punta desde la pantalla ──

        [Test]
        public void Despliegue_DeUnSistema_RecorreLosEstadosYDejaElResultadoEnPantalla()
        {
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "SIT", "SIT");
            var avisos = new List<bool>();
            vm.AvisarFin = ok => avisos.Add(ok);
            var desplegandoVisto = false;
            vm.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(vm.EstaDesplegando) && vm.EstaDesplegando) desplegandoVisto = true; };

            Desplegar(vm);

            Assert.That(desplegandoVisto, Is.True);
            Assert.That(vm.EstaDesplegando, Is.False);
            Assert.That(vm.MensajeError, Is.Empty);
            Assert.That(vm.Estado, Is.EqualTo(EstadoEtapa.Exitoso));
            Assert.That(vm.Progreso, Is.EqualTo(100));
            Assert.That(vm.HayResultado, Is.True);
            Assert.That(vm.SeveridadResultado, Is.EqualTo(Wpf.Ui.Controls.InfoBarSeverity.Success));
            Assert.That(vm.EstadosSistemas.Select(s => (s.Nombre, s.Texto)), Is.EqualTo(new[] { ("SIT", "Desplegado") }));
            Assert.That(vm.Log.Any(l => l.EsEncabezado && l.Mensaje.Contains("COMPILACIÓN")), Is.True);
            Assert.That(vm.Log.Any(l => l.Mensaje.Contains("Despliegue finalizado correctamente")), Is.True);
            Assert.That(_e.ConsultarDestino("index.html"), Is.EqualTo("version 1"));
            Assert.That(avisos, Is.EqualTo(new[] { true }), "se avisó al operador una sola vez, con éxito");

            // El estado actual del sistema se refresca solo al terminar.
            Assert.That(HiloUi.EsperarHasta(() => Sistema(vm, "SIT").EstadoActual.StartsWith("Actual:")), Is.True, Sistema(vm, "SIT").EstadoActual);
        }

        [Test]
        public void Despliegue_SiElSegundoSistemaNoCompila_ElPrimeroNoSeDespliega_YLosEstadosLoReflejan()
        {
            _e.ProyectoIdi.EscribirProyecto(queCompile: false);
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "SIT", "SIT", "IDI");
            var avisos = new List<bool>();
            vm.AvisarFin = ok => avisos.Add(ok);

            Desplegar(vm);

            Assert.That(vm.Estado, Is.EqualTo(EstadoEtapa.Fallido));
            Assert.That(vm.SeveridadResultado, Is.EqualTo(Wpf.Ui.Controls.InfoBarSeverity.Error));
            Assert.That(vm.MensajeResultado, Does.Contain("IDI"));
            Assert.That(vm.EstadosSistemas.First(s => s.Nombre == "IDI").Texto, Is.EqualTo("Falló"));
            Assert.That(vm.EstadosSistemas.First(s => s.Nombre == "SIT").Texto, Is.EqualTo("Sin cambios"), "compiló bien pero no se tocó su destino");
            Assert.That(Directory.Exists(_e.DestinoSit) && Directory.GetFiles(_e.DestinoSit).Any(), Is.False);
            Assert.That(avisos, Is.EqualTo(new[] { false }));
            Assert.That(vm.Log.Any(l => l.Nivel == NivelMensajeSalida.Error), Is.True);
        }

        [Test]
        public void Despliegue_NoSePuedeIniciarDosVecesAlMismoTiempo()
        {
            var vm = NuevoVm();
            PrepararCarpetaLocal(vm, "SIT", "SIT");

            var primero = HiloUi.EjecutarAsync(() => vm.IniciarCommand.ExecuteAsync(null));
            // Mientras corre, el comando no está disponible (el botón se deshabilita).
            HiloUi.EsperarHasta(() => vm.EstaDesplegando, 5000);
            var puedeMientras = HiloUi.Ejecutar(() => vm.IniciarCommand.CanExecute(null));
            primero.GetAwaiter().GetResult();

            Assert.That(puedeMientras, Is.False);
            Assert.That(HiloUi.Ejecutar(() => vm.IniciarCommand.CanExecute(null)), Is.True, "vuelve a estar disponible al terminar");
        }

        [Test]
        public void Despliegue_ValidaLosDatosAntesDeEmpezar()
        {
            var vm = NuevoVm();
            ElegirAmbiente(vm, "SIT");

            HiloUi.Ejecutar(() => vm.TipoIndex = 0);
            vm.TextoReferencia = "esto no es un goc";
            Desplegar(vm);
            Assert.That(vm.MensajeError, Is.Not.Empty);
            Assert.That(vm.EstaDesplegando, Is.False);

            HiloUi.Ejecutar(() => { vm.TipoIndex = 3; foreach (var s in vm.Sistemas) s.Seleccionado = false; });
            Desplegar(vm);
            Assert.That(vm.MensajeError, Does.Contain("al menos un sistema"));

            HiloUi.Ejecutar(() => { Sistema(vm, "SIT").Seleccionado = true; Sistema(vm, "SIT").CarpetaLocal = ""; });
            Desplegar(vm);
            Assert.That(vm.MensajeError, Does.Contain("carpeta local de SIT"));
        }

        // ── Registro: búsqueda y filtros ──

        private static LogItem Linea(NivelMensajeSalida nivel, string texto) =>
            new LogItem { Hora = "10:00:00", Mensaje = texto, Nivel = nivel, Fondo = System.Windows.Media.Brushes.Transparent };

        [Test]
        public void Registro_LaBusquedaYLosFiltrosOcultanLineasSinBorrarlas()
        {
            var vista = HiloUi.Ejecutar(() => new DespliegueView(_e.Bootstrapper, _e.Sesion));
            HiloUi.EnVentana(vista, v =>
            {
                var vm = (DespliegueViewModel)vista.DataContext;
                var lista = (ListBox)vista.FindName("listaLog");
                foreach (var l in new[]
                {
                    Linea(NivelMensajeSalida.Info, "[SIT] Compilando Proyecto..."),
                    Linea(NivelMensajeSalida.Debug, "[SIT] Copiando a.dll"),
                    Linea(NivelMensajeSalida.Debug, "[IDI] Copiando b.dll"),
                    Linea(NivelMensajeSalida.Warning, "[IDI] Omitiendo web.config (archivo protegido)."),
                    Linea(NivelMensajeSalida.Error, "[IDI] Copia: disco lleno"),
                    Linea(NivelMensajeSalida.Success, "[SIT] Copia finalizada correctamente."),
                })
                    vm.Log.Add(l);
                HiloUi.Reposar();
                Assert.That(lista.Items.Count, Is.EqualTo(6));

                vm.FiltroTexto = "idi";
                HiloUi.Reposar();
                Assert.That(lista.Items.Count, Is.EqualTo(3), "la búsqueda no distingue mayúsculas");
                Assert.That(vm.ResumenFiltro, Is.EqualTo("3 de 6 líneas"));

                vm.FiltroTexto = "";
                vm.SoloProblemas = true;
                HiloUi.Reposar();
                Assert.That(lista.Items.Cast<LogItem>().Select(l => l.Nivel), Is.EquivalentTo(new[] { NivelMensajeSalida.Warning, NivelMensajeSalida.Error }));

                vm.SoloProblemas = false;
                vm.OcultarDetalle = true;
                HiloUi.Reposar();
                Assert.That(lista.Items.Count, Is.EqualTo(4), "sin las dos líneas de detalle (debug)");

                vm.FiltroTexto = "[SIT]";
                HiloUi.Reposar();
                Assert.That(lista.Items.Count, Is.EqualTo(2), "filtros combinados: SIT sin detalle");
                HiloUi.Capturar(vista, "registro-filtrado");

                vm.LimpiarFiltroCommand.Execute(null);
                HiloUi.Reposar();
                Assert.That(lista.Items.Count, Is.EqualTo(6), "quitar los filtros devuelve todo el registro");
                Assert.That(vm.Log.Count, Is.EqualTo(6), "el filtro nunca borra líneas");
                Assert.That(vm.ResumenFiltro, Is.Empty);
                return 0;
            });
        }

        [Test]
        public void Registro_ElClicEnUnSistemaFiltraSusLineas_YOtroClicQuitaElFiltro()
        {
            var vm = NuevoVm();
            ElegirAmbiente(vm, "SIT");
            var item = new EstadoSistemaItem(new Sistema("SIT", "SIT"));

            HiloUi.Ejecutar(() => vm.FiltrarSistemaCommand.Execute(item));
            Assert.That(vm.FiltroTexto, Is.EqualTo("[SIT]"));

            HiloUi.Ejecutar(() => vm.FiltrarSistemaCommand.Execute(item));
            Assert.That(vm.FiltroTexto, Is.Empty);
        }

        // ── Pantallas con datos reales ──

        [Test]
        public void Historial_LaBusquedaPorAmbienteYResultadoFiltraLasFilas()
        {
            var vista = HiloUi.Ejecutar(() => new HistorialView(_e.Bootstrapper, _e.Sesion));
            HiloUi.EnVentana(vista, v =>
            {
                HiloUi.Reposar();
                var grid = ArbolVisual.Primero<DataGrid>(vista);
                Assert.That(grid.Items.Count, Is.EqualTo(3));

                var resultado = (ComboBox)vista.FindName("comboResultado");
                resultado.SelectedItem = resultado.Items.Cast<object>().First(i => i.ToString() == "Fallido");
                ArbolVisual.Primero<Wpf.Ui.Controls.Button>(vista, b => (b.Content as string) == "Buscar").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                HiloUi.Reposar();

                Assert.That(grid.Items.Count, Is.EqualTo(1), "solo el despliegue fallido");
                HiloUi.Capturar(vista, "historial-filtrado");
                return 0;
            });
        }
    }
}
