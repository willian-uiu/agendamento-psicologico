using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace AgendamentoPsicologico.Tests.Integracao
{
    public static class ConsultasHelper
    {
        // Postgres guarda microssegundos; arredondar evita comparar ticks que o banco não preserva
        public static DateTime Amanha(int hora = 10) => DateTime.UtcNow.Date.AddDays(1).AddHours(hora);

        public static Consulta NovaConsulta(Guid psicologoId, DateTime dataHora, int duracaoMinutos = 50) =>
            new(Guid.NewGuid(), "Paciente Teste", "paciente@teste.local", psicologoId, dataHora, 150m, duracaoMinutos);

        public static async Task<Consulta> InserirAsync(PostgresFixture banco, Consulta consulta, Action<Consulta>? antesDeGravar = null)
        {
            antesDeGravar?.Invoke(consulta);
            await using var context = banco.CriarContexto();
            context.Consultas.Add(consulta);
            await context.SaveChangesAsync();
            return consulta;
        }

        // Pendente que expirou (job de expiração já cancelou)
        public static Task<Consulta> InserirExpiradaAsync(PostgresFixture banco, Guid psicologoId, DateTime dataHora) =>
            InserirAsync(banco, NovaConsulta(psicologoId, dataHora), c => c.Expirar());

        public static ConfirmarPagamentoUseCase CriarUseCase(ApplicationDbContext context, IConsultaRepository? consultas = null) =>
            new(consultas ?? new ConsultaRepository(context), new TarefaRepository(context), new PendenciaRepository(context), new UnitOfWork(context));

        public static async Task<Consulta> RecarregarAsync(PostgresFixture banco, Guid id)
        {
            await using var context = banco.CriarContexto();
            return await context.Consultas.AsNoTracking().SingleAsync(c => c.Id == id);
        }

        public static async Task<List<Tarefa>> TarefasAsync(PostgresFixture banco, Guid consultaId)
        {
            await using var context = banco.CriarContexto();
            return await context.Tarefas.AsNoTracking().Where(t => t.ConsultaId == consultaId).ToListAsync();
        }

        public static async Task<List<Pendencia>> PendenciasAsync(PostgresFixture banco, Guid consultaId)
        {
            await using var context = banco.CriarContexto();
            return await context.Pendencias.AsNoTracking().Where(p => p.ConsultaId == consultaId).ToListAsync();
        }
    }

    // Simula outro paciente ocupando o horário entre a checagem de disponibilidade e a gravação
    public class ConsultaRepositoryComCorrida : IConsultaRepository
    {
        private readonly IConsultaRepository _real;
        private readonly Func<Task> _aoChecarHorario;

        public ConsultaRepositoryComCorrida(IConsultaRepository real, Func<Task> aoChecarHorario)
        {
            _real = real;
            _aoChecarHorario = aoChecarHorario;
        }

        public async Task<bool> ExisteConsultaNoHorarioAsync(Guid psicologoId, DateTime inicio, DateTime fim, Guid? consultaIdIgnorar = null)
        {
            var existe = await _real.ExisteConsultaNoHorarioAsync(psicologoId, inicio, fim, consultaIdIgnorar);
            await _aoChecarHorario();
            return existe;
        }

        public Task SalvarAsync(Consulta consulta) => _real.SalvarAsync(consulta);
        public Task SalvarVariasAsync(IEnumerable<Consulta> consultas) => _real.SalvarVariasAsync(consultas);
        public Task<Consulta> ObterPorIdAsync(Guid id) => _real.ObterPorIdAsync(id);
        public Task<IReadOnlyList<Consulta>> ObterPorPacoteIdAsync(Guid pacoteId) => _real.ObterPorPacoteIdAsync(pacoteId);
        public Task AtualizarAsync(Consulta consulta) => _real.AtualizarAsync(consulta);
        public Task<IEnumerable<Consulta>> ObterPorPsicologoEPeriodoAsync(Guid psicologoId, DateTime inicio, DateTime fim) => _real.ObterPorPsicologoEPeriodoAsync(psicologoId, inicio, fim);
        public Task<IEnumerable<Consulta>> ObterRecentesPorPsicologoAsync(Guid psicologoId) => _real.ObterRecentesPorPsicologoAsync(psicologoId);
        public Task<IEnumerable<Consulta>> ObterPorPacienteAsync(Guid pacienteId) => _real.ObterPorPacienteAsync(pacienteId);
        public Task<int> ExpirarPendentesVencidasAsync(DateTime agoraUtc) => _real.ExpirarPendentesVencidasAsync(agoraUtc);
        public Task<int> CancelarPendentesDoPacienteAsync(Guid pacienteId) => _real.CancelarPendentesDoPacienteAsync(pacienteId);
        public Task<bool> ExisteConsultaPagaFuturaDoPacienteAsync(Guid pacienteId, DateTime agoraUtc) => _real.ExisteConsultaPagaFuturaDoPacienteAsync(pacienteId, agoraUtc);
        public Task<int> ContarPendentesAtivasDoPacienteAsync(Guid pacienteId, DateTime agoraUtc) => _real.ContarPendentesAtivasDoPacienteAsync(pacienteId, agoraUtc);
        public Task<IReadOnlyList<Consulta>> ObterPendentesAtivasPorPsicologoAsync(Guid psicologoId, DateTime agoraUtc) => _real.ObterPendentesAtivasPorPsicologoAsync(psicologoId, agoraUtc);
    }
}
