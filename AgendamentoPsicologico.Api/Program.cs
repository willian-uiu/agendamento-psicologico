using AgendamentoPsicologico.Agendamentos.Application.UseCases;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using AgendamentoPsicologico.Api.BackgroundServices;
using AgendamentoPsicologico.Api.Extensions;
using AgendamentoPsicologico.Api.Middlewares;
using AgendamentoPsicologico.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using AgendamentoPsicologico.Agendamentos.Infrastructure;
using AgendamentoPsicologico.Agendamentos.Infrastructure.Data;
using AgendamentoPsicologico.Pagamentos.Infrastructure;
using AgendamentoPsicologico.Pagamentos.Infrastructure.MercadoPago;
var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;

    // Aceita proxies/redes confiáveis configurados (ex.: sub-rede Docker do cloudflared)
    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    {
        if (IPAddress.TryParse(proxy, out var ip))
            options.KnownProxies.Add(ip);
    }

    foreach (var rede in builder.Configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
    {
        if (System.Net.IPNetwork.TryParse(rede, out var ipNetwork))
            options.KnownIPNetworks.Add(ipNetwork);
    }
});

builder.Services.AddCors(options =>
{
    var origens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var urlPrincipal = builder.Configuration["Frontend:Url"];
    if (!string.IsNullOrWhiteSpace(urlPrincipal))
        origens.Add(urlPrincipal.TrimEnd('/'));

    foreach (var origem in builder.Configuration.GetSection("Frontend:AllowedOrigins").Get<string[]>() ?? [])
    {
        if (!string.IsNullOrWhiteSpace(origem))
            origens.Add(origem.TrimEnd('/'));
    }

    if (origens.Count == 0)
        origens.Add("http://localhost:3000");

    options.AddPolicy("PermitirFrontend", policy =>
    {
        policy.WithOrigins(origens.ToArray())
              .WithHeaders("Authorization", "Content-Type")
              .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS");
    });
});

// Adiciona o suporte a Controllers e ao Swagger para testarmos a API
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Módulos do monolito: cada um registra suas próprias dependências
builder.Services.AddAgendamentosModule(builder.Configuration);
builder.Services.AddPagamentosModule();

// Serviços da API (autorização e processos em segundo plano)
builder.Services.AddScoped<IAuthorizationHandler, AdminPsicologoHandler>();
builder.Services.AddHostedService<ExpiracaoConsultasService>();
builder.Services.AddHostedService<ProcessadorTarefasService>();

// Configuração de Autenticação JWT do Google
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = "https://accounts.google.com"; // Valida a assinatura contra o Google
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "https://accounts.google.com",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["GOOGLE_CLIENT_ID"], // Client ID do Next.js
            ValidateLifetime = true
        };
    });

// Configuração da Política de Autorização Baseada em Claims (Prevenção de Broken Access Control)
builder.Services.AddAuthorization(options =>
{
    // Admin = e-mail de login do psicólogo no banco (ver AdminPsicologoHandler)
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new AdminPsicologoRequirement());
    });
});

// Configuração de Rate Limiting (Prevenção de DoS), particionado por usuário (sub) ou IP
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    static string ChaveParticao(HttpContext ctx) =>
        ctx.User.ObterGoogleSub() is { } sub
            ? $"user:{sub}"
            : $"ip:{ctx.Connection.RemoteIpAddress}";

    void AdicionarPolitica(string nome, int limitePorMinuto) =>
        options.AddPolicy(nome, ctx => RateLimitPartition.GetFixedWindowLimiter(
            ChaveParticao(ctx),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limitePorMinuto,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    AdicionarPolitica("Agendar", 5);
    AdicionarPolitica("Pix", 5);
    AdicionarPolitica("Disponibilidade", 60);
    AdicionarPolitica("Status", 30); // Polling do front a cada 3s = 20/min
    AdicionarPolitica("Perfil", 10);
    AdicionarPolitica("Admin", 120);
    AdicionarPolitica("Webhook", 120);
});

// Adiciona RFC 7807 para padronizar erros e evitar vazamento de stack trace
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration["GOOGLE_CLIENT_ID"]))
    throw new InvalidOperationException("Client ID do Google não configurado ('GOOGLE_CLIENT_ID').");

ValidadorAssinaturaMercadoPago.GarantirConfiguracao(app.Configuration);

// Primeira execução: cria o psicólogo no banco a partir da configuração (ADMIN_EMAIL vira o login do painel)
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var adminEmail = app.Configuration["ADMIN_EMAIL"];
        if (await scope.ServiceProvider.GetRequiredService<InicializarPsicologoUseCase>().ExecutarAsync(adminEmail))
            logger.LogInformation("Psicólogo inicializado no banco a partir da configuração 'Agenda'.");
        if (string.IsNullOrWhiteSpace(adminEmail))
            logger.LogWarning("ADMIN_EMAIL não configurado: se o psicólogo ainda não tem e-mail de login, ninguém acessa o painel.");

        await scope.ServiceProvider.GetRequiredService<MigradorCriptografia>().ExecutarAsync();
    }
    catch (Exception ex)
    {
        // Ex.: migration ainda não aplicada. Derruba a API: subir sem psicólogo ou com dados mal cifrados falha em silêncio.
        logger.LogCritical(ex, "Falha ao inicializar o psicólogo no banco. Aplique as migrations e reinicie a API.");
        throw;
    }
}

app.UseExceptionHandler(); // Middleware Global de Exceções
app.UseForwardedHeaders(); // Resolve IP real e esquema HTTPS atrás de proxy reverso / Cloudflare Tunnel

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseCors("PermitirFrontend");

// Configura o Swagger (Interface gráfica para testar a API)
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Só redireciona para HTTPS quando a própria API escuta HTTPS (atrás de Cloudflare Tunnel/Caddy o TLS termina no proxy)
if (!string.IsNullOrWhiteSpace(app.Configuration["HTTPS_PORT"])
    || !string.IsNullOrWhiteSpace(app.Configuration["ASPNETCORE_HTTPS_PORTS"]))
{
    app.UseHttpsRedirection();
}

// Middlewares de Segurança
app.UseAuthentication(); // Deve vir antes do UseAuthorization
app.UseRateLimiter(); // Após a autenticação, para particionar pelo usuário
app.UseAuthorization();

// Healthcheck sem detalhes sensíveis: usado por Docker HEALTHCHECK e monitores externos de uptime
app.MapGet("/health", async (ApplicationDbContext db, CancellationToken ct) =>
{
    try
    {
        return await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "ok" })
            : Results.Json(new { status = "unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.Json(new { status = "unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.MapControllers();

app.Run();