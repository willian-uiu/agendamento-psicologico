using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace AgendamentoPsicologico.Api.Extensions
{
    public static class ClaimsPrincipalExtensions
    {
        public static string? ObterGoogleSub(this ClaimsPrincipal user) =>
            user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        // Mesmo mapeamento sub -> Guid usado na criação de Paciente e Consulta
        public static Guid? ObterPacienteId(this ClaimsPrincipal user)
        {
            var sub = user.ObterGoogleSub();
            if (string.IsNullOrEmpty(sub))
                return null;

            var hash = MD5.HashData(Encoding.UTF8.GetBytes(sub));
            return new Guid(hash);
        }
    }
}
