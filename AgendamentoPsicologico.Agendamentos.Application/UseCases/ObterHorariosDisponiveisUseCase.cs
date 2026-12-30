using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class ObterHorariosDisponiveisUseCase
    {
        private readonly IAgendaPsicologoService _agendaGoogleService;
        private readonly IConsultaRepository _consultaRepository;

        public ObterHorariosDisponiveisUseCase(
            IAgendaPsicologoService agendaGoogleService,
            IConsultaRepository consultaRepository)
        {
            _agendaGoogleService = agendaGoogleService;
            _consultaRepository = consultaRepository;
        }

        public async Task<IEnumerable<DateTime>> ExecutarAsync(
            Guid psicologoId,
            int duracaoMinutos,
            Guid? consultaIdIgnorar = null,
            (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null,
            DateTime? inicioMinimoUtc = null)
        {
            var agora = DateTime.UtcNow;
            var inicio = inicioMinimoUtc.HasValue && inicioMinimoUtc.Value > agora ? inicioMinimoUtc.Value : agora;
            var fim = agora.AddDays(AgendarConsultaUseCase.HorizonteMaximoDias); // Mostra a agenda dos próximos 45 dias
            var duracao = TimeSpan.FromMinutes(duracaoMinutos);

            // 1. Busca os horários livres na nuvem (Google Calendar) onde a sessão inteira cabe no expediente
            var horariosLivresGoogle = await _agendaGoogleService.ObterHorariosDisponiveisAsync(
                psicologoId, inicio, fim, duracaoMinutos, intervaloIgnorar);

            // 2. Busca as reservas locais que ainda ocupam o horário (canceladas e pendentes vencidas liberam o slot).
            // Busca a partir de 1 dia antes para pegar consultas longas que começaram antes de 'inicio'.
            var consultasLocais = (await _consultaRepository.ObterPorPsicologoEPeriodoAsync(psicologoId, inicio.AddDays(-1), fim))
                .Where(c => (!consultaIdIgnorar.HasValue || c.Id != consultaIdIgnorar.Value) && c.OcupaHorario(agora))
                .ToList();

            // 3. Filtro Mestre: remove horários anteriores ao mínimo exigido ou cuja sessão se sobrepõe a outra consulta
            var horariosRealmenteLivres = horariosLivresGoogle.Where(horario =>
                horario >= inicio
                && !consultasLocais.Any(c => c.DataHora < horario.Add(duracao) && c.DataFim > horario)
            );

            return horariosRealmenteLivres;
        }
    }
}
