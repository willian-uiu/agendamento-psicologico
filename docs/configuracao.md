# Guia Detalhado de Configuração

Este tutorial explica passo a passo como configurar todas as integrações do **Agendamento Psicológico** — tanto para **rodar localmente** quanto para preparar as credenciais do **deploy em produção** (detalhado em [deploy.md](deploy.md)).

---

## Mapa rápido: quais arquivos configurar

Nenhum segredo fica versionado no Git. Antes de começar, copie os modelos correspondentes ao seu ambiente:

| Ambiente | Arquivo de exemplo | Copiar para | Para que serve |
|---|---|---|---|
| **Local (Docker DB)** | `.env.example` | `.env` | Usuário, senha e nome do PostgreSQL local |
| **Local (API .NET)** | `AgendamentoPsicologico.Api/appsettings.Development.example.json` | `AgendamentoPsicologico.Api/appsettings.Development.json` | Banco, Google OAuth/Calendar, Mercado Pago, SMTP e chave AES-256-GCM |
| **Local (Front Next.js)** | `agendamento-web/.env.example` | `agendamento-web/.env.local` | NextAuth, Google OAuth, URL da API, Public Key do MP e foto opcional |
| **Produção (VPS)** | `deploy/.env.prod.example` | `deploy/.env.prod` (`chmod 600`) | Todas as variáveis da stack Docker em produção |

> **Regra do .NET em produção:** chaves aninhadas no JSON (ex.: `Criptografia:Chaves:k1`) são passadas como variáveis de ambiente usando dois underscores (`Criptografia__Chaves__k1`). No `docker-compose.prod.yml` esse mapeamento já vem pronto a partir do `deploy/.env.prod`.

---

## Passo 1 — Google Cloud: Login OAuth (pacientes e `/admin`)

O login Google autentica os pacientes e também controla quem pode acessar o painel `/admin` (comparando o e-mail verificado do Google com `ADMIN_EMAIL`).

1. Acesse o **Google Cloud Console** (`https://console.cloud.google.com`) e crie um novo projeto (ex.: `agendamento-consultorio`).
2. No menu lateral, vá em **APIs e serviços → Tela de permissão OAuth** (ou **Google Auth Platform → Branding / Audience**):
   - Escolha tipo de usuário **Externo**.
   - Preencha nome do app (ex.: *Agendamento — Consultório*), e-mail de suporte e e-mail de contato do desenvolvedor.
   - Em **Escopos**, garanta apenas `openid`, `email` e `profile` (o sistema **não** pede acesso à agenda do paciente).
   - **Em desenvolvimento:** mantenha em modo *Teste* e adicione seu e-mail Google (e contas de teste) em **Usuários de teste**.
   - **Em produção:** clique em **Publicar aplicativo** (*Publish app*) para que qualquer paciente consiga entrar com a conta Google.
3. Vá em **APIs e serviços → Credenciais → + Criar credenciais → ID do cliente OAuth**:
   - Tipo de aplicativo: **Aplicativo da Web**.
   - **Origens JavaScript autorizadas:**
     - Local: `http://localhost:3000`
     - Produção: `https://agendamento.seudominio.com.br`
   - **URIs de redirecionamento autorizados:**
     - Local: `http://localhost:3000/api/auth/callback/google`
     - Produção: `https://agendamento.seudominio.com.br/api/auth/callback/google`
4. Copie o **ID do cliente** e a **Chave secreta do cliente**:
   - `GOOGLE_CLIENT_ID`: vai **tanto na API quanto no Front** (precisam ser idênticos, pois a API valida o `aud` do JWT emitido pelo Google).
   - `GOOGLE_CLIENT_SECRET`: vai **apenas no Front** (`agendamento-web/.env.local` ou `deploy/.env.prod`).

---

## Passo 2 — Google Calendar: Conta de Serviço e compartilhamento

A leitura de horários livres (*Free/Busy*) e a criação/reagendamento/remoção de eventos são feitas pela API via **Conta de Serviço** (sem depender de login interativo do psicólogo).

