using System;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class MetricasSemanaisResult
    {
        public int Agendadas { get; set; }
        public int Realizadas { get; set; }
        public int Canceladas { get; set; }
    }

    public class ObterMetricasSemanaisUseCase
    {
        private readonly IConsultaRepository _consultaRepository;
        private readonly AgendaOptions _agenda;

        public ObterMetricasSemanaisUseCase(IConsultaRepository consultaRepository, AgendaOptions agenda)
        {
            _consultaRepository = consultaRepository;
            _agenda = agenda;
        }

        public async Task<MetricasSemanaisResult> ExecutarAsync(Guid psicologoId)
        {
            var agoraUtc = DateTime.UtcNow;
            var fuso = _agenda.ObterFusoHorario();
            var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(agoraUtc, fuso).Date;

            // Semana corrente no fuso do consultório (Domingo 00:00 até Sábado 23:59:59)
            int diff = (7 + (hojeLocal.DayOfWeek - DayOfWeek.Sunday)) % 7;
            var inicioSemanaLocal = hojeLocal.AddDays(-diff);
            var inicioSemanaUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(inicioSemanaLocal, DateTimeKind.Unspecified), fuso);
            var fimSemanaUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(inicioSemanaLocal.AddDays(7), DateTimeKind.Unspecified), fuso).AddTicks(-1);

            var consultas = await _consultaRepository.ObterPorPsicologoEPeriodoAsync(psicologoId, inicioSemanaUtc, fimSemanaUtc);

            return new MetricasSemanaisResult
            {
                Agendadas = consultas.Count(c => c.OcupaHorario(agoraUtc) || c.Status == StatusConsulta.AguardandoRemarcacao),
                Realizadas = consultas.Count(c => c.Status == StatusConsulta.Confirmada && c.DataHora < agoraUtc),
                // Contabiliza apenas cancelamentos explícitos (exclui reservas Pendente que só expiraram sem pagamento)
                Canceladas = consultas.Count(c => c.EhCancelamentoExplicito)
            };
        }
    }
}
