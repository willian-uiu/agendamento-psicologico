using System.Security.Claims;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Domain.Exceptions;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Repositories;
using AgendamentoPsicologico.Api.Controllers;
using AgendamentoPsicologico.Api.Extensions;
using AgendamentoPsicologico.Pagamentos.Application.DTOs;
using AgendamentoPsicologico.Pagamentos.Application.Interfaces;
using AgendamentoPsicologico.Pagamentos.Application.UseCases;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using static AgendamentoPsicologico.Tests.Integracao.ConsultasHelper;

namespace AgendamentoPsicologico.Tests.Integracao
{
    [Collection(PostgresCollection.Nome)]
    public class PagamentoCartaoIntegracaoTests
    {
        private readonly PostgresFixture _banco;
        private readonly Guid _psicologoId = Guid.NewGuid();

        public PagamentoCartaoIntegracaoTests(PostgresFixture banco)
        {
            _banco = banco;
        }

        [Fact]
        public async Task PagarComCartao_aprovado_confirma_consulta_imediatamente_e_webhook_posterior_e_idempotente()
        {
            var sub = $"google-sub-{Guid.NewGuid():N}";
            var pacienteId = ObterPacienteIdDoSub(sub);
            await InserirPacienteAsync(pacienteId, "52998224725");

            var consulta = await InserirAsync(_banco, new Consulta(
                pacienteId, "Maria Silva", "maria@teste.local", _psicologoId, Amanha(), 180m, 50));

            var gateway = new FakeGatewayPagamento
            {
                RespostaCartao = req => new PagarCartaoResponse(
                    ResultadoPagamentoCartao.Aprovado, "ORD-CARD-1", "processed", "accredited", "Aprovado", req.Valor, "BRL", req.Parcelas),
                RespostaConsulta = _ => new StatusPagamento(true, consulta.Id.ToString(), 180m, "BRL", "credit_card", 3)
            };

            await using (var ctx = _banco.CriarContexto())
            {
                var ctrl = CriarController(ctx, gateway, sub);
                var result = await ctrl.PagarComCartao(new PagamentosController.FrontendCartaoRequest(
                    consulta.Id, null, "tok_ok", "visa", 3, "310", null, null));

                Assert.IsType<OkObjectResult>(result);
                Assert.Single(gateway.CartaoRequests);
                Assert.Equal(180m, gateway.CartaoRequests[0].Valor);
                Assert.Equal("52998224725", gateway.CartaoRequests[0].CpfPagador); // fallback automático do CPF do paciente
            }

            var atualizada = await RecarregarAsync(_banco, consulta.Id);
            Assert.Equal(StatusConsulta.Confirmada, atualizada.Status);
            Assert.Equal(FormaPagamento.CartaoCredito, atualizada.FormaPagamento);
            Assert.Equal(3, atualizada.Parcelas);
            Assert.NotNull(atualizada.PagoEm);
            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);

            // Webhook duplicado chegando depois não duplica tarefas
            await using (var ctx = _banco.CriarContexto())
            {
                var confirmacao = new ConfirmarPagamentoUseCase(
                    new ConsultaRepository(ctx), new TarefaRepository(ctx), new PendenciaRepository(ctx), new UnitOfWork(ctx));
                var res = await confirmacao.ExecutarAsync(consulta.Id, 180m, "BRL", FormaPagamento.CartaoCredito, 3);
                Assert.Equal(ResultadoConfirmacao.JaProcessada, res);
            }
            Assert.Equal(2, (await TarefasAsync(_banco, consulta.Id)).Count);
        }

