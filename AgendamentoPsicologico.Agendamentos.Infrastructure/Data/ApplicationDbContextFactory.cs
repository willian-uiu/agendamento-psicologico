using System;
using System.Collections.Generic;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Data
{
    // Usado pelo 'dotnet ef' (incluindo o bundle de migrations no Docker) sem precisar subir o Program.cs
    // nem exigir segredos de runtime (Google/Mercado Pago/chave real de criptografia) no build da imagem.
    public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
                ?? "Host=localhost;Database=AgendamentoPsiDb;Username=postgres;Password=postgres";

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Criptografia:ChaveAtual"] = "design-time",
                    ["Criptografia:Chaves:design-time"] = Convert.ToBase64String(new byte[32])
                })
                .Build();

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            return new ApplicationDbContext(options, new ProvedorCriptografia(config));
        }
    }
}
