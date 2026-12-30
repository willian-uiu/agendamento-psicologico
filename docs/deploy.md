# Guia de Publicação em Produção (VPS Linux + Docker Compose)

Este guia descreve como publicar o **Agendamento Psicológico** em qualquer VPS Linux (Ubuntu/Debian) usando Docker Compose, com duas opções prontas de entrada HTTPS:

- **Opção A — Caddy (`INGRESS_PROFILE=caddy`):** HTTPS automático via Let's Encrypt diretamente na VPS (portas 80/443 abertas).
- **Opção B — Cloudflare Tunnel (`INGRESS_PROFILE=cloudflare`):** Zero portas de entrada abertas na VPS; tráfego entra criptografado pelo túnel da Cloudflare.

---

## 1. Pré-requisitos (antes do primeiro deploy)

> Para instruções passo a passo de como criar cada credencial (Google Cloud OAuth, Service Account do Calendar, Mercado Pago Orders/Webhook, SMTP e chave AES-256-GCM), consulte o [Guia Detalhado de Configuração](configuracao.md).

1. **Domínios DNS:** aponte dois subdomínios para a VPS (ou para o Cloudflare Tunnel):
   - Front: `agendamento.seudominio.com.br`
   - API: `agendamento-api.seudominio.com.br`
2. **Google Cloud OAuth:**
   - Crie um ID do cliente OAuth (Aplicativo da Web) e publique a tela de consentimento (*Publish app*).
   - Cadastre o Redirect URI: `https://agendamento.seudominio.com.br/api/auth/callback/google`.
3. **Google Calendar (conta de serviço):**
   - Habilite a Google Calendar API, gere a chave JSON da conta de serviço e compartilhe a agenda do consultório com o e-mail dessa conta (permissão de editar eventos).
4. **Mercado Pago:**
   - Gere o `AccessToken` de produção, configure o webhook para `https://agendamento-api.seudominio.com.br/api/Pagamentos/webhook` e copie o `WebhookSecret`.
   - Opcional: copie também a Public Key (`APP_USR-...`) para habilitar pagamento por cartão de crédito no checkout (quando vazia, o site opera apenas com Pix).
5. **SMTP (e-mails transacionais):**
   - Configure um provedor SMTP (Resend, Brevo, Amazon SES ou Gmail com senha de app).
6. **GitHub Actions (opcional — apenas se preferir publicar imagens no GHCR em vez de buildar na VPS):**
   - Em **Settings → Secrets and variables → Actions → Variables**, crie:
     - `NEXT_PUBLIC_API_URL` com valor `https://agendamento-api.seudominio.com.br`
     - `NEXT_PUBLIC_MERCADOPAGO_PUBLIC_KEY` (opcional, para cartão de crédito)
     - `NEXT_PUBLIC_PERFIL_FOTO_URL` (opcional, para foto do profissional no hero)
   - Dispare o workflow `Release Images (GHCR)` manualmente na aba **Actions**.

---

## 2. Preparação da VPS Linux

```bash
# 1. Atualize o sistema e instale Docker + plugin Compose + ferramentas de backup
sudo apt update && sudo apt upgrade -y
sudo apt install -y ca-certificates curl gnupg age awscli ufw

# Instale o Docker Engine oficial (https://docs.docker.com/engine/install/)
curl -fsSL https://get.docker.com | sudo sh
sudo usermod -aG docker "$USER"
# Saia e entre novamente no SSH para aplicar o grupo docker

# 2. Firewall (UFW)
sudo ufw default deny incoming
sudo ufw default allow outgoing
sudo ufw allow OpenSSH
# Se usar INGRESS_PROFILE=caddy, libere 80 e 443 (se usar cloudflare, NÃO libere):
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
sudo ufw enable
```

---

## 3. Configuração dos Segredos na VPS

```bash
git clone https://github.com/willian-uiu/agendamento-psicologico.git /opt/agendamento
cd /opt/agendamento

cp deploy/.env.prod.example deploy/.env.prod
chmod 600 deploy/.env.prod
nano deploy/.env.prod
```

Gere chaves fortes (exclusivas de produção):
```bash
# POSTGRES_PASSWORD
openssl rand -base64 24
# NEXTAUTH_SECRET e CRIPTOGRAFIA_CHAVE_K1 (execute duas vezes — chaves distintas!)
openssl rand -base64 32
```

> **Guarde `CRIPTOGRAFIA_CHAVE_K1` em um gerenciador de senhas fora da VPS.** Sem ela, dados criptografados (CPF, telefone, endereço, evoluções clínicas) não podem ser recuperados.

Se escolher **Cloudflare Tunnel (`INGRESS_PROFILE=cloudflare`)**, configure no painel Zero Trust → Networks → Tunnels duas rotas públicas apontando para a rede interna do Docker:
- `agendamento.seudominio.com.br` → `http://web:3000`
- `agendamento-api.seudominio.com.br` → `http://api:8080`

---

## 4. Deploy

### Via build local direto na VPS *(mais simples para auto-hospedagem)*
```bash
./deploy/deploy.sh --build
```

### Ou via imagens pré-construídas no seu GHCR
```bash
# Faça login no GHCR uma única vez com um PAT (escopo read:packages)
echo "<SEU_PAT_READ_PACKAGES>" | docker login ghcr.io -u <SEU_USUARIO_GITHUB> --password-stdin

# Deploy da versão mais recente ou de um SHA específico (ex.: sha-abc1234)
./deploy/deploy.sh
# ou:
./deploy/deploy.sh sha-abc1234
```

O script `deploy/deploy.sh`:
1. Valida que `deploy/.env.prod` está protegido (`chmod 600`);
2. Sobe e aguarda o PostgreSQL saudável;
3. Executa o container `migrator` (aborta o deploy se alguma migration falhar);
4. Atualiza `api`, `web` e o ingress (`caddy` ou `cloudflared`);
5. Verifica o healthcheck `/health` da API.

Teste após o deploy:
```bash
curl -fsS https://agendamento-api.seudominio.com.br/health
# Esperado: {"status":"ok"}
```

---

## 5. Backup Diário Cifrado no Cloudflare R2

1. Na sua máquina local (**offline**, nunca na VPS), gere o par de chaves `age`:
   ```bash
   age-keygen -o backup-key.txt
   ```
   - Guarde `backup-key.txt` (chave privada) no seu cofre de senhas.
   - Coloque apenas a **chave pública** (`age1...`) em `BACKUP_AGE_PUBLIC_KEY` no `deploy/.env.prod`.
2. Teste o backup manualmente:
   ```bash
   /opt/agendamento/deploy/backup-r2.sh
   ```
3. Agende no `crontab -e` (todo dia às 03:00):
   ```cron
   0 3 * * * /opt/agendamento/deploy/backup-r2.sh >> /var/log/agendamento-backup.log 2>&1
   ```
4. **Teste de restauração (faça antes do go-live):**
   ```bash
   age -d -i backup-key.txt AgendamentoPsiDb-YYYYMMDDTHHMMSSZ.dump.age > restore.dump
   docker exec -i agendamentopsi_db pg_restore -U "$POSTGRES_USER" -d banco_teste --clean --if-exists < restore.dump
   ```
