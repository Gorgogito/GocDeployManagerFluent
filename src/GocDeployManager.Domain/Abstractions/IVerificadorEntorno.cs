using GocDeployManager.Common;

namespace GocDeployManager.Domain.Abstractions
{
    /// <summary>
    /// Comprobaciones previas a un despliegue: que las herramientas y carpetas necesarias estén disponibles
    /// antes de clonar o compilar, para fallar rápido y sin dejar nada a medias.
    /// </summary>
    public interface IVerificadorEntorno
    {
        /// <summary>git.exe existe y responde.</summary>
        Result VerificarGit();

        /// <summary>MSBuild.exe existe.</summary>
        Result VerificarMsBuild();

        /// <summary>
        /// La ruta es accesible y se puede escribir en ella (o, si aún no existe, en la carpeta existente más cercana,
        /// que es donde se crearía).
        /// </summary>
        Result VerificarCarpetaEscribible(string ruta);

        /// <summary>Bytes libres en la unidad o recurso compartido de la ruta; null si no se puede determinar.</summary>
        long? ObtenerEspacioLibre(string ruta);
    }
}
