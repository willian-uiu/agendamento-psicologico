namespace AgendamentoPsicologico.Agendamentos.Domain.Enums
{
    public enum StatusConsulta
    {
        Pendente = 1,
        Paga = 2,
        Confirmada = 3,
        Cancelada = 4,
        // Pagamento chegou depois da expiração e o horário já tinha sido ocupado: não ocupa a agenda
        AguardandoRemarcacao = 5
    }
}
