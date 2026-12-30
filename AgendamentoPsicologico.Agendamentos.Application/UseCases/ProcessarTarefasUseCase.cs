using System;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;

namespace AgendamentoPsicologico.Agendamentos.Application.UseCases
{
    public class ProcessarTarefasUseCase
    {
        private const int LoteMaximo = 20;

        private readonly ITarefaRepository _tarefaRepository;
        private readonly IPendenciaRepository _pendenciaRepository;
        private readonly IConsultaRepository _consultaRepository;
        private readonly ICalendarService _calendarService;
        private readonly IEmailService _emailService;
        private readonly PsicologoAtual _psicologoAtual;
        private readonly IUnitOfWork _unitOfWork;
        private readonly AgendaOptions _agenda;

        public ProcessarTarefasUseCase(
            ITarefaRepository tarefaRepository,
            IPendenciaRepository pendenciaRepository,
            IConsultaRepository consultaRepository,
            ICalendarService calendarService,
            IEmailService emailService,
            PsicologoAtual psicologoAtual,
            IUnitOfWork unitOfWork,
            AgendaOptions agenda)
        {
            _tarefaRepository = tarefaRepository;
            _pendenciaRepository = pendenciaRepository;
            _consultaRepository = consultaRepository;
            _calendarService = calendarService;
            _emailService = emailService;
            _psicologoAtual = psicologoAtual;
            _unitOfWork = unitOfWork;
            _agenda = agenda;
        }

        // Retorna quantas tarefas foram processadas (com sucesso ou falha)
        public async Task<int> ExecutarAsync()
        {
            var tarefas = await _tarefaRepository.ObterProntasAsync(DateTime.UtcNow, LoteMaximo);

            foreach (var tarefa in tarefas)
            {
                try
                {
                    await ExecutarTarefaAsync(tarefa);
                    tarefa.Concluir();
                }
                catch (Exception ex)
                {
                    var esgotou = tarefa.RegistrarFalha(ex.Message);
                    if (esgotou)
                        await AbrirPendenciaPorFalhaAsync(tarefa);
                }

                // Salva tarefa a tarefa para um erro numa não desfazer o resultado das outras
                try
                {
                    await _unitOfWork.SalvarAsync();
                }
                catch (Domain.Exceptions.ConflitoConcorrenciaException)
                {
                    // Alteração simultânea: a tarefa continua pendente e é reprocessada na próxima rodada
                    _unitOfWork.DescartarAlteracoes();
                }
            }

            return tarefas.Count;
        }

        private async Task ExecutarTarefaAsync(Tarefa tarefa)
        {
            var consulta = await _consultaRepository.ObterPorIdAsync(tarefa.ConsultaId)
                ?? throw new InvalidOperationException($"Consulta {tarefa.ConsultaId} não encontrada.");

            switch (tarefa.Tipo)
            {
                case TipoTarefa.CriarEventoAgenda:
                    // Consulta mudou de estado depois de enfileirada (ex.: virou aguardando remarcação): nada a fazer
                    if (consulta.Status == StatusConsulta.Confirmada)
                        await _calendarService.CriarEventoAsync(consulta);
                    break;

                case TipoTarefa.EnviarEmailConfirmacao:
                    if (consulta.Status == StatusConsulta.Confirmada && !string.IsNullOrWhiteSpace(consulta.EmailPaciente))
                        await _emailService.EnviarEmailConfirmacaoAsync(consulta);
                    break;

                case TipoTarefa.EnviarEmailPagamentoSemHorario:
                    if (!string.IsNullOrWhiteSpace(consulta.EmailPaciente))
                        await _emailService.EnviarEmailPagamentoSemHorarioAsync(consulta);
                    break;

                case TipoTarefa.AvisarPsicologoPendencia:
                    await AvisarPsicologoAsync(tarefa, consulta);
                    break;

                case TipoTarefa.RemoverEventoAgenda:
                    if (consulta.Status == StatusConsulta.Cancelada)
                        await _calendarService.RemoverEventoAsync(consulta);
                    break;

                case TipoTarefa.EnviarEmailCancelamento:
                    if (consulta.Status == StatusConsulta.Cancelada && !string.IsNullOrWhiteSpace(consulta.EmailPaciente))
                        await _emailService.EnviarEmailCancelamentoAsync(consulta, estavaPaga: true);
                    break;

                case TipoTarefa.AtualizarEventoAgenda:
                    if (consulta.Status is StatusConsulta.Confirmada or StatusConsulta.Paga)
                        await _calendarService.AtualizarEventoAsync(consulta);
                    break;

                case TipoTarefa.EnviarEmailReagendamento:
                    if (consulta.Status is StatusConsulta.Confirmada or StatusConsulta.Paga && !string.IsNullOrWhiteSpace(consulta.EmailPaciente))
                        await _emailService.EnviarEmailReagendamentoAsync(consulta);
                    break;

                case TipoTarefa.AvisarPsicologoReagendamento:
                    if (consulta.Status is StatusConsulta.Confirmada or StatusConsulta.Paga)
                        await AvisarPsicologoReagendamentoAsync(consulta);
                    break;
            }
        }

