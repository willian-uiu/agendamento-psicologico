using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public enum PeriodoFaturamento
    {
        Hoje,
        Semana,
        Mes,
        Ano,
        Personalizado
    }

    public record PontoFaturamento(string Chave, string Rotulo, decimal Valor, int Quantidade);

    public record DetalheFaturamento(
        Guid ConsultaId,
        string NomeCompleto,
        string Cpf,
        string Data,
        string DataPagamento,
        decimal Valor);

    public record FaturamentoResult(
        string Periodo,
        string DataInicio,
        string DataFim,
        string Granularidade,
        decimal Total,
        int QuantidadeSessoesPagas,
        decimal TicketMedio,
        IReadOnlyList<PontoFaturamento> Serie,
        IReadOnlyList<DetalheFaturamento> Detalhes);

    public class ObterFaturamentoUseCase
    {
        public const int DiasMaximosPersonalizado = 731; // Até 2 anos
        private const int DiasMaximosGranularidadeDiaria = 45;

        private static readonly string[] DiasSemanaCurtos = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];
        private static readonly string[] MesesCurtos = ["Jan", "Fev", "Mar", "Abr", "Mai", "Jun", "Jul", "Ago", "Set", "Out", "Nov", "Dez"];

        private readonly IConsultaRepository _consultaRepository;
        private readonly IPacienteRepository _pacienteRepository;
        private readonly AgendaOptions _agenda;

        public ObterFaturamentoUseCase(
            IConsultaRepository consultaRepository,
            IPacienteRepository pacienteRepository,
            AgendaOptions agenda)
        {
            _consultaRepository = consultaRepository;
            _pacienteRepository = pacienteRepository;
            _agenda = agenda;
        }

        public async Task<FaturamentoResult> ExecutarAsync(
            Guid psicologoId,
            PeriodoFaturamento periodo,
            DateOnly? inicioPersonalizado = null,
            DateOnly? fimPersonalizado = null,
            DateTime? agoraUtc = null)
        {
            var referenciaUtc = agoraUtc ?? DateTime.UtcNow;
            var fuso = _agenda.ObterFusoHorario();
            var hojeLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(referenciaUtc, fuso));

            var (inicioLocal, fimLocal) = ResolverIntervaloLocal(periodo, hojeLocal, inicioPersonalizado, fimPersonalizado);

            var inicioUtc = ConverterInicioDiaParaUtc(inicioLocal, fuso);
            var fimUtc = ConverterInicioDiaParaUtc(fimLocal.AddDays(1), fuso).AddTicks(-1);

            var consultas = await _consultaRepository.ObterPorPsicologoEPeriodoAsync(psicologoId, inicioUtc, fimUtc);

            // Considera apenas consultas efetivamente pagas (exclui Pendente e Cancelada)
            var pagas = consultas
                .Where(c => c.Status is StatusConsulta.Paga or StatusConsulta.Confirmada or StatusConsulta.AguardandoRemarcacao)
                .OrderBy(c => c.DataHora)
                .Select(c => (Consulta: c, Local: TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(c.DataHora, DateTimeKind.Utc), fuso)))
                .ToList();

            // Inclui pacientes excluídos para manter integridade fiscal (nome e CPF no Receita Saúde)
            var pacientes = await _pacienteRepository.ObterPorIdsIncluindoExcluidosAsync(pagas.Select(x => x.Consulta.PacienteId));

            var detalhes = pagas
                .Select(x =>
                {
                    pacientes.TryGetValue(x.Consulta.PacienteId, out var paciente);
                    var nome = !string.IsNullOrWhiteSpace(paciente?.Nome) ? paciente.Nome : x.Consulta.NomePaciente;
                    var cpf = FormatarCpf(paciente?.CPF);
                    var data = x.Local.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                    var pagoUtc = x.Consulta.PagoEm ?? x.Consulta.DataHora;
                    var pagoLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(pagoUtc, DateTimeKind.Utc), fuso);
                    var dataPagamento = pagoLocal.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                    return new DetalheFaturamento(x.Consulta.Id, nome, cpf, data, dataPagamento, x.Consulta.Valor);
                })
                .ToList();

            var total = pagas.Sum(x => x.Consulta.Valor);
            var quantidade = pagas.Count;
            var ticketMedio = quantidade > 0
                ? Math.Round(total / quantidade, 2, MidpointRounding.AwayFromZero)
                : 0m;

            var (granularidade, serie) = MontarSerie(periodo, inicioLocal, fimLocal, pagas);

            return new FaturamentoResult(
                Periodo: periodo.ToString().ToLowerInvariant(),
                DataInicio: inicioLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DataFim: fimLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Granularidade: granularidade,
                Total: total,
                QuantidadeSessoesPagas: quantidade,
                TicketMedio: ticketMedio,
                Serie: serie,
                Detalhes: detalhes);
        }

        private static string FormatarCpf(string? cpf)
        {
            if (string.IsNullOrWhiteSpace(cpf))
                return string.Empty;

            var digitos = new string(cpf.Where(char.IsDigit).ToArray());
            if (digitos.Length == 11)
                return $"{digitos[..3]}.{digitos[3..6]}.{digitos[6..9]}-{digitos[9..11]}";

            return cpf.Trim();
        }

        private static (DateOnly Inicio, DateOnly Fim) ResolverIntervaloLocal(
            PeriodoFaturamento periodo,
            DateOnly hojeLocal,
            DateOnly? inicioPersonalizado,
            DateOnly? fimPersonalizado)
        {
            switch (periodo)
            {
                case PeriodoFaturamento.Hoje:
                    return (hojeLocal, hojeLocal);

                case PeriodoFaturamento.Semana:
                    // Domingo a Sábado, mesmo padrão de ObterMetricasSemanaisUseCase
                    int diff = (7 + (hojeLocal.DayOfWeek - DayOfWeek.Sunday)) % 7;
                    var inicioSemana = hojeLocal.AddDays(-diff);
                    return (inicioSemana, inicioSemana.AddDays(6));

                case PeriodoFaturamento.Mes:
                    var inicioMes = new DateOnly(hojeLocal.Year, hojeLocal.Month, 1);
                    var fimMes = inicioMes.AddMonths(1).AddDays(-1);
                    return (inicioMes, fimMes);

                case PeriodoFaturamento.Ano:
                    return (new DateOnly(hojeLocal.Year, 1, 1), new DateOnly(hojeLocal.Year, 12, 31));

                case PeriodoFaturamento.Personalizado:
                    if (!inicioPersonalizado.HasValue || !fimPersonalizado.HasValue)
                        throw new DomainValidationException("Informe a data de início e a data de fim para o período personalizado.");

                    var inicio = inicioPersonalizado.Value;
                    var fim = fimPersonalizado.Value;

                    if (inicio > fim)
                        throw new DomainValidationException("A data inicial não pode ser maior que a data final.");

                    var totalDias = fim.DayNumber - inicio.DayNumber + 1;
                    if (totalDias > DiasMaximosPersonalizado)
                        throw new DomainValidationException($"O período personalizado pode ter no máximo {DiasMaximosPersonalizado} dias.");

                    return (inicio, fim);

                default:
                    throw new DomainValidationException("Período de faturamento inválido.");
            }
        }

        private static (string Granularidade, IReadOnlyList<PontoFaturamento> Serie) MontarSerie(
            PeriodoFaturamento periodo,
            DateOnly inicioLocal,
            DateOnly fimLocal,
            List<(Consulta Consulta, DateTime Local)> pagas)
        {
            var totalDias = fimLocal.DayNumber - inicioLocal.DayNumber + 1;

            if (totalDias == 1)
            {
                var porHora = pagas
                    .GroupBy(x => x.Local.Hour)
                    .ToDictionary(g => g.Key, g => (Valor: g.Sum(x => x.Consulta.Valor), Qtd: g.Count()));

                var horaInicio = pagas.Count > 0 ? Math.Min(8, pagas.Min(x => x.Local.Hour)) : 8;
                var horaFim = pagas.Count > 0 ? Math.Max(20, pagas.Max(x => x.Local.Hour)) : 20;

                var serieHora = new List<PontoFaturamento>(horaFim - horaInicio + 1);
                for (int hora = horaInicio; hora <= horaFim; hora++)
                {
                    porHora.TryGetValue(hora, out var acumulado);
                    var chave = hora.ToString("00", CultureInfo.InvariantCulture);
                    serieHora.Add(new PontoFaturamento(chave, $"{chave}h", acumulado.Valor, acumulado.Qtd));
                }

                return ("hora", serieHora);
            }

            if (periodo == PeriodoFaturamento.Ano || totalDias > DiasMaximosGranularidadeDiaria)
            {
                var porMes = pagas
                    .GroupBy(x => (x.Local.Year, x.Local.Month))
                    .ToDictionary(g => g.Key, g => (Valor: g.Sum(x => x.Consulta.Valor), Qtd: g.Count()));

                var serieMes = new List<PontoFaturamento>();
                var cursor = new DateOnly(inicioLocal.Year, inicioLocal.Month, 1);
                var limite = new DateOnly(fimLocal.Year, fimLocal.Month, 1);
                var exibirAno = inicioLocal.Year != fimLocal.Year || periodo == PeriodoFaturamento.Personalizado;

                while (cursor <= limite)
                {
                    porMes.TryGetValue((cursor.Year, cursor.Month), out var acumulado);
                    var chave = cursor.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                    var mesCurto = MesesCurtos[cursor.Month - 1];
                    var rotulo = exibirAno
                        ? $"{mesCurto}/{cursor.Year % 100:00}"
                        : mesCurto;

                    serieMes.Add(new PontoFaturamento(chave, rotulo, acumulado.Valor, acumulado.Qtd));
                    cursor = cursor.AddMonths(1);
                }

                return ("mes", serieMes);
            }

            var porDia = pagas
                .GroupBy(x => DateOnly.FromDateTime(x.Local))
                .ToDictionary(g => g.Key, g => (Valor: g.Sum(x => x.Consulta.Valor), Qtd: g.Count()));

            var serieDia = new List<PontoFaturamento>(totalDias);
            for (var dia = inicioLocal; dia <= fimLocal; dia = dia.AddDays(1))
            {
                porDia.TryGetValue(dia, out var acumulado);
                var chave = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var rotulo = periodo switch
                {
                    PeriodoFaturamento.Semana => DiasSemanaCurtos[(int)dia.DayOfWeek],
                    PeriodoFaturamento.Mes => dia.Day.ToString("00", CultureInfo.InvariantCulture),
                    _ => dia.ToString("dd/MM", CultureInfo.InvariantCulture)
                };

                serieDia.Add(new PontoFaturamento(chave, rotulo, acumulado.Valor, acumulado.Qtd));
            }

            return ("dia", serieDia);
        }

        private static DateTime ConverterInicioDiaParaUtc(DateOnly dataLocal, TimeZoneInfo fuso)
        {
            var local = DateTime.SpecifyKind(dataLocal.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
            return TimeZoneInfo.ConvertTimeToUtc(local, fuso);
        }
    }
}