### 2.1 Criar a Conta de Serviço
1. No mesmo projeto do Google Cloud Console, vá em **APIs e serviços → Biblioteca**, procure por **Google Calendar API** e clique em **Ativar**.
2. Vá em **IAM e administrador → Contas de serviço → + Criar conta de serviço**:
   - Nome: ex. `agenda-consultorio`.
   - Não precisa atribuir papéis do Google Cloud IAM (a permissão é dada direto na agenda).
3. Abra a conta criada, vá na aba **Chaves → Adicionar chave → Criar nova chave → JSON**.
   - Um arquivo `.json` será baixado. **Guarde-o fora do repositório** e apague-o da pasta Downloads após configurar.
4. Anote o campo `client_email` de dentro desse JSON (algo como `agenda-consultorio@seu-projeto.iam.gserviceaccount.com`).

### 2.2 Converter o JSON para uma única linha
O campo `GoogleCalendar:ServiceAccountJson` (ou `GOOGLE_CALENDAR_SERVICE_ACCOUNT_JSON` em produção) espera o conteúdo do JSON **em uma única linha**:

```bash
# Usando jq (Linux/macOS):
jq -c . chave-service-account.json

# Ou usando Python 3:
python3 -c 'import json; print(json.dumps(json.load(open("chave-service-account.json"))))'
```

- **No `appsettings.Development.json`:** como o valor fica dentro de uma string JSON, use o comando abaixo para já obter a string escapada pronta para colar entre aspas:
  ```bash
  python3 -c 'import json; print(json.dumps(json.dumps(json.load(open("chave-service-account.json")))))'
  ```
- **No `deploy/.env.prod`:** coloque o JSON minificado entre aspas simples:
  ```env
  GOOGLE_CALENDAR_SERVICE_ACCOUNT_JSON='{"type":"service_account",...}'
  ```

### 2.3 Compartilhar a(s) agenda(s) no Google Agenda
1. Abra o **Google Agenda** (`https://calendar.google.com`) com a conta do psicólogo.
2. *(Recomendado)* Crie uma agenda secundária dedicada às consultas (ex.: *Consultório — Agendamentos*), ou use a agenda principal.
3. Nas **Configurações e compartilhamento** da agenda escolhida:
   - Em **Compartilhar com determinadas pessoas ou grupos**, adicione o `client_email` da Conta de Serviço com permissão **"Fazer alterações nos eventos"**.
   - Role até **Integrar agenda** e copie o **ID da agenda**:
     - Se for a agenda principal, é o próprio e-mail Gmail (ex.: `psicologo@gmail.com`).
     - Se for uma agenda secundária, tem o formato `xxxxxxxx@group.calendar.google.com`.
   - Coloque esse ID em `Agenda:PsicologoEmail` (dev) ou `AGENDA_PSICOLOGO_EMAIL` (produção).
4. **Bloqueio automático de compromissos pessoais:** o sistema consulta automaticamente a disponibilidade tanto em `EmailAgenda` quanto na agenda principal (`ADMIN_EMAIL`) — e em eventuais agendas extras listadas em `Agenda:CalendariosBloqueio`. Se você usar uma agenda secundária para as consultas, compartilhe também sua agenda principal (`ADMIN_EMAIL`) com o `client_email` da Conta de Serviço com permissão **"Ver todos os detalhes dos eventos"** (ou *"Ver apenas livre/ocupado"*) para evitar conflitos com compromissos pessoais.

---

## Passo 3 — Mercado Pago: Pix, Cartão de Crédito e Webhook

O sistema utiliza a **Orders API (`/v1/orders`)** do Mercado Pago para gerar Pix e processar Cartão de Crédito (via Card Payment Brick), confirmando pagamentos de forma resiliente pelo webhook.

1. Acesse o painel de desenvolvedores do Mercado Pago (`https://www.mercadopago.com.br/developers/panel/app`) e crie uma aplicação:
   - Tipo de solução: **Pagamentos online** → **Checkout Transparente** (API).
