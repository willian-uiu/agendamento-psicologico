# Agendamento Psicológico

Sistema web completo de agendamento online e gestão para consultórios de psicologia. O paciente entra com a conta Google,
completa o cadastro, escolhe horários livres (sessão avulsa ou pacote com desconto), paga via **Pix** ou **Cartão de Crédito**
e recebe confirmação por e-mail com convite `.ics`. O profissional administra pacientes, valores, expediente, evoluções clínicas,
faturamento (exportação compatível com Receita Saúde) e pendências em um painel dedicado (`/admin`).

- **API:** .NET 10, ASP.NET Core, Entity Framework Core e PostgreSQL (monolito modular com DDD).
- **Front:** Next.js 16 (App Router), React 19, Tailwind CSS 4, NextAuth (login Google) e tema claro/escuro com contraste WCAG 2.2 AA.
- **Integrações:** Google Calendar (conta de serviço), Mercado Pago (Pix, Cartão de Crédito via Bricks e webhook) e SMTP (MailKit).
- **Deploy:** Docker Compose pronto para produção com Caddy (HTTPS automático) ou Cloudflare Tunnel e backup cifrado em R2 (`docs/deploy.md`).

---

## Telas do sistema

> Todas as capturas abaixo usam dados fictícios (`Dra. Sofia Mendes`, CRP `06/123456`) e a paleta neutra padrão (pronta para personalização visual do consultório).

### Portal de agendamento — Tema claro e escuro

| Tema claro (WCAG 2.2 AA) | Tema escuro (WCAG 2.2 AA) |
|---|---|
| ![Portal de agendamento no tema claro com calendário e horários livres](docs/screenshots/01-agendamento-claro.png) | ![Portal de agendamento no tema escuro com calendário e horários livres](docs/screenshots/02-agendamento-escuro.png) |

### Checkout (Pix e Cartão de Crédito)

![Tela de pagamento com QR Code Pix, Pix Copia e Cola, opção de Cartão de Crédito, cronômetro de reserva e horários selecionados](docs/screenshots/06-pagamento.png)

### Acesso, privacidade (LGPD) e e-mail transacional

| Login com Google (`/entrar`) | Política de Privacidade (`/privacidade`) |
|---|---|
| ![Tela de login com conta Google](docs/screenshots/03-entrar.png) | ![Página modelo de Política de Privacidade LGPD](docs/screenshots/04-privacidade.png) |

<details>
<summary>Ver exemplo do e-mail transacional de confirmação (com anexo <code>.ics</code>)</summary>

![E-mail transacional de confirmação de consulta com resumo da sessão e política de reagendamento](docs/screenshots/05-email-confirmacao.png)

</details>

---

## Principais funcionalidades

- **Agendamento online:** escolha de duração, horários livres em tempo real sincronizados com o Google Calendar, reserva temporária de 30 minutos e pacotes de sessões com desconto configurável.
- **Pagamentos:** Pix (QR Code + copia e cola) e Cartão de Crédito (Mercado Pago Bricks), além de registro manual no painel admin.
- **Reagendamento e cancelamento:** regras de antecedência configuradas (reagendamento online e cancelamento pelo portal com controle de pendências).
- **E-mails transacionais:** confirmação, reagendamento, cancelamento e avisos administrativos em HTML responsivo (claro/escuro) + `text/plain` + anexo `.ics`.
- **Painel do profissional (`/admin`):** cadastro e exclusão lógica de pacientes, prontuário/evoluções clínicas criptografadas (AES-256-GCM), controle de faturamento mensal e configurações do consultório.

---

## Auto-hospedagem vs. Hospedagem gerenciada