        [Fact]
        public async Task PagarComCartao_pacote_confirma_todas_sessoes_atomicamente_com_valor_real_do_banco()
        {
            var sub = $"google-sub-{Guid.NewGuid():N}";
            var pacienteId = ObterPacienteIdDoSub(sub);
            await InserirPacienteAsync(pacienteId, "52998224725");

            var pacoteId = Guid.NewGuid();
            var c1 = await InserirAsync(_banco, new Consulta(pacienteId, "Joao", "j@t.local", _psicologoId, Amanha(), 135m, 50, pacoteId, 10m));
            var c2 = await InserirAsync(_banco, new Consulta(pacienteId, "Joao", "j@t.local", _psicologoId, Amanha().AddDays(7), 135m, 50, pacoteId, 10m));

            var gateway = new FakeGatewayPagamento
            {
                RespostaCartao = req => new PagarCartaoResponse(
                    ResultadoPagamentoCartao.Aprovado, "ORD-PKG", "processed", "accredited", "Aprovado", req.Valor, "BRL", req.Parcelas)
            };

            await using (var ctx = _banco.CriarContexto())
            {
                var ctrl = CriarController(ctx, gateway, sub);
                var result = await ctrl.PagarComCartao(new PagamentosController.FrontendCartaoRequest(
                    null, pacoteId, "tok_pkg", "master", 4, null, "joao@teste.local", "52998224725"));

                Assert.IsType<OkObjectResult>(result);
                Assert.Equal(270m, gateway.CartaoRequests[0].Valor);
            }

            foreach (var id in new[] { c1.Id, c2.Id })
            {
                var item = await RecarregarAsync(_banco, id);
                Assert.Equal(StatusConsulta.Confirmada, item.Status);
                Assert.Equal(FormaPagamento.CartaoCredito, item.FormaPagamento);
                Assert.Equal(4, item.Parcelas);
            }
        }

        [Fact]
        public async Task PagarComCartao_recusado_mantem_reserva_pendente_e_permite_retentar_ou_trocar_para_pix()
        {
            var sub = $"google-sub-{Guid.NewGuid():N}";
            var pacienteId = ObterPacienteIdDoSub(sub);
            await InserirPacienteAsync(pacienteId, "52998224725");

            var consulta = await InserirAsync(_banco, new Consulta(
                pacienteId, "Carla", "carla@teste.local", _psicologoId, Amanha(), 150m, 50));

            var tentativa = 0;
            var gateway = new FakeGatewayPagamento
            {
                RespostaCartao = req =>
                {
                    tentativa++;
                    return tentativa == 1
                        ? new PagarCartaoResponse(ResultadoPagamentoCartao.Recusado, "ORD-FAIL", "failed", "cc_rejected_insufficient_amount", "Saldo insuficiente.")
                        : new PagarCartaoResponse(ResultadoPagamentoCartao.EmAnalise, "ORD-REV", "processing", "in_process", "Em análise.");
                }
            };

            await using (var ctx = _banco.CriarContexto())
            {
                var ctrl = CriarController(ctx, gateway, sub);

                // 1ª tentativa: recusada (422) -> consulta continua Pendente
                var r1 = await ctrl.PagarComCartao(new PagamentosController.FrontendCartaoRequest(
                    consulta.Id, null, "tok_1", "visa", 1, null, null, null));
                Assert.IsType<UnprocessableEntityObjectResult>(r1);
                Assert.Equal(StatusConsulta.Pendente, (await RecarregarAsync(_banco, consulta.Id)).Status);

                // 2ª tentativa com outro cartão: gera TentativaId diferente -> entra em análise (202)
                var r2 = await ctrl.PagarComCartao(new PagamentosController.FrontendCartaoRequest(
                    consulta.Id, null, "tok_2", "master", 2, null, null, null));
                Assert.IsType<AcceptedResult>(r2);
                Assert.Equal(2, gateway.CartaoRequests.Count);
                Assert.NotEqual(gateway.CartaoRequests[0].TentativaId, gateway.CartaoRequests[1].TentativaId);

                // Paciente ainda pode gerar Pix enquanto Pendente
                var rPix = await ctrl.GerarPix(new PagamentosController.FrontendPixRequest(consulta.Id, null));
                Assert.IsType<OkObjectResult>(rPix);
            }
        }

