using GocDeployManager.Services;
using NUnit.Framework;

namespace GocDeployManager.Infrastructure.Tests
{
    [TestFixture]
    public class Pbkdf2PasswordHasherTests
    {
        [Test]
        public void Verificar_ConLaContrasenaCorrecta_DevuelveVerdadero()
        {
            var hasher = new Pbkdf2PasswordHasher();
            hasher.Generar("MiClaveSegura123", out var hash, out var sal);

            Assert.That(hasher.Verificar("MiClaveSegura123", hash, sal), Is.True);
        }

        [Test]
        public void Verificar_ConLaContrasenaIncorrecta_DevuelveFalso()
        {
            var hasher = new Pbkdf2PasswordHasher();
            hasher.Generar("MiClaveSegura123", out var hash, out var sal);

            Assert.That(hasher.Verificar("OtraClave", hash, sal), Is.False);
        }

        [Test]
        public void Generar_ProduceUnaSalDistintaCadaVez()
        {
            var hasher = new Pbkdf2PasswordHasher();
            hasher.Generar("MismaClave", out var hash1, out var sal1);
            hasher.Generar("MismaClave", out var hash2, out var sal2);

            Assert.That(sal1, Is.Not.EqualTo(sal2));
            Assert.That(hash1, Is.Not.EqualTo(hash2));
        }

        [Test]
        public void Verificar_AceptaHashesGeneradosConElMetodoAntiguo()
        {
            // Los usuarios existentes tienen hashes calculados con el constructor de Rfc2898DeriveBytes
            // (ya obsoleto). La API estática actual debe dar exactamente los mismos bytes.
            var sal = System.Text.Encoding.UTF8.GetBytes("sal-de-prueba-16");
#pragma warning disable SYSLIB0060
            byte[] hashAntiguo;
            using (var derivador = new System.Security.Cryptography.Rfc2898DeriveBytes(
                       "ClaveHistorica!", sal, 100_000, System.Security.Cryptography.HashAlgorithmName.SHA256))
                hashAntiguo = derivador.GetBytes(32);
#pragma warning restore SYSLIB0060

            var hasher = new Pbkdf2PasswordHasher();

            Assert.That(
                hasher.Verificar("ClaveHistorica!", System.Convert.ToBase64String(hashAntiguo), System.Convert.ToBase64String(sal)),
                Is.True);
        }
    }
}