- **Auto-hospedagem:** você pode baixar e hospedar o sistema para o seu próprio consultório seguindo o [guia detalhado de configuração](docs/configuracao.md) e o [guia de deploy em produção](docs/deploy.md), assumindo integralmente a infraestrutura, credenciais, backups, conformidade LGPD/CFP e manutenção.
- **Hospedagem gerenciada e personalização:** caso prefira não lidar com servidor, Docker, Google Cloud, Mercado Pago e personalização visual do consultório, entre em contato pelo perfil [github.com/willian-uiu](https://github.com/willian-uiu) para contratação de implantação e hospedagem gerenciada.

---

## Pré-requisitos (desenvolvimento local)

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- Node.js 22 ou superior
- Docker (para o PostgreSQL)
- Ferramenta de migrations do EF Core: `dotnet tool install --global dotnet-ef`

---

## Configuração

> **Tutorial passo a passo completo:** consulte o **[Guia Detalhado de Configuração](docs/configuracao.md)** para instruções detalhadas de Google Cloud OAuth, Google Calendar (Service Account e compartilhamento), Mercado Pago (Pix, Cartão e Webhook), SMTP (Resend/Gmail), criptografia LGPD, primeiro acesso ao `/admin` e troubleshooting.

Nenhum segredo fica versionado no repositório. Resumo dos arquivos de exemplo:

| Arquivo de exemplo | Copiar para | Usado por |
|---|---|---|
| `AgendamentoPsicologico.Api/appsettings.Development.example.json` | `AgendamentoPsicologico.Api/appsettings.Development.json` | API (dev) |
| `agendamento-web/.env.example` | `agendamento-web/.env.local` | Front (dev) |
| `deploy/.env.prod.example` | `deploy/.env.prod` | Stack de produção |

Em produção, use variáveis de ambiente (ou `deploy/.env.prod` com `chmod 600` fora do Git). Na API, chaves hierárquicas como
`Criptografia:Chaves:k1` viram `Criptografia__Chaves__k1`.

### Segredos e onde obtê-los

**Login Google (OAuth)**

1. No Google Cloud Console, crie um "ID do cliente OAuth" do tipo aplicativo web.
2. Cadastre como redirecionamento autorizado `http://localhost:3000/api/auth/callback/google`.
3. Coloque o ID e o segredo em `GOOGLE_CLIENT_ID` e `GOOGLE_CLIENT_SECRET` no front.
4. Coloque o mesmo ID em `GOOGLE_CLIENT_ID` na API, que valida o token com ele.

**Google Calendar (conta de serviço)**

1. Crie uma conta de serviço no Google Cloud com a API do Google Calendar habilitada e gere a chave JSON.
2. Na agenda do consultório, compartilhe a agenda com o e-mail da conta de serviço com permissão para fazer alterações nos eventos.
3. Coloque o JSON, em uma linha, em `GoogleCalendar:ServiceAccountJson`.
4. Coloque o e-mail da agenda em `Agenda:PsicologoEmail`.

**Mercado Pago**

1. No painel de desenvolvedor do Mercado Pago, copie o access token para `MercadoPago:AccessToken`.
2. Configure o webhook de pagamentos apontando para `https://<sua-url>/api/Pagamentos/webhook` e salve a assinatura secreta em `MercadoPago:WebhookSecret`.
3. Opcional: informe `NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY` no front para habilitar pagamento por cartão de crédito (quando vazia, apenas Pix é exibido).

Em desenvolvimento, exponha a API com um túnel (por exemplo, ngrok ou Cloudflare Tunnel) para o webhook chegar à sua máquina.

**E-mail (SMTP):** configure `Smtp:Host`, `Smtp:Port`, `Smtp:Username`, `Smtp:Email` e `Smtp:Password` (compatível com Resend, Brevo, SES ou Gmail com *senha de app*).

**Chave de criptografia** (obrigatória — a API não sobe sem ela):

```bash
openssl rand -base64 32
```

Coloque o resultado em `Criptografia:Chaves:k1`. CPF, telefone, endereço, contato de emergência e evoluções clínicas são
criptografados com essa chave (AES-256-GCM).

> **Atenção:** guarde a chave fora do servidor (ex.: gerenciador de senhas). Se ela for perdida, os dados criptografados não podem ser recuperados.

Para rotacionar a chave: adicione `k2` em `Criptografia:Chaves` e defina `Criptografia:ChaveAtual` como `k2`, mantendo `k1` para leitura dos registros anteriores.

---

## Personalização do consultório

- **Perfil, valores e expediente:** na primeira execução, a API cria o registro inicial do profissional usando `ADMIN_EMAIL` como login do painel e a seção `Agenda` do `appsettings.json` como defaults (Seg–Sex 09:00–18:00). Depois disso, nome, CRP, bio, abordagem, valores, durações, descontos de pacote e expediente são editados direto no painel em **Configurações**.
- **Foto de perfil (opcional):** defina `NEXT_PUBLIC_PERFIL_FOTO_URL` (URL `https://` ou caminho em `agendamento-web/public/`, ex.: `/images/perfil.webp`). Quando vazia, o sistema exibe um avatar neutro com as iniciais do profissional.
- **Logotipo nos e-mails (opcional):** defina `Email:LogoClaroUrl` e `Email:LogoEscuroUrl` (ou `EMAIL_LOGO_CLARO_URL` / `EMAIL_LOGO_ESCURO_URL` em produção). Quando vazias, o cabeçalho usa o nome do profissional em tipografia serifada.
- **Paleta de cores e favicon:** os tokens semânticos ficam centralizados em `agendamento-web/src/app/globals.css` (claro e escuro), `agendamento-web/src/app/components/PagamentoCartaoBrick.tsx` e `EmailTemplateBuilder.cs`; o favicon padrão está em `agendamento-web/src/app/icon.svg`.

---

## Como rodar localmente

```bash
# 1. Banco de dados
cp .env.example .env
docker compose up -d

# 2. Migrations (na raiz do repositório)
dotnet ef database update --project AgendamentoPsicologico.Agendamentos.Infrastructure --startup-project AgendamentoPsicologico.Api

# 3. API em http://localhost:5280 (Swagger em /swagger)
dotnet run --project AgendamentoPsicologico.Api --launch-profile http

# 4. Front em http://localhost:3000 (em outro terminal)
cd agendamento-web
npm install
npm run dev
```

Use o perfil `http` da API em desenvolvimento. O painel administrativo fica em `http://localhost:3000/admin` (entrando com o `ADMIN_EMAIL`).

Para publicar em VPS Linux com HTTPS e backup cifrado, siga o [Guia de Publicação em Produção](docs/deploy.md).

---

## Arquitetura

```
AgendamentoPsicologico.Api                       Controllers, autenticação, rate limit, serviços em segundo plano
AgendamentoPsicologico.Agendamentos.Domain       Entidades e regras: Consulta, Paciente, Psicologo, Pendencia, Tarefa
AgendamentoPsicologico.Agendamentos.Application  Casos de uso e interfaces (portas)
AgendamentoPsicologico.Agendamentos.Infrastructure  EF Core/PostgreSQL, Google Calendar, SMTP (MailKit), criptografia
AgendamentoPsicologico.Pagamentos.Application    Casos de uso de cobrança e a porta IGatewayPagamento
AgendamentoPsicologico.Pagamentos.Infrastructure Integração com o Mercado Pago
agendamento-web                                  Front Next.js (portal do paciente e painel /admin)
```

Decisões arquiteturais importantes:

- **Pagamento resiliente (Outbox):** o webhook grava a consulta confirmada na mesma transação em que enfileira as tarefas de Google Agenda e e-mail (tabela `Tarefas`). Um worker executa a fila com até 5 tentativas e abre pendência no painel caso esgote.
- **Sem horários sobrepostos:** constraint `EXCLUDE` no PostgreSQL (`btree_gist`) impede consultas sobrepostas do mesmo profissional mesmo sob concorrência.
- **Concorrência otimista:** utiliza a coluna `xmin` do PostgreSQL para evitar corrida entre webhooks duplicados e expiração de reserva.
- **Reserva com prazo:** consultas pendentes expiram em 30 minutos. Pagamentos tardios reativam o horário se ainda livre; caso contrário, movem para `AguardandoRemarcacao` e abrem pendência.

---

## Política de privacidade (LGPD)

A página `/privacidade` traz um **modelo** de política de privacidade. Antes de usar com pacientes reais:

- faça revisão jurídica do texto;
- defina o canal de contato do consultório;
- confirme o prazo de guarda de prontuários conforme as resoluções vigentes do CFP.

---

## Licença

Este projeto é distribuído como **Source-Available** sob a **[PolyForm Shield License 1.0.0](LICENSE)** (consulte também o arquivo [NOTICE](NOTICE)):

- **Auto-hospedagem permitida:** você pode baixar, estudar, adaptar e hospedar o sistema para uso no seu próprio consultório.
- **Uso concorrente/revenda proibido:** terceiros não podem comercializar, revender ou oferecer este software (ou derivado) como produto ou serviço concorrente sem licença comercial expressa do autor.
- **Sem garantia ou responsabilidade:** o software é fornecido *"as is"*, sem garantias de qualquer tipo; quem optar por auto-hospedar assume integralmente os riscos técnicos, operacionais e legais da própria instalação.
