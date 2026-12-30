using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Data
{
    // Regrava no formato atual (v2, AES-GCM) os campos sensíveis que ainda estão no formato antigo
    // (AES-CBC) ou em texto puro. Idempotente: roda em toda inicialização e só toca no que falta.
    public class MigradorCriptografia
    {
        private const string NaoV2 = "IS NOT NULL AND {0} <> '' AND {0} NOT LIKE 'v2:%'";

        private readonly ApplicationDbContext _context;
        private readonly ProvedorCriptografia _criptografia;
        private readonly ILogger<MigradorCriptografia> _logger;

        public MigradorCriptografia(ApplicationDbContext context, ProvedorCriptografia criptografia, ILogger<MigradorCriptografia> logger)
        {
            _context = context;
            _criptografia = criptografia;
            _logger = logger;
        }

        public async Task ExecutarAsync()
        {
            string Cond(string coluna) => $"(\"{coluna}\" " + string.Format(NaoV2, $"\"{coluna}\"") + ")";

            var idsPacientes = await _context.Database.SqlQueryRaw<Guid>(
                $"SELECT \"Id\" AS \"Value\" FROM \"Pacientes\" WHERE {Cond("CPF")} OR {Cond("TelefoneWhatsApp")} OR {Cond("EnderecoCompleto")} OR {Cond("NomeContatoEmergencia")} OR {Cond("NumeroContatoEmergencia")}")
                .ToListAsync();

            var idsEvolucoes = await _context.Database.SqlQueryRaw<Guid>(
                $"SELECT \"Id\" AS \"Value\" FROM \"EvolucoesClinicas\" WHERE {Cond("Notas")}")
                .ToListAsync();

            if (idsPacientes.Count == 0 && idsEvolucoes.Count == 0)
                return;

            if (!_criptografia.TemChaveLegada)
            {
                _logger.LogWarning("Há dados no formato antigo, mas 'EncryptionKey' (chave antiga) não está configurada: " +
                    "campos que estavam criptografados no formato antigo seriam regravados ilegíveis. Migração NÃO executada.");
                return;
            }

            // Ler pelo EF já descriptografa (formato antigo ou texto puro); marcar como modificado regrava em v2
            var pacientes = await _context.Pacientes.Where(p => idsPacientes.Contains(p.Id)).ToListAsync();
            foreach (var p in pacientes)
            {
                var entry = _context.Entry(p);
                entry.Property(x => x.CPF).IsModified = true;
                entry.Property(x => x.TelefoneWhatsApp).IsModified = true;
                entry.Property(x => x.EnderecoCompleto).IsModified = true;
                entry.Property(x => x.NomeContatoEmergencia).IsModified = true;
                entry.Property(x => x.NumeroContatoEmergencia).IsModified = true;
            }

            var evolucoes = await _context.EvolucoesClinicas.Where(e => idsEvolucoes.Contains(e.Id)).ToListAsync();
            foreach (var e in evolucoes)
                _context.Entry(e).Property(x => x.Notas).IsModified = true;

            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            _logger.LogInformation("Criptografia migrada para o formato atual: {Pacientes} paciente(s) e {Evolucoes} evolução(ões) clínica(s).",
                pacientes.Count, evolucoes.Count);
        }
    }
}
