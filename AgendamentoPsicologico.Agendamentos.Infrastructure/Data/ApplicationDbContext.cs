using Microsoft.EntityFrameworkCore;
using AgendamentoPsicologico.Agendamentos.Domain.Entities;
using AgendamentoPsicologico.Agendamentos.Domain.Enums;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data.Converters;

namespace AgendamentoPsicologico.Agendamentos.Infrastructure.Data
{
    public class ApplicationDbContext : DbContext
    {
        private readonly CampoCriptografadoConverter _criptografado;

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ProvedorCriptografia criptografia) : base(options)
        {
            _criptografado = new CampoCriptografadoConverter(criptografia);
        }

        // Representa a tabela na nossa base de dados
        public DbSet<Consulta> Consultas { get; set; }
        public DbSet<EvolucaoClinica> EvolucoesClinicas { get; set; }
        public DbSet<Paciente> Pacientes { get; set; }
        public DbSet<Psicologo> Psicologos { get; set; }
        public DbSet<Pendencia> Pendencias { get; set; }
        public DbSet<Tarefa> Tarefas { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.HasPostgresExtension("btree_gist");
            // Mapeamento da nossa Raiz de Agregação (Mantendo o Domínio puro)
            modelBuilder.Entity<Consulta>(entity =>
            {
                entity.ToTable("Consultas"); // Nome da tabela
                
                entity.HasKey(c => c.Id); // Chave Primária
        
                
                entity.Property(c => c.PacienteId).IsRequired();
                entity.Property(c => c.NomePaciente).HasMaxLength(150).IsRequired();
                entity.Property(c => c.EmailPaciente).HasMaxLength(150).IsRequired(false);
                entity.Property(c => c.PsicologoId).IsRequired();
                entity.Property(c => c.DataHora).IsRequired();
                
                // Mapeia o Enum StatusConsulta para ser guardado como um número inteiro (1, 2, 3)
                entity.Property(c => c.Status)
                      .IsRequired()
                      .HasConversion<int>();

                entity.Property(c => c.ExpiraEm).IsRequired();
                entity.Property(c => c.Valor).IsRequired().HasPrecision(10, 2);
                entity.Property(c => c.DuracaoMinutos).IsRequired();
                entity.Property(c => c.DataFim).IsRequired();
                entity.Property(c => c.PacoteId).IsRequired(false);
                entity.Property(c => c.DescontoPercentual).HasPrecision(5, 2).HasDefaultValue(0m).IsRequired();
                entity.Property(c => c.PagoEm).IsRequired(false);
                entity.Property(c => c.FormaPagamento)
                      .HasConversion<int>()
                      .HasDefaultValue(FormaPagamento.NaoInformada)
                      .IsRequired();
                entity.Property(c => c.Parcelas).IsRequired(false);
                entity.Property(c => c.PagamentoAlteradoManualmenteEm).IsRequired(false);
                entity.Property(c => c.PagamentoAlteradoManualmentePor).HasMaxLength(150).IsRequired(false);
                entity.Property(c => c.ObservacaoPagamento).HasMaxLength(Consulta.MotivoTamanhoMaximo).IsRequired(false);
                entity.Property(c => c.CanceladaEm).IsRequired(false);
                entity.Property(c => c.CanceladaPor).HasMaxLength(150).IsRequired(false);
                entity.Property(c => c.MotivoCancelamento).HasMaxLength(Consulta.MotivoTamanhoMaximo).IsRequired(false);
                entity.Property(c => c.QuantidadeReagendamentos).HasDefaultValue(0).IsRequired();
                entity.Property(c => c.ReagendadaEm).IsRequired(false);
                entity.Property(c => c.ReagendadaPor).HasMaxLength(150).IsRequired(false);
                entity.Property(c => c.DataHoraAnterior).IsRequired(false);
                entity.Property(c => c.CancelamentoOnlineBloqueado).HasDefaultValue(false).IsRequired();
                entity.Ignore(c => c.EhCancelamentoExplicito);

                // Concorrência otimista pela coluna de sistema xmin do Postgres (uint + row version no Npgsql):
                // dois webhooks simultâneos, ou webhook x job de expiração, não sobrescrevem um ao outro
                entity.Property<uint>("Versao").IsRowVersion();

                // A proteção contra sobreposição de horários é uma EXCLUDE constraint (btree_gist)
                // criada via SQL na migration ConsultasDuracaoVariavel, pois o EF não a modela
                entity.HasIndex(c => new { c.PsicologoId, c.DataHora });
                entity.HasIndex(c => c.PacoteId);
            });

            modelBuilder.Entity<EvolucaoClinica>(entity =>
            {
                entity.ToTable("EvolucoesClinicas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PacienteId).IsRequired();
                entity.Property(e => e.PsicologoId).IsRequired();
                entity.Property(e => e.Notas).IsRequired().HasColumnType("text").HasConversion(_criptografado);
                entity.Property(e => e.DataRegistro).IsRequired();
            });

            modelBuilder.Entity<Pendencia>(entity =>
            {
                entity.ToTable("Pendencias");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Tipo).HasConversion<int>();
                entity.Property(p => p.Descricao).HasMaxLength(2000).IsRequired();
                entity.Property(p => p.ResolvidaPor).HasMaxLength(150);
                entity.Property(p => p.Observacao).HasMaxLength(500);
                entity.Ignore(p => p.Aberta);
                entity.HasIndex(p => p.ResolvidaEm);
                entity.HasIndex(p => p.ConsultaId);
            });

            modelBuilder.Entity<Tarefa>(entity =>
            {
                entity.ToTable("Tarefas");
                entity.HasKey(t => t.Id);
                entity.Property(t => t.Tipo).HasConversion<int>();
                entity.Property(t => t.Status).HasConversion<int>();
                entity.Property(t => t.UltimoErro).HasMaxLength(1000);
                entity.HasIndex(t => new { t.Status, t.ProximaTentativaEm });
            });

            modelBuilder.Entity<Psicologo>(entity =>
            {
                entity.ToTable("Psicologos");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Id).ValueGeneratedNever();
                entity.Property(p => p.EmailLogin).HasMaxLength(150).IsRequired();
                entity.Property(p => p.EmailAgenda).HasMaxLength(150).IsRequired();
                entity.Property(p => p.NomeExibicao).HasMaxLength(120).IsRequired();
                entity.Property(p => p.Crp).HasMaxLength(20).IsRequired();
                entity.Property(p => p.Abordagem).HasMaxLength(120).IsRequired();
                entity.Property(p => p.Bio).HasMaxLength(Psicologo.BioTamanhoMaximo).IsRequired();
                entity.Property(p => p.Modalidade).HasMaxLength(60).IsRequired();
                entity.Property(p => p.ValorSessaoPadrao).HasPrecision(10, 2);
                entity.Property(p => p.ValorSessaoSocialPadrao).HasPrecision(10, 2);
                entity.Property(p => p.DuracoesPermitidas).IsRequired(); // integer[] no Postgres
                entity.Property(p => p.QuantidadeMinimaPacote).HasDefaultValue(4).IsRequired();
                entity.Property(p => p.DescontoPacotePercentual).HasPrecision(5, 2).HasDefaultValue(0m).IsRequired();

                entity.OwnsMany(p => p.Janelas, janela =>
                {
                    janela.ToTable("PsicologoJanelasExpediente");
                    janela.WithOwner().HasForeignKey("PsicologoId");
                    janela.Property<int>("Id");
                    janela.HasKey("Id");
                    janela.Property(j => j.DiaSemana).HasConversion<int>();
                    janela.Property(j => j.Inicio);
                    janela.Property(j => j.Fim);
                });
                entity.Navigation(p => p.Janelas).UsePropertyAccessMode(PropertyAccessMode.Field);

                entity.OwnsMany(p => p.PrecosDuracao, preco =>
                {
                    preco.ToTable("PsicologoPrecosDuracao");
                    preco.WithOwner().HasForeignKey("PsicologoId");
                    preco.Property<int>("Id");
                    preco.HasKey("Id");
                    preco.Property(x => x.DuracaoMinutos).IsRequired();
                    preco.Property(x => x.ValorPadrao).HasPrecision(10, 2).IsRequired();
                    preco.Property(x => x.ValorSocial).HasPrecision(10, 2).IsRequired();
                    preco.HasIndex("PsicologoId", nameof(PrecoDuracao.DuracaoMinutos)).IsUnique();
                });
                entity.Navigation(p => p.PrecosDuracao).UsePropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<Paciente>(entity =>
            {
                entity.ToTable("Pacientes");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Nome).IsRequired().HasMaxLength(150);
                entity.Property(p => p.Email).IsRequired().HasMaxLength(150);
                entity.Property(p => p.CPF).IsRequired().HasColumnType("text").HasConversion(_criptografado);
                entity.Property(p => p.TelefoneWhatsApp).IsRequired().HasColumnType("text").HasConversion(_criptografado);
                entity.Property(p => p.DataNascimento).IsRequired();
                entity.Property(p => p.CEP).HasMaxLength(10).IsRequired(false);
                // Texto cifrado é maior que o original: colunas criptografadas ficam como text, sem tamanho máximo
                entity.Property(p => p.EnderecoCompleto).HasColumnType("text").HasConversion(_criptografado);
                entity.Property(p => p.NomeContatoEmergencia).HasColumnType("text").IsRequired(false).HasConversion(_criptografado);
                entity.Property(p => p.NumeroContatoEmergencia).HasColumnType("text").IsRequired(false).HasConversion(_criptografado);
                entity.Property(p => p.DataCadastro).IsRequired();
                entity.Property(p => p.DataAceiteTermos).IsRequired(false);
                entity.Property(p => p.TipoAtendimento).IsRequired().HasConversion<int>();
                entity.Property(p => p.ValorSessao).IsRequired().HasPrecision(10, 2);
                entity.Property(p => p.DuracaoMinutos).IsRequired();
                entity.Property(p => p.Ativo).IsRequired();
                entity.Property(p => p.CondicoesAtualizadasEm).IsRequired(false);
                entity.Property(p => p.CondicoesAtualizadasPor).HasMaxLength(150).IsRequired(false);
                entity.Property(p => p.ExcluidoEm).IsRequired(false);
                entity.Property(p => p.ExcluidoPor).HasMaxLength(150).IsRequired(false);
                entity.Ignore(p => p.EstaExcluido);
                entity.HasQueryFilter(p => p.ExcluidoEm == null);
                entity.HasIndex(p => p.ExcluidoEm);
            });
        }
    }
}