2. No menu **Credenciais de teste** (para dev) ou **Credenciais de produção** (para go-live):
   - Copie o **Access Token** (`APP_USR-...` ou `TEST-...`) para `MercadoPago:AccessToken` / `MERCADOPAGO_ACCESS_TOKEN`.
   - *(Opcional — habilita Cartão de Crédito)* Copie a **Public Key** (`APP_USR-...` ou `TEST-...`) para `NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY`. Se ficar vazia, o checkout opera automaticamente apenas com Pix.
3. No menu **Webhooks → Configurar notificações**:
   - **URL de produção** (ou URL de teste via túnel em dev):
     ```text
     https://agendamento-api.seudominio.com.br/api/Pagamentos/webhook
     ```
   - **Eventos:** marque **Pedidos** (*Orders* / `order`), pois a integração usa a Orders API.
   - Salve e copie a **Assinatura secreta** gerada para `MercadoPago:WebhookSecret` / `MERCADOPAGO_WEBHOOK_SECRET`.

> **Testando webhook localmente:** o Mercado Pago precisa alcançar sua máquina via HTTPS. Use um túnel temporário apontando para a porta `5280` (ex.: `ngrok http 5280` ou `cloudflared tunnel --url http://localhost:5280`) e cadastre `https://<url-do-tunel>/api/Pagamentos/webhook` nas notificações de teste.

---

## Passo 4 — E-mail Transacional (SMTP)

Os e-mails (confirmação com anexo `.ics`, reagendamento, cancelamento e alertas de pendência ao profissional) são enviados via **MailKit**.

### Opção A — Resend com domínio próprio *(recomendado em produção)*
1. Crie uma conta em `https://resend.com`, adicione e verifique seu domínio (registros DNS SPF/DKIM).
2. Crie uma API Key (`re_...`) com permissão de envio.
3. Configure:
   - `Smtp:Host` = `smtp.resend.com`
   - `Smtp:Port` = `587`
   - `Smtp:Username` = `resend`
   - `Smtp:Email` = `agendamento@seudominio.com.br`
   - `Smtp:Password` = `re_...`
   - `Smtp:FromName` = `Nome do Consultório`
   - `Smtp:ReplyTo` = e-mail de contato do consultório *(opcional)*

### Opção B — Gmail *(rápido para desenvolvimento local)*
1. Ative a **Verificação em duas etapas** na conta Google remetente.
2. Acesse `https://myaccount.google.com/apppasswords` e gere uma **Senha de app** de 16 caracteres (a senha normal da conta **não** funciona no SMTP).
3. Configure:
   - `Smtp:Host` = `smtp.gmail.com` *(padrão se omitido)*
   - `Smtp:Port` = `587` *(padrão se omitido)*
   - `Smtp:Username` = *(vazio — usa automaticamente `Smtp:Email`)*
   - `Smtp:Email` = `sua-conta@gmail.com`
   - `Smtp:Password` = senha de app de 16 caracteres (sem espaços)

---

## Passo 5 — Chaves de Criptografia (LGPD) e Sessão

Gere chaves aleatórias fortes e **distintas** (nunca reutilize chaves entre dev e produção):

```bash
# 1. Chave AES-256-GCM para Criptografia:Chaves:k1 (32 bytes em Base64 — obrigatória)
openssl rand -base64 32

# 2. Segredo de assinatura de sessão para NEXTAUTH_SECRET
openssl rand -base64 32

# 3. Senha do PostgreSQL para POSTGRES_PASSWORD
openssl rand -base64 24
```

- **O que é criptografado com `Criptografia:Chaves:k1`:** CPF, telefone/WhatsApp, endereço completo, nome/telefone de contato de emergência e evoluções clínicas.
- **Guarde `k1` em um cofre de senhas fora do servidor.** Sem ela, dados criptografados no banco não podem ser recuperados.
- **Rotação de chave:** adicione `k2` em `Criptografia:Chaves`, altere `Criptografia:ChaveAtual` para `k2` e mantenha `k1` configurada para leitura dos registros antigos.

---

