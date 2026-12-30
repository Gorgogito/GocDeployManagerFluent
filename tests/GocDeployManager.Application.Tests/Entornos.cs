using GocDeployManager.Common;
using GocDeployManager.Domain.Abstractions;
using Moq;

namespace GocDeployManager.Application.Tests
{
    /// <summary>Doble del verificador de entorno: por defecto todo está bien y hay 10 GB libres.</summary>
    internal static class Entornos
    {
        public static Mock<IVerificadorEntorno> Correcto(long? espacioLibre = 10L * 1024 * 1024 * 1024)
        {
            var mock = new Mock<IVerificadorEntorno>();
            mock.Setup(v => v.VerificarGit()).Returns(Result.Ok());
            mock.Setup(v => v.VerificarMsBuild()).Returns(Result.Ok());
            mock.Setup(v => v.VerificarCarpetaEscribible(It.IsAny<string>())).Returns(Result.Ok());
            mock.Setup(v => v.ObtenerEspacioLibre(It.IsAny<string>())).Returns(espacioLibre);
            return mock;
        }
    }
}
