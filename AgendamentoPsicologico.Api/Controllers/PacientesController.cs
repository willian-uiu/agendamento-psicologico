using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using AgendamentoPsicologico.Agendamentos.Application.Interfaces;
using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace AgendamentoPsicologico.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    [EnableRateLimiting("Perfil")]
    public class PacientesController : ControllerBase
    {
        private readonly IPacienteRepository _pacienteRepository;
        private readonly PsicologoAtual _psicologoAtual;

        public PacientesController(IPacienteRepository pacienteRepository, PsicologoAtual psicologoAtual)
        {
            _pacienteRepository = pacienteRepository;
            _psicologoAtual = psicologoAtual;
        }

        public record CompletarPerfilRequest(
            [Required, StringLength(14)] string Cpf,
            [Required, StringLength(20)] string TelefoneWhatsApp,
            DateTime DataNascimento,
            [StringLength(10)] string? Cep,
            [Required, StringLength(300)] string EnderecoCompleto,
            [StringLength(150)] string? NomeContatoEmergencia,
            [StringLength(20)] string? NumeroContatoEmergencia,
            bool AceiteTermos);

        public record OpcaoDuracaoResponse(int DuracaoMinutos, decimal Valor, bool ElegivelDescontoPacote);

        // Visão do próprio paciente: sem o tipo de atendimento (social/padrão), que é informação interna do consultório
        public record MeuPerfilResponse(
            Guid Id, string Nome, string Email, string Cpf, string TelefoneWhatsApp, DateTime DataNascimento,
            string Cep, string EnderecoCompleto, string NomeContatoEmergencia, string NumeroContatoEmergencia,
            decimal ValorSessao, int DuracaoMinutos, bool Ativo,
            IReadOnlyList<OpcaoDuracaoResponse> OpcoesDuracao);

        private static MeuPerfilResponse ParaResponse(Paciente p, Psicologo psicologo)
        {
            var opcoes = psicologo.DuracoesPermitidas
                .OrderBy(d => d)
                .Select(d => new OpcaoDuracaoResponse(
                    d,
                    psicologo.ObterValorParaDuracao(p, d),
                    Psicologo.DuracaoElegivelDescontoPacote(d)))
                .ToList();

            return new MeuPerfilResponse(
                p.Id, p.Nome, p.Email, p.CPF, p.TelefoneWhatsApp, p.DataNascimento,
                p.CEP, p.EnderecoCompleto, p.NomeContatoEmergencia, p.NumeroContatoEmergencia,
                p.ValorSessao, p.DuracaoMinutos, p.Ativo,
                opcoes);
        }

        [HttpGet("me")]
        public async Task<IActionResult> ObterMeuPerfil()
        {
            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido.");

            // Usa IgnoreQueryFilters para detectar paciente excluído (MD5(sub)) sem redirecionar para /completar-perfil
            var paciente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);

            if (paciente == null)
                return NotFound(new { CadastroIncompleto = true });

            if (paciente.EstaExcluido)
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    CadastroExcluido = true,
                    Erro = "Seu cadastro não está disponível no momento. Entre em contato com o consultório."
                });

            var psicologo = await _psicologoAtual.ObterAsync();
            return Ok(ParaResponse(paciente, psicologo));
        }

        [HttpPost("completar")]
        [RequestSizeLimit(32_768)]
        public async Task<IActionResult> CompletarPerfil([FromBody] CompletarPerfilRequest request)
        {
            if (!request.AceiteTermos)
                return BadRequest(new { title = "É obrigatório aceitar a Política de Privacidade." });

            if (User.ObterPacienteId() is not { } pacienteId)
                return Unauthorized("Token inválido.");

            if (User.FindFirst("email_verified")?.Value != "true")
                return StatusCode(StatusCodes.Status403Forbidden, new { title = "É necessário usar uma conta Google com e-mail verificado." });

            var nome = User.FindFirst("name")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value ?? "Paciente Sem Nome";
            var email = User.FindFirst("email")?.Value ?? User.FindFirst(ClaimTypes.Email)?.Value ?? "";

            var pacienteExistente = await _pacienteRepository.ObterPorIdIncluindoExcluidosAsync(pacienteId);
            if (pacienteExistente is { EstaExcluido: true })
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    CadastroExcluido = true,
                    title = "Seu cadastro não está disponível no momento. Entre em contato com o consultório."
                });

            var psicologo = await _psicologoAtual.ObterAsync();

            if (pacienteExistente != null)
            {
                pacienteExistente.AtualizarPerfil(nome, request.Cpf, request.TelefoneWhatsApp, request.DataNascimento, request.Cep ?? string.Empty, request.EnderecoCompleto, request.NomeContatoEmergencia ?? string.Empty, request.NumeroContatoEmergencia ?? string.Empty);
                await _pacienteRepository.AtualizarAsync(pacienteExistente);
                return Ok(ParaResponse(pacienteExistente, psicologo));
            }

            // Novo paciente nasce com o valor e a duração padrão; o psicólogo ajusta depois no painel
            var novoPaciente = new Paciente(
                pacienteId,
                nome,
                email,
                request.Cpf,
                request.TelefoneWhatsApp,
                request.DataNascimento,
                request.Cep ?? string.Empty,
                request.EnderecoCompleto,
                request.NomeContatoEmergencia ?? string.Empty,
                request.NumeroContatoEmergencia ?? string.Empty,
                request.AceiteTermos,
                psicologo.ValorSessaoPadrao,
                psicologo.DuracaoPadraoMinutos
            );

            await _pacienteRepository.AdicionarAsync(novoPaciente);

            return Ok(ParaResponse(novoPaciente, psicologo));
        }
    }
}
