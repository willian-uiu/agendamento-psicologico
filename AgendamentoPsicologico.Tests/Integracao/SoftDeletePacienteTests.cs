using AgendamentoPsicologico.Agendamentos.Application;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.ReadModels;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class SoftDeletePacienteTests
    {
        private readonly PostgresFixture _banco;
        private static readonly AgendaOptions AgendaPadrao = new() { TimeZone = "America/Sao_Paulo" };

        public SoftDeletePacienteTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        private static Paciente CriarPaciente(Guid? id = null, string nome = "Paciente SoftDelete", int duracao = 50) =>
            new(
                id ?? Guid.NewGuid(),
                nome,
                $"paciente-{Guid.NewGuid():N}@teste.local",
                "52998224725",
                "(11) 99999-8888",
                new DateTime(1995, 5, 15, 0, 0, 0, DateTimeKind.Utc),
                "01001-000",
                "Praça da Sé, 100, Sé, São Paulo - SP",
                "Contato Emergencia",
                "(11) 98888-7777",
                aceiteTermos: true,
                valorSessao: 150m,
                duracaoMinutos: duracao);

        [Fact]
        public async Task Excluir_paciente_cancela_pendentes_e_oculta_das_listagens_padrao_recentes_e_contagem()
        {
            var psicologoId = Guid.NewGuid();
            var paciente = CriarPaciente(nome: "Ana Excluida", duracao: 90);

            await using (var context = _banco.CriarContexto())
            {
                context.Pacientes.Add(paciente);
                await context.SaveChangesAsync();
            }

            // Reserva pendente futura + consulta confirmada passada (não bloqueia exclusão)
            var pendente = await InserirAsync(_banco, new Consulta(paciente.Id, paciente.Nome, paciente.Email, psicologoId, Amanha(10), 150m, 90));
            var passada = await InserirAsync(_banco, new Consulta(paciente.Id, paciente.Nome, paciente.Email, psicologoId, DateTime.UtcNow.AddSeconds(2), 150m, 90), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });
            await Task.Delay(2100); // Garante que 'passada' está no passado

            await using (var context = _banco.CriarContexto())
            {
                var useCase = new ExcluirPacienteUseCase(new PacienteRepository(context), new ConsultaRepository(context));
                var res = await useCase.ExecutarAsync(paciente.Id, "psicologa@teste.local");

                Assert.True(res.Encontrado);
                Assert.Equal(1, res.PendentesCanceladas);
            }

            // Pendente foi cancelada; passada permaneceu confirmada
            Assert.Equal(StatusConsulta.Cancelada, (await RecarregarAsync(_banco, pendente.Id)).Status);
            Assert.Equal(StatusConsulta.Confirmada, (await RecarregarAsync(_banco, passada.Id)).Status);

            await using (var context = _banco.CriarContexto())
            {
                var pacienteRepo = new PacienteRepository(context);
                var consultaRepo = new ConsultaRepository(context);

                // Query Filter oculta por padrão
                Assert.Null(await pacienteRepo.ObterPorIdAsync(paciente.Id));

                // Listagem padrão (Todos) não retorna o excluído
                var todos = await new ListarPacientesUseCase(pacienteRepo)
                    .ExecutarAsync(new FiltroPacientes(paciente.Email, null, FiltroStatusPaciente.Todos, 1, 20));
                Assert.Empty(todos.Itens);

                // Filtro Excluídos retorna o paciente arquivado
                var excluidos = await new ListarPacientesUseCase(pacienteRepo)
                    .ExecutarAsync(new FiltroPacientes(paciente.Email, null, FiltroStatusPaciente.Excluidos, 1, 20));
                var item = Assert.Single(excluidos.Itens);
                Assert.Equal(paciente.Id, item.Id);
                Assert.NotNull(item.ExcluidoEm);

                // Pacientes Recentes também não vaza excluídos
                var recentes = await new ObterPacientesRecentesUseCase(consultaRepo, pacienteRepo).ExecutarAsync(psicologoId);
                Assert.DoesNotContain(recentes, r => r.PacienteId == paciente.Id);
            }
        }

        [Fact]
        public async Task Excluir_paciente_com_consulta_paga_futura_e_bloqueado()
        {
            var psicologoId = Guid.NewGuid();
            var paciente = CriarPaciente(nome: "Bruno Sessao Futura");

            await using (var context = _banco.CriarContexto())
            {
                context.Pacientes.Add(paciente);
                await context.SaveChangesAsync();
            }

            await InserirAsync(_banco, new Consulta(paciente.Id, paciente.Nome, paciente.Email, psicologoId, Amanha(14), 150m, 50), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });

            await using (var context = _banco.CriarContexto())
            {
                var useCase = new ExcluirPacienteUseCase(new PacienteRepository(context), new ConsultaRepository(context));
                var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
                    useCase.ExecutarAsync(paciente.Id, "psicologa@teste.local"));

                Assert.Contains("consultas pagas ou confirmadas futuras", ex.Message);
            }

            await using (var context = _banco.CriarContexto())
            {
                var salvo = await new PacienteRepository(context).ObterPorIdAsync(paciente.Id);
                Assert.NotNull(salvo);
                Assert.False(salvo.EstaExcluido);
            }
        }

        [Fact]
        public async Task Faturamento_receita_saude_preserva_nome_e_cpf_de_paciente_excluido()
        {
            var psicologoId = Guid.NewGuid();
            var paciente = CriarPaciente(nome: "Carla Fiscal");

            await using (var context = _banco.CriarContexto())
            {
                context.Pacientes.Add(paciente);
                await context.SaveChangesAsync();
            }

            var consulta = await InserirAsync(_banco, new Consulta(paciente.Id, paciente.Nome, paciente.Email, psicologoId, DateTime.UtcNow.AddSeconds(1), 200m, 50), c =>
            {
                c.RegistrarPagamento();
                c.ConfirmarAgendamento();
            });
            await Task.Delay(1200);

            await using (var context = _banco.CriarContexto())
            {
                await new ExcluirPacienteUseCase(new PacienteRepository(context), new ConsultaRepository(context))
                    .ExecutarAsync(paciente.Id, "psicologa@teste.local");
            }

            await using (var context = _banco.CriarContexto())
            {
                var fat = await new ObterFaturamentoUseCase(
                    new ConsultaRepository(context),
                    new PacienteRepository(context),
                    AgendaPadrao).ExecutarAsync(psicologoId, PeriodoFaturamento.Mes);

                var detalhe = Assert.Single(fat.Detalhes, d => d.ConsultaId == consulta.Id);
                Assert.Equal("Carla Fiscal", detalhe.NomeCompleto);
                Assert.Equal("529.982.247-25", detalhe.Cpf);
                Assert.Equal(200m, detalhe.Valor);
            }
        }

        [Fact]
        public async Task Paciente_excluido_preserva_prontuario_bloqueia_evolucao_e_re_agendamento_e_permite_restaurar()
        {
            var psicologoId = Guid.NewGuid();
            var agendaOpcoes = new AgendaOptions { PsicologoId = psicologoId, TimeZone = "America/Sao_Paulo" };
            var paciente = CriarPaciente(nome: "Diego Prontuario");

            await using (var context = _banco.CriarContexto())
            {
                context.Psicologos.Add(new Psicologo(psicologoId, "psicologa@teste.local", "agenda@teste.local"));
                context.Pacientes.Add(paciente);
                await context.SaveChangesAsync();
            }

            // Registra evolução antes da exclusão
            await using (var context = _banco.CriarContexto())
            {
                var reg = new RegistrarEvolucaoUseCase(new EvolucaoClinicaRepository(context), new PacienteRepository(context));
                await reg.ExecutarAsync(psicologoId, new RegistrarEvolucaoRequest { PacienteId = paciente.Id, Notas = "Sessão inicial registrada." });
            }

            // Exclui paciente
            await using (var context = _banco.CriarContexto())
            {
                await new ExcluirPacienteUseCase(new PacienteRepository(context), new ConsultaRepository(context))
                    .ExecutarAsync(paciente.Id, "psicologa@teste.local");
            }

            await using (var context = _banco.CriarContexto())
            {
                var pacienteRepo = new PacienteRepository(context);
                var consultaRepo = new ConsultaRepository(context);
                var evolucaoRepo = new EvolucaoClinicaRepository(context);

                // Detalhe continua acessível (CFP 5 anos) com o prontuário intacto
                var detalhe = await new ObterPacienteDetalheUseCase(pacienteRepo, consultaRepo, evolucaoRepo)
                    .ExecutarAsync(paciente.Id, psicologoId);
                Assert.NotNull(detalhe);
                Assert.True(detalhe.Paciente.EstaExcluido);
                Assert.Single(detalhe.Evolucoes);

                // Nova evolução é bloqueada enquanto excluído
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    new RegistrarEvolucaoUseCase(evolucaoRepo, pacienteRepo)
                        .ExecutarAsync(psicologoId, new RegistrarEvolucaoRequest { PacienteId = paciente.Id, Notas = "Tentativa bloqueada" }));

                // Tentativa de agendar pelo paciente (mesmo MD5(sub)) retorna PacienteDesativadoException (403), nunca CadastroIncompletoException (422)
                var agendar = new AgendarConsultaUseCase(
                    consultaRepo,
                    pacienteRepo,
                    new FakeAgendaVazia(),
                    new PsicologoAtual(new PsicologoRepository(context), agendaOpcoes));

                await Assert.ThrowsAsync<PacienteDesativadoException>(() =>
                    agendar.ExecutarAsync(paciente.Id, psicologoId, Amanha(10)));
            }

            // Restaura o paciente
            await using (var context = _banco.CriarContexto())
            {
                var restaurado = await new RestaurarPacienteUseCase(new PacienteRepository(context))
                    .ExecutarAsync(paciente.Id, "psicologa@teste.local");
                Assert.True(restaurado);
            }

            await using (var context = _banco.CriarContexto())
            {
                var pacienteRepo = new PacienteRepository(context);
                var ativo = await pacienteRepo.ObterPorIdAsync(paciente.Id);
                Assert.NotNull(ativo);
                Assert.False(ativo.EstaExcluido);
                Assert.True(ativo.Ativo);

                // Volta a aceitar novas evoluções
                var reg = new RegistrarEvolucaoUseCase(new EvolucaoClinicaRepository(context), pacienteRepo);
                var evo = await reg.ExecutarAsync(psicologoId, new RegistrarEvolucaoRequest { PacienteId = paciente.Id, Notas = "Retomada após restauração." });
                Assert.NotNull(evo);
            }
        }

        private sealed class FakeAgendaVazia : IAgendaPsicologoService
        {
            public Task<IEnumerable<DateTime>> ObterHorariosDisponiveisAsync(
                Guid psicologoId, DateTime inicio, DateTime fim, int duracaoMinutos, (DateTime Inicio, DateTime Fim)? intervaloIgnorar = null) =>
                Task.FromResult<IEnumerable<DateTime>>(Array.Empty<DateTime>());

            public Task<IReadOnlyList<EventoAgenda>> ObterEventosAsync(DateTime inicioUtc, DateTime fimUtc) =>
                Task.FromResult<IReadOnlyList<EventoAgenda>>(Array.Empty<EventoAgenda>());
        }
    }
}