## Passo 6 — Preencher arquivos e rodar localmente

### 6.1 Copiar modelos e preencher
```bash
cp .env.example .env
cp AgendamentoPsicologico.Api/appsettings.Development.example.json AgendamentoPsicologico.Api/appsettings.Development.json
cp agendamento-web/.env.example agendamento-web/.env.local
```

Preencha em cada arquivo:
- **`.env`:** `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` (ex.: `AgendamentoPsiDb`).
- **`AgendamentoPsicologico.Api/appsettings.Development.json`:**
  - `ConnectionStrings:DefaultConnection`: mesma senha/usuário/banco do `.env`.
  - `GOOGLE_CLIENT_ID`: mesmo ID do Passo 1.
  - `ADMIN_EMAIL`: **seu e-mail Google real** (será o login do painel `/admin` na primeira execução).
  - `Agenda:PsicologoEmail`: ID da agenda do Passo 2.3.
  - `Criptografia:Chaves:k1`, `GoogleCalendar:ServiceAccountJson`, `MercadoPago:*` e `Smtp:*`.
- **`agendamento-web/.env.local`:**
  - `NEXTAUTH_URL=http://localhost:3000`
  - `NEXTAUTH_SECRET=<chave gerada no Passo 5>`
  - `GOOGLE_CLIENT_ID` e `GOOGLE_CLIENT_SECRET` (Passo 1)
  - `NEXT_PUBLIC_API_URL=http://localhost:5280`
  - `NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY` *(opcional, Passo 3)*
  - `NEXT_PUBLIC_PERFIL_FOTO_URL` *(opcional, Passo 8)*

### 6.2 Subir PostgreSQL e aplicar migrations
```bash
# 1. Subir PostgreSQL
docker compose up -d

# 2. Aplicar migrations do EF Core
# Obs.: o DesignTimeDbContextFactory lê ConnectionStrings__DefaultConnection do ambiente
ConnectionStrings__DefaultConnection="Host=localhost;Database=AgendamentoPsiDb;Username=postgres;Password=<SUA_SENHA_DO_ENV>" \
  dotnet ef database update \
  --project AgendamentoPsicologico.Agendamentos.Infrastructure \
  --startup-project AgendamentoPsicologico.Api
```

### 6.3 Subir API e Frontend (em dois terminais)

**Terminal 1 — API .NET (`http://localhost:5280`):**
```bash
dotnet run --project AgendamentoPsicologico.Api --launch-profile http
```
> Use sempre `--launch-profile http` localmente. O Swagger fica em `http://localhost:5280/swagger` (ativo apenas em `Development`).

**Terminal 2 — Frontend Next.js (`http://localhost:3000`, requer Node.js ≥ 22):**
```bash
cd agendamento-web
npm ci
npm run dev
```

---

## Passo 7 — Primeiro acesso e configuração do consultório (`/admin`)

Na primeira inicialização da API, o sistema cria automaticamente o registro do profissional na tabela `Psicologos` usando `ADMIN_EMAIL` como e-mail de login e os padrões de `AgendamentoPsicologico.Api/appsettings.json` (expediente Seg–Sex `09:00–18:00`, valor padrão `R$ 150,00`, social `R$ 75,00`).

1. Acesse `http://localhost:3000/entrar` e entre com a conta Google configurada em `ADMIN_EMAIL`.
2. Clique em **Painel Admin** no topo (ou acesse `http://localhost:3000/admin`).
3. Abra **Configurações** (`/admin/configuracoes`) e personalize:
   - **Perfil:** nome de exibição, número do CRP, abordagem clínica, modalidade (ex.: *Atendimento online*) e bio.
   - **Sessões e Pacotes:** durações permitidas (ex.: 50 min, 60 min), valores por duração, valor social, quantidade mínima e percentual de desconto de pacotes.
   - **Expediente:** dias e faixas de horário de atendimento semanal.
   - **E-mail da agenda:** caso queira trocar o ID da agenda do Google Calendar depois sem editar arquivos.

---

## Passo 8 — Personalização visual do consultório (White-Label)