        private async Task AvisarPsicologoReagendamentoAsync(Consulta consulta)
        {
            var psicologo = await _psicologoAtual.ObterAsync();
            if (string.IsNullOrWhiteSpace(psicologo.EmailLogin))
                return;

            var fuso = _agenda.ObterFusoHorario();
            var novoHorario = TimeZoneInfo.ConvertTimeFromUtc(consulta.DataHora, fuso).ToString("dd/MM/yyyy HH:mm", Formatacao.PtBr);
            var horarioAnterior = consulta.DataHoraAnterior.HasValue
                ? TimeZoneInfo.ConvertTimeFromUtc(consulta.DataHoraAnterior.Value, fuso).ToString("dd/MM/yyyy HH:mm", Formatacao.PtBr)
                : "não informado";

            await _emailService.EnviarAvisoPsicologoAsync(
                psicologo.EmailLogin,
                $"Consulta reagendada — {consulta.NomePaciente}",
                $"O paciente {consulta.NomePaciente} reagendou uma sessão.\n\nHorário anterior: {horarioAnterior}\nNovo horário: {novoHorario}\nDuração: {consulta.DuracaoMinutos} min\n\nO evento no Google Agenda está sendo atualizado automaticamente.");
        }

        private async Task AvisarPsicologoAsync(Tarefa tarefa, Consulta consulta)
        {
            var psicologo = await _psicologoAtual.ObterAsync();
            if (string.IsNullOrWhiteSpace(psicologo.EmailLogin) || tarefa.PendenciaId is not { } pendenciaId)
                return;

            var pendencia = await _pendenciaRepository.ObterPorIdAsync(pendenciaId);
            if (pendencia == null || !pendencia.Aberta)
                return;

            var dataLocal = TimeZoneInfo.ConvertTimeFromUtc(consulta.DataHora, _agenda.ObterFusoHorario()).ToString("dd/MM/yyyy HH:mm", Formatacao.PtBr);
            await _emailService.EnviarAvisoPsicologoAsync(
                psicologo.EmailLogin,
                $"Pendência no consultório: {RotuloPendencia(pendencia.Tipo)}",
                $"{pendencia.Descricao}\n\nPaciente: {consulta.NomePaciente}\nConsulta: {dataLocal}\n\nAcesse o painel em Pendências para resolver.");
        }

        private async Task AbrirPendenciaPorFalhaAsync(Tarefa tarefa)
        {
            var tipo = tarefa.Tipo switch
            {
                TipoTarefa.CriarEventoAgenda or TipoTarefa.RemoverEventoAgenda or TipoTarefa.AtualizarEventoAgenda => TipoPendencia.FalhaAgendaGoogle,
                TipoTarefa.EnviarEmailConfirmacao or TipoTarefa.EnviarEmailPagamentoSemHorario or TipoTarefa.EnviarEmailCancelamento or TipoTarefa.EnviarEmailReagendamento => TipoPendencia.FalhaEmailPaciente,
                // Falha ao avisar o psicólogo não gera nova pendência (evita laço); a pendência original já está no painel
                _ => (TipoPendencia?)null
            };
            if (tipo is not { } tipoPendencia || await _pendenciaRepository.ExisteAbertaAsync(tarefa.ConsultaId, tipoPendencia))
                return;

            var descricao = tipoPendencia == TipoPendencia.FalhaAgendaGoogle
                ? $"Não foi possível atualizar o evento no Google Agenda após {Tarefa.MaximoTentativas} tentativas. Último erro: {tarefa.UltimoErro}"
                : $"Não foi possível enviar o e-mail ao paciente após {Tarefa.MaximoTentativas} tentativas. Último erro: {tarefa.UltimoErro}";

            var pendencia = new Pendencia(tipoPendencia, tarefa.ConsultaId, descricao);
            _pendenciaRepository.Adicionar(pendencia);
            _tarefaRepository.Adicionar(new Tarefa(TipoTarefa.AvisarPsicologoPendencia, tarefa.ConsultaId, pendencia.Id));
        }

        public static string RotuloPendencia(TipoPendencia tipo) => tipo switch
        {
            TipoPendencia.PagaSemHorario => "pagamento recebido sem horário",
            TipoPendencia.FalhaAgendaGoogle => "falha no Google Agenda",
            TipoPendencia.ConsultaCanceladaPaga => "consulta paga cancelada (verificar estorno)",
            _ => "falha ao enviar e-mail ao paciente"
        };
    }
}
