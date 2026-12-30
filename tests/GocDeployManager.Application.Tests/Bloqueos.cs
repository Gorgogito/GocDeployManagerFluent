using GocDeployManager.Domain.Abstractions;
using Moq;

namespace GocDeployManager.Application.Tests
{
    /// <summary>Dobles del bloqueo por ambiente para las pruebas de los casos de uso.</summary>
    internal static class Bloqueos
    {
        public static Mock<IBloqueoDespliegue> Libre(System.Action alLiberar = null)
        {
            var mock = new Mock<IBloqueoDespliegue>();
            mock.Setup(b => b.Adquirir(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(() => ResultadoBloqueo.Adquirido(alLiberar ?? (() => { })));
            return mock;
        }

        public static Mock<IBloqueoDespliegue> Con(ResultadoBloqueo resultado)
        {
            var mock = new Mock<IBloqueoDespliegue>();
            mock.Setup(b => b.Adquirir(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(resultado);
            return mock;
        }
    }
}