| Item | Como personalizar |
|---|---|
| **Foto do profissional** | Defina `NEXT_PUBLIC_PERFIL_FOTO_URL` com uma URL `https://` ou coloque a imagem em `agendamento-web/public/images/perfil.webp` e defina `NEXT_PUBLIC_PERFIL_FOTO_URL=/images/perfil.webp`. Sem essa variável, o site exibe automaticamente um avatar neutro com as iniciais do profissional. |
| **Logotipo nos e-mails** | Defina `Email:LogoClaroUrl` e `Email:LogoEscuroUrl` (ou `EMAIL_LOGO_CLARO_URL` / `EMAIL_LOGO_ESCURO_URL` em produção) com URLs `https://` acessíveis publicamente (recomendado `360×150 px` PNG @2x). Sem essas variáveis, os e-mails usam o nome do profissional em tipografia serifada. |
| **Favicon** | Substitua `agendamento-web/src/app/icon.svg` (ou adicione `icon.png` / `apple-icon.png`). |
| **Paleta de cores** | Ajuste os tokens CSS em `agendamento-web/src/app/globals.css` (`:root` e `.dark`), as cores do checkout de cartão em `agendamento-web/src/app/components/PagamentoCartaoBrick.tsx` e os hexadecimais inline em `AgendamentoPsicologico.Agendamentos.Infrastructure/ExternalServices/Emails/EmailTemplateBuilder.cs`. |
| **Política de Privacidade (LGPD)** | Revise juridicamente o texto modelo em `agendamento-web/src/app/privacidade/page.tsx` antes de atender pacientes reais. |

---

## Passo 9 — Publicação em produção (VPS Linux)

Quando estiver tudo validado localmente, siga o [Guia de Publicação em Produção](deploy.md) para subir a stack com Docker Compose, HTTPS automático (Caddy ou Cloudflare Tunnel) e backup diário cifrado no Cloudflare R2.

---

## Problemas comuns (Troubleshooting)

| Sintoma | Causa provável | Como resolver |
|---|---|---|
| API não sobe: *"Chave de criptografia ausente"* | `Criptografia:Chaves:k1` vazia ou sem 32 bytes em Base64 | Gere com `openssl rand -base64 32` e preencha `Criptografia:Chaves:k1`. |
| `dotnet ef database update` falha com `28P01: password authentication failed` | `ApplicationDbContextFactory` usa `Password=postgres` se `ConnectionStrings__DefaultConnection` não estiver no ambiente | Passe `ConnectionStrings__DefaultConnection="..."` antes do comando `dotnet ef` (Passo 6.2). |
| Tela inicial mostra *"Não foi possível carregar a agenda"* | `GoogleCalendar:ServiceAccountJson` inválida/vazia, Google Calendar API desativada ou agenda não compartilhada | Verifique se a API está ativada no Google Cloud e se o `client_email` da Service Account foi adicionado nas configurações da agenda. |
| Login Google dá erro `redirect_uri_mismatch` | Redirect URI não cadastrada exatamente igual no Google Cloud | Cadastre `http://localhost:3000/api/auth/callback/google` (dev) ou `https://<WEB_DOMAIN>/api/auth/callback/google` (prod). |
| Usuário entra com Google mas não vê o botão **Painel Admin** | O e-mail logado não bate com `Psicologos.EmailLogin` / `ADMIN_EMAIL` | Confira `ADMIN_EMAIL` antes da primeira inicialização (ou atualize `"EmailLogin"` na tabela `"Psicologos"`). |
| Cartão de crédito não aparece no checkout | `NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY` vazia (ou não passada no `docker compose build`) | Defina a Public Key em `.env.local` (dev) ou `deploy/.env.prod` e refaça o build da imagem `web` em produção. |
| Webhook do Mercado Pago retorna `401 Unauthorized` | `MercadoPago:WebhookSecret` diferente da assinatura configurada no painel do MP | Copie novamente a assinatura secreta da aba **Webhooks** do Mercado Pago e reinicie a API. |