        [Fact]
        public async Task PagarComCartao_bloqueia_consulta_de_outro_paciente_e_consulta_expirada()
        {
            var subDono = $"google-sub-{Guid.NewGuid():N}";
            var subOutro = $"google-sub-{Guid.NewGuid():N}";
            var donoId = ObterPacienteIdDoSub(subDono);
            var outroId = ObterPacienteIdDoSub(subOutro);
            await InserirPacienteAsync(donoId, "52998224725");
            await InserirPacienteAsync(outroId, "11144477735");

            var consulta = await InserirAsync(_banco, new Consulta(
                donoId, "Dono", "d@t.local", _psicologoId, Amanha(), 150m, 50));
            var expirada = await InserirAsync(_banco, new Consulta(
                donoId, "Dono", "d@t.local", _psicologoId, Amanha().AddHours(3), 150m, 50,
                expiraEm: DateTime.UtcNow.AddMinutes(-5)));

            var gateway = new FakeGatewayPagamento();
            await using var ctx = _banco.CriarContexto();

            // Outro paciente recebe 404
            var ctrlOutro = CriarController(ctx, gateway, subOutro);
            var resOutro = await ctrlOutro.PagarComCartao(new PagamentosController.FrontendCartaoRequest(
                consulta.Id, null, "tok", "visa", 1, null, null, null));
            Assert.IsType<NotFoundObjectResult>(resOutro);

            // Expirada falha com DomainValidationException
            var ctrlDono = CriarController(ctx, gateway, subDono);
            await Assert.ThrowsAsync<DomainValidationException>(() => ctrlDono.PagarComCartao(
                new PagamentosController.FrontendCartaoRequest(expirada.Id, null, "tok", "visa", 1, null, null, null)));

            Assert.Empty(gateway.CartaoRequests);
        }

        private async Task InserirPacienteAsync(Guid pacienteId, string cpf)
        {
            await using var ctx = _banco.CriarContexto();
            ctx.Pacientes.Add(new Paciente(
                pacienteId, "Paciente", "p@t.local", cpf, "83999999999",
                new DateTime(1995, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                "58000-000", "Rua Teste, 10", "Contato", "83988888888", true, 150m, 50));
            await ctx.SaveChangesAsync();
        }

        private static Guid ObterPacienteIdDoSub(string sub)
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, sub)], "Test");
            return new ClaimsPrincipal(identity).ObterPacienteId()!.Value;
        }

        private static PagamentosController CriarController(ApplicationDbContext ctx, IGatewayPagamento gateway, string sub)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["MercadoPago:WebhookSecret"] = "segredo-teste" })
                .Build();
            var validador = new ValidadorAssinaturaMercadoPago(config, TimeProvider.System);
            var ctrl = new PagamentosController(
                validador,
                new ConsultarPagamentoUseCase(gateway),
                new GerarCobrancaPixUseCase(gateway),
                new PagarComCartaoUseCase(gateway),
                new ConfirmarPagamentoUseCase(new ConsultaRepository(ctx), new TarefaRepository(ctx), new PendenciaRepository(ctx), new UnitOfWork(ctx)),
                new ConsultaRepository(ctx),
                new PacienteRepository(ctx),
                NullLogger<PagamentosController>.Instance);

            ctrl.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, sub)], "Test"))
                }
            };
            return ctrl;
        }

        private sealed class FakeGatewayPagamento : IGatewayPagamento
        {
            public List<PagarCartaoRequest> CartaoRequests { get; } = [];
            public Func<PagarCartaoRequest, PagarCartaoResponse>? RespostaCartao { get; set; }
            public Func<string, StatusPagamento>? RespostaConsulta { get; set; }

            public Task<GerarPixResponse> GerarPixAsync(GerarPixRequest request) =>
                Task.FromResult(new GerarPixResponse("pix-copia", "base64", "ORD-PIX"));

            public Task<PagarCartaoResponse> PagarComCartaoAsync(PagarCartaoRequest request)
            {
                CartaoRequests.Add(request);
                return Task.FromResult(RespostaCartao!(request));
            }

            public Task<StatusPagamento> ConsultarStatusAsync(string pagamentoId) =>
                Task.FromResult(RespostaConsulta?.Invoke(pagamentoId) ?? new StatusPagamento(false, string.Empty));
        }
    }
}
