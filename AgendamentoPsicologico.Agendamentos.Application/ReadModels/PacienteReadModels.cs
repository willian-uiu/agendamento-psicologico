using System;
using System.Collections.Generic;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;

namespace AgendamentoPsicologico.Agendamentos.Application.ReadModels
{
    public enum FiltroStatusPaciente
    {
        Todos,
        Ativos,
        Desativados,
        Excluidos
    }

    public record FiltroPacientes(
        string? Busca,
        TipoAtendimento? Tipo,
        FiltroStatusPaciente Status,
        int Pagina,
        int TamanhoPagina);

    public record PaginaResultado<T>(IReadOnlyList<T> Itens, int Total, int Pagina, int TamanhoPagina);

    public record PacienteResumo(
        Guid Id,
        string Nome,
        string Email,
        TipoAtendimento TipoAtendimento,
        decimal ValorSessao,
        int DuracaoMinutos,
        bool Ativo,
        DateTime? UltimaSessao,
        DateTime? ExcluidoEm = null);
}
