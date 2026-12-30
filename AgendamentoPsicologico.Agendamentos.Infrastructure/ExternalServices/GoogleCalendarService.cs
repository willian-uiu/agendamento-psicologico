using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.ExternalServices
{
    // A classe agora implementa a nova interface para listagem de horários
    public class GoogleCalendarService : IAgendaPsicologoService, ICalendarService
    {
        private readonly IConfiguration _configuration;
        private readonly AgendaOptions _agenda;
        private readonly PsicologoAtual _psicologoAtual;
        private readonly ILogger<GoogleCalendarService> _logger;

        public GoogleCalendarService(IConfiguration configuration, AgendaOptions agenda, PsicologoAtual psicologoAtual, ILogger<GoogleCalendarService> logger)
        {
            _configuration = configuration;
            _agenda = agenda;
            _psicologoAtual = psicologoAtual;
            _logger = logger;
        }

        private static GoogleCredential CriarCredencial(string credentialsJson, string escopo) =>
            CredentialFactory.FromJson<ServiceAccountCredential>(credentialsJson)
                .ToGoogleCredential()
                .CreateScoped(escopo);

        // --- 1. MÉTODO NOVO: Buscar Disponibilidade (Free/Busy) ---
        public async Task<IEnumerable<DateTime>> ObterHorariosDisponiveisAsync(
            Guid psicologoId,
            DateTime inicio,
            DateTime fim,
            int duracaoMinutos,
            (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null)
        {
            // O ideal é configurar uma Service Account do Google no seu Kubernetes Secrets / appsettings
            var credentialsJson = _configuration["GoogleCalendar:ServiceAccountJson"]; 
            
            if (string.IsNullOrEmpty(credentialsJson))
            {
                throw new InvalidOperationException("[Google Calendar API] A chave 'GoogleCalendar:ServiceAccountJson' não foi encontrada nas configurações. Não é possível consultar a disponibilidade real do psicólogo.");
            }

            // Autenticação oficial com o SDK (restringe ao tipo ServiceAccountCredential)
            var credential = CriarCredencial(credentialsJson, CalendarService.Scope.CalendarReadonly);

            var servico = new CalendarService(new BaseClientService.Initializer()
            {
                HttpClientInitializer = credential,
                ApplicationName = "AgendamentoPsicologico"
            });

            // Expediente e agendas vêm do cadastro do psicólogo:
            // - EmailAgenda: agenda dedicada das consultas (onde o sistema cria os eventos)
            // - EmailLogin: agenda principal do psicólogo (onde caem compromissos pessoais e a "Página de agendamento" do Google)
            var psicologo = await _psicologoAtual.ObterAsync();
            var calendariosParaConsultar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(psicologo.EmailAgenda))
                calendariosParaConsultar.Add(psicologo.EmailAgenda.Trim());
            if (!string.IsNullOrWhiteSpace(psicologo.EmailLogin))
                calendariosParaConsultar.Add(psicologo.EmailLogin.Trim());

            foreach (var extra in _configuration.GetSection("Agenda:CalendariosBloqueio").Get<string[]>() ?? [])
            {
                if (!string.IsNullOrWhiteSpace(extra))
                    calendariosParaConsultar.Add(extra.Trim());
            }

            // Monta a requisição Free/Busy consultando todas as agendas relevantes de uma só vez
            var request = new FreeBusyRequest
            {
                TimeMinDateTimeOffset = inicio,
                // Slots são gerados para o dia inteiro de 'fim'; amplia a consulta para cobrir todos
                TimeMaxDateTimeOffset = fim.AddDays(1),
                TimeZone = _agenda.TimeZone,
                Items = calendariosParaConsultar.Select(id => new FreeBusyRequestItem { Id = id }).ToList()
            };

            // Dispara a requisição para a nuvem do Google
            var response = await servico.Freebusy.Query(request).ExecuteAsync();
            var bloqueios = new List<TimePeriod>();

            foreach (var (calendarioId, dadosAgenda) in response.Calendars)
            {
                if (dadosAgenda.Errors is { Count: > 0 })
                {
                    var motivos = string.Join(", ", dadosAgenda.Errors.Select(e => $"{e.Domain}:{e.Reason}"));
                    _logger.LogWarning(
                        "[Google Calendar API] Não foi possível ler bloqueios (Free/Busy) da agenda '{CalendarioId}': {Motivos}. Verifique se a agenda foi compartilhada com a conta de serviço.",
                        calendarioId, motivos);
                    continue;
                }

                if (dadosAgenda.Busy is { Count: > 0 })
                    bloqueios.AddRange(dadosAgenda.Busy);
            }

            // Em reagendamentos, subtrai o intervalo do evento antigo da própria consulta dos blocos ocupados
            // (inclusive quando o Google funde eventos adjacentes em um único TimePeriod).
            if (intervaloIgnorar is { } ignorar)
                bloqueios = SubtrairIntervalo(bloqueios, ignorar.Inicio, ignorar.Fim);

            // Subtrai os bloqueios de todas as agendas do Google do horário de expediente
            return CalcularHorariosLivres(psicologo, inicio, fim, TimeSpan.FromMinutes(duracaoMinutos), bloqueios);
        }

        public async Task<IReadOnlyList<EventoAgenda>> ObterEventosAsync(DateTime inicioUtc, DateTime fimUtc)
        {
            var credentialsJson = _configuration["GoogleCalendar:ServiceAccountJson"];
            if (string.IsNullOrEmpty(credentialsJson))
                throw new InvalidOperationException("Chave do Google Calendar não configurada.");

            var credential = CriarCredencial(credentialsJson, CalendarService.Scope.CalendarReadonly);
            var servico = new CalendarService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = "AgendamentoPsicologico"
            });

            var request = servico.Events.List((await _psicologoAtual.ObterAsync()).EmailAgenda);
            request.TimeMinDateTimeOffset = inicioUtc;
            request.TimeMaxDateTimeOffset = fimUtc;
            request.SingleEvents = true;
            request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
            request.MaxResults = 50;

            var eventos = await request.ExecuteAsync();
            return (eventos.Items ?? new List<Event>())
                .Select(e => new EventoAgenda(
                    e.Id,
                    // Sem permissão de leitura dos detalhes, o Google devolve só "ocupado" (sem título)
                    string.IsNullOrWhiteSpace(e.Summary) ? "(sem título)" : e.Summary,
                    e.Start?.DateTimeDateTimeOffset?.UtcDateTime,
                    e.End?.DateTimeDateTimeOffset?.UtcDateTime,
                    e.Start?.DateTimeDateTimeOffset == null,
                    e.HangoutLink))
                .ToList();
        }

        // --- 2. O SEU MÉTODO EXISTENTE (Agora com integração real) ---
        public async Task CriarEventoAsync(Consulta consulta)
        {
            var credentialsJson = _configuration["GoogleCalendar:ServiceAccountJson"]; 
            if (string.IsNullOrEmpty(credentialsJson))
                throw new InvalidOperationException("Chave do Google Calendar não configurada.");

            // Atenção: Escopo 'CalendarEvents' é necessário para escrita (criar evento)
            var credential = CriarCredencial(credentialsJson, CalendarService.Scope.CalendarEvents);

            var servico = new CalendarService(new BaseClientService.Initializer()
            {
                HttpClientInitializer = credential,
                ApplicationName = "AgendamentoPsicologico"
            });

            var emailPsicologo = (await _psicologoAtual.ObterAsync()).EmailAgenda;

            var novoEvento = new Event
            {
                // Id determinístico (hex é válido no base32hex exigido pelo Google): se a fila reexecutar
                // a tarefa depois de o evento já ter sido criado, o Google responde 409 em vez de duplicar
                Id = consulta.Id.ToString("N"),
                Summary = $"Consulta Psicológica",
                Description = $"Consulta agendada automaticamente via sistema.\nPaciente: {consulta.NomePaciente}\nID da Consulta: {consulta.Id}",
                Start = new EventDateTime
                {
                    DateTime = consulta.DataHora,
                    TimeZone = "America/Sao_Paulo"
                },
                End = new EventDateTime
                {
                    DateTime = consulta.DataFim,
                    TimeZone = "America/Sao_Paulo"
                }
            };
            // AVISO: Contas de Serviço (Service Accounts) normais do Google NÃO TÊM PERMISSÃO 
            // para convidar pessoas (adicionar Attendees) por questões de segurança (anti-spam), 
            // a menos que você tenha o Google Workspace Empresarial e ative a "Domain-Wide Delegation".
            // Portanto, o evento será criado na agenda do psicólogo, mas o paciente será avisado 
            // pelo nosso próprio serviço de e-mail (IEmailService).

            try
            {
                var request = servico.Events.Insert(novoEvento, emailPsicologo);
                // request.SendUpdates = EventsResource.InsertRequest.SendUpdatesEnum.All; // Removido por causa da restrição
                await request.ExecuteAsync();
                _logger.LogInformation("[Google Calendar API] Evento criado para a consulta {ConsultaId} em {DataHora}.", consulta.Id, consulta.DataHora);
            }
            catch (Google.GoogleApiException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.Conflict)
            {
                // Evento desta consulta já existe (execução anterior da fila): nada a fazer
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Google Calendar API] Erro ao criar evento para a consulta {ConsultaId}.", consulta.Id);
                throw;
            }
        }

        public async Task AtualizarEventoAsync(Consulta consulta)
        {
            var credentialsJson = _configuration["GoogleCalendar:ServiceAccountJson"];
            if (string.IsNullOrEmpty(credentialsJson))
                throw new InvalidOperationException("Chave do Google Calendar não configurada.");

            var credential = CriarCredencial(credentialsJson, CalendarService.Scope.CalendarEvents);
            var servico = new CalendarService(new BaseClientService.Initializer()
            {
                HttpClientInitializer = credential,
                ApplicationName = "AgendamentoPsicologico"
            });

            var emailPsicologo = (await _psicologoAtual.ObterAsync()).EmailAgenda;
            var eventId = consulta.Id.ToString("N");

            var patch = new Event
            {
                Summary = "Consulta Psicológica",
                Description = $"Consulta reagendada automaticamente via sistema.\nPaciente: {consulta.NomePaciente}\nID da Consulta: {consulta.Id}",
                Start = new EventDateTime
                {
                    DateTimeDateTimeOffset = new DateTimeOffset(DateTime.SpecifyKind(consulta.DataHora, DateTimeKind.Utc)),
                    TimeZone = "America/Sao_Paulo"
                },
                End = new EventDateTime
                {
                    DateTimeDateTimeOffset = new DateTimeOffset(DateTime.SpecifyKind(consulta.DataFim, DateTimeKind.Utc)),
                    TimeZone = "America/Sao_Paulo"
                }
            };

            try
            {
                await servico.Events.Patch(patch, emailPsicologo, eventId).ExecuteAsync();
                _logger.LogInformation("[Google Calendar API] Evento atualizado para a consulta reagendada {ConsultaId} em {DataHora}.", consulta.Id, consulta.DataHora);
            }
            catch (Google.GoogleApiException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Evento ainda não tinha sido criado (ex.: reagendamento logo após o pagamento antes da fila criar)
                await CriarEventoAsync(consulta);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Google Calendar API] Erro ao atualizar evento da consulta {ConsultaId}.", consulta.Id);
                throw;
            }
        }

        public async Task RemoverEventoAsync(Consulta consulta)
        {
            var credentialsJson = _configuration["GoogleCalendar:ServiceAccountJson"];
            if (string.IsNullOrEmpty(credentialsJson))
                throw new InvalidOperationException("Chave do Google Calendar não configurada.");

            var credential = CriarCredencial(credentialsJson, CalendarService.Scope.CalendarEvents);
            var servico = new CalendarService(new BaseClientService.Initializer()
            {
                HttpClientInitializer = credential,
                ApplicationName = "AgendamentoPsicologico"
            });

            var emailPsicologo = (await _psicologoAtual.ObterAsync()).EmailAgenda;
            var eventId = consulta.Id.ToString("N");

            try
            {
                await servico.Events.Delete(emailPsicologo, eventId).ExecuteAsync();
                _logger.LogInformation("[Google Calendar API] Evento removido para a consulta cancelada {ConsultaId}.", consulta.Id);
            }
            catch (Google.GoogleApiException ex) when (ex.HttpStatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone)
            {
                // Evento já não existe (idempotência em reexecuções da fila)
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Google Calendar API] Erro ao remover evento da consulta {ConsultaId}.", consulta.Id);
                throw;
            }
        }

        // --- MÉTODOS AUXILIARES ---
        public static List<TimePeriod> SubtrairIntervalo(IList<TimePeriod> bloqueios, DateTime ignorarInicioUtc, DateTime ignorarFimUtc)
        {
            var igInicio = new DateTimeOffset(DateTime.SpecifyKind(ignorarInicioUtc, DateTimeKind.Utc));
            var igFim = new DateTimeOffset(DateTime.SpecifyKind(ignorarFimUtc, DateTimeKind.Utc));
            var resultado = new List<TimePeriod>(bloqueios.Count);

            foreach (var b in bloqueios)
            {
                if (b.StartDateTimeOffset is not { } bInicio || b.EndDateTimeOffset is not { } bFim)
                {
                    resultado.Add(b);
                    continue;
                }

                // Sem sobreposição: mantém intacto
                if (bFim <= igInicio || bInicio >= igFim)
                {
                    resultado.Add(b);
                    continue;
                }

                // Sobra antes do intervalo ignorado
                if (bInicio < igInicio)
                    resultado.Add(new TimePeriod { StartDateTimeOffset = bInicio, EndDateTimeOffset = igInicio });

                // Sobra depois do intervalo ignorado
                if (bFim > igFim)
                    resultado.Add(new TimePeriod { StartDateTimeOffset = igFim, EndDateTimeOffset = bFim });
            }

            return resultado;
        }

        private IEnumerable<DateTime> CalcularHorariosLivres(Psicologo psicologo, DateTime inicio, DateTime fim, TimeSpan duracaoConsulta, IList<TimePeriod> bloqueiosGoogle)
        {
            var horariosLivres = new List<DateTime>();
            var passo = TimeSpan.FromMinutes(_agenda.IntervaloInicioMinutos);

            // O expediente é definido no horário local do consultório; os slots saem em UTC
            var fuso = _agenda.ObterFusoHorario();
            var inicioLocal = TimeZoneInfo.ConvertTimeFromUtc(inicio, fuso);
            var fimLocal = TimeZoneInfo.ConvertTimeFromUtc(fim, fuso);

            // Percorre todos os dias do período solicitado
            for (var dia = inicioLocal.Date; dia <= fimLocal.Date; dia = dia.AddDays(1))
            {
                foreach (var janela in psicologo.ObterJanelas(dia.DayOfWeek))
                {
                    // A sessão inteira precisa terminar dentro da janela
                    for (var hora = janela.Inicio.ToTimeSpan(); hora + duracaoConsulta <= janela.Fim.ToTimeSpan(); hora += passo)
                    {
                        var horarioAvaliado = TimeZoneInfo.ConvertTimeToUtc(
                            DateTime.SpecifyKind(dia.Add(hora), DateTimeKind.Unspecified), fuso);

                        // Não lista horários no passado
                        if (horarioAvaliado <= DateTime.UtcNow) continue;

                        // Checa se o horário avaliado sobrepõe com algum bloqueio vindo do Google Agenda
                        var conflito = bloqueiosGoogle?.Any(bloqueio =>
                            bloqueio.StartDateTimeOffset < horarioAvaliado.Add(duracaoConsulta) &&
                            bloqueio.EndDateTimeOffset > horarioAvaliado) ?? false;

                        if (!conflito)
                        {
                            horariosLivres.Add(horarioAvaliado);
                        }
                    }
                }
            }

            return horariosLivres;
        }
    }
}