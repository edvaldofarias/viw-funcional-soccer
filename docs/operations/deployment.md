# Publicação e operação

Destino: SmarterASP.NET com três sites IIS e um SQL Server já criado. O pipeline não provisiona infraestrutura, DNS, certificados, mídia ou contas.

## Hosts e roteamento

1. Criar três sites **exclusivos do VIW**, com pastas distintas. Não apontar para o site La Liga. Usar pools separados para MVC e API (ASP.NET Core 10 in-process). Confirmar suporte a URL Rewrite no site estático do Angular.
2. Configurar DNS, certificado válido e HTTPS obrigatório para `exemplo.com.br` (MVC), `api.exemplo.com.br` (API) e `admin.exemplo.com.br` (Angular). O Admin usa a raiz e o IIS reescreve rotas como `/players` para `index.html`. Os cookies da API continuam HttpOnly, Secure e SameSite Strict. Não compartilhar cookies pelo domínio inteiro.
3. No painel FTP, criar três contas com senhas diferentes, cada uma limitada à pasta de uma aplicação. Não usar a conta raiz. Cada conta deve enxergar a própria pasta como `/` e ter permissão para listar, criar, sobrescrever e excluir arquivos e criar subpastas.
4. No gerenciador de arquivos, criar uma pasta vazia de identificação em cada destino, conforme a tabela. Mantê-la entre publicações. O cliente não acrescenta `/api`, `/admin` ou `/viw` à raiz da conta.
5. Confirmar acesso do runner Windows do GitHub ao FTPS explícito (porta 21 e canais de dados passivos) e ao SQL Server, com TLS válido. Não liberar FTP sem criptografia nem desativar a verificação do certificado.

| Site | Raiz da conta no painel | Pasta de identificação no painel | Secrets de `production` |
| --- | --- | --- | --- |
| API | `/api` | `/api/viw-target-api` | `FTPS_API_USER`, `FTPS_API_PASSWORD` |
| Angular | `/admin` | `/admin/viw-target-admin` | `FTPS_ADMIN_USER`, `FTPS_ADMIN_PASSWORD` |
| MVC | `/viw` | `/viw/viw-target-mvc` | `FTPS_MVC_USER`, `FTPS_MVC_PASSWORD` |

## Configuração do GitHub

Em **Settings → Environments → production**, permitir somente a branch `main`. Cadastrar:

| Tipo | Nome | Valor |
| --- | --- | --- |
| Variable | `VIW_DOMAIN` | Domínio público em minúsculas, sem `https://`, `www`, porta ou barra, por exemplo `exemplo.com.br` |
| Variable | `FTPS_HOST` | Nome DNS do servidor FTP, sem protocolo, porta ou caminho. Usar o host coberto pelo certificado |
| Secret | Seis secrets FTPS da tabela acima | Copiar os logins completos exibidos pelo painel e as respectivas senhas. Não reutilizar as credenciais de Web Deploy |
| Secret | `VIW_DATABASE` | Conexão de execução da API, com privilégios mínimos |
| Secret | `VIW_REDIS` | TCP/TLS preferencial do MVC (`ConnectionStrings__Redis`): `SEU-ENDPOINT.upstash.io:6379,user=default,password=SUA_SENHA,ssl=True`. Use a senha TCP de leitura e escrita, não o token REST. |
| Secret | `UPSTASH_REDIS_REST_URL`, `UPSTASH_REDIS_REST_TOKEN` | Par opcional do MVC. Use a origem `https://SEU-ENDPOINT.upstash.io` e o token REST de leitura e escrita do mesmo banco, sem aspas. HTTPS (443) assume em falhas TCP ou quando `VIW_REDIS` está ausente. Sem os três, o cache fica desativado. |
| Secret | `VIW_MIGRATIONS_DATABASE` | Conexão ao **mesmo banco**, com permissão de alterar tabelas, índices, constraints e criar o schema `admin` |
| Variable | `ADMIN_BOOTSTRAP_ENABLED` | `false` normalmente. Usar `true` somente para criar o primeiro administrador |
| Secret | `ADMIN_BOOTSTRAP_EMAIL`, `ADMIN_BOOTSTRAP_PASSWORD` | Temporários, obrigatórios quando o bootstrap está ativo. Não são publicados no IIS |
| Secret | `VIW_VISITS_KEY` | Chave exclusiva de produção com pelo menos 32 caracteres, compartilhada por MVC e API para visitas, relatos da Wiki e avaliações |
| Secret | `VIW_MONITORING_API_KEY` | Opcional, de 32 a 512 caracteres. Somente API |
| Variable | `Media__Driver` | `Local` ou `R2`. Usado na API e no MVC. Sem configuração, o padrão é local |
| Variable | `Media__Bucket`, `Media__R2Endpoint` | Obrigatórias para `R2`. Somente API |
| Secret | `Media__AccessKeyId`, `Media__SecretAccessKey` | Obrigatórios para `R2`. Somente API |
| Variable | `VIW_GOOGLE_CLIENT_ID` | Login Google no MVC. Configurar junto com `VIW_GOOGLE_CLIENT_SECRET` e `VIW_VISITS_KEY` |
| Secret | `VIW_GOOGLE_CLIENT_SECRET`, `VIW_INSTAGRAM_ACCESS_TOKEN` | Integrações opcionais do MVC. Instagram independe do Google |
| Variable | `GRAFANA_OTLP_ENDPOINT` | Opcional. Endpoint OTLP da stack, por exemplo `https://otlp-gateway-prod-sa-east-1.grafana.net/otlp`. Somente API |
| Variable | `GRAFANA_OTLP_INSTANCE_ID` | Instance ID numérico exibido em **Configure OpenTelemetry**. Obrigatório com o endpoint |
| Secret | `GRAFANA_OTLP_TOKEN` | Token de Access Policy somente com `logs:write`, `metrics:write` e `traces:write`. Obrigatório com o endpoint |

Em **Settings → Secrets and variables → Actions → Variables**, definir a variável **do repositório** `DEPLOY_ENABLED=true` somente depois de revisar os destinos, as migrations e o backup. O GitHub avalia a condição antes de carregar o ambiente. A alteração da variável não dispara o deploy: o próximo push na `main` com o workflow atualizado inicia a validação. Para impedir novas publicações, usar `false`.

O script escreve as configurações de execução nos respectivos `web.config` da API e do MVC no diretório temporário do runner e no IIS. Restringir leitura e backups; não anexar pacotes configurados a artifacts nem versionar perfis. A conexão de migrations não vai para o IIS. O Angular recebe apenas a origem pública da API. Configurar separadamente no servidor chaves persistentes de Data Protection fora da publicação. Não guardar ajustes manuais no `web.config` gerado: ele é substituído a cada publicação.

## Primeiro administrador

1. Antes da primeira publicação, cadastrar os dois secrets temporários em `production` e definir `ADMIN_BOOTSTRAP_ENABLED=true`. Usar senha exclusiva com pelo menos 12 caracteres, maiúscula, minúscula, número e símbolo.
2. Após as duas migrations e antes de publicar os sites, o runner executa `dotnet Viw.WebApi.dll --bootstrap-admin --skip-existing` com a conexão de execução da API. Em banco sem usuários, cria os perfis, a conta, o vínculo de administrador e o evento de auditoria em uma transação. Se qualquer conta já existir, registra a decisão e prossegue sem alterar dados. Outras falhas interrompem o deploy.
3. Confirmar o acesso pelo Admin. Definir `ADMIN_BOOTSTRAP_ENABLED=false` e excluir `ADMIN_BOOTSTRAP_EMAIL` e `ADMIN_BOOTSTRAP_PASSWORD`. A mudança não exige republicação. Não usar o bootstrap para recuperar senha ou promover usuários.

## Worker

O Worker continua na validação existente, mas não é publicado. Não há sincronização automática com a fonte. A transferência inicial do banco local é uma operação separada: após as migrations, importar somente os dados revisados, preservando chaves e dependências. Não copiar contas, perfis, vínculos de acesso ou históricos de migrations nem substituir o banco já migrado. Conferir referências aos usuários locais e disponibilidade da mídia antes da carga.

Na carga inicial do VIW, conferir a conclusão do backup na hospedagem e comparar as migrations, colunas, constraints, índices e definições de prêmio. Pausar o Worker local apenas durante a captura consistente e reativá-lo em seguida. Não repetir a carga em tabelas já preenchidas.

- Carregar em uma transação, na ordem de dependência: `MediaAsset`, `Competition`, `ChampionshipEdition`, `EditionSource`, `Coach`, `Player`, `TeamEntry`, `SourcePlayer`, `PlayerIdentityLink`, `PlayerRegistration`, `CompetitionPhase`, `CompetitionGroup`, `CompetitionGroupTeam`, `CompetitionRound`, `Match`, `MatchSourceEvent`, `PlayerMatchStatistics` e `AwardGrant`.
- Reutilizar as definições de prêmio existentes com os mesmos IDs. Manter as constraints ativas, deixar o SQL Server gerar `RowVersion` e substituir apenas os valores não nulos de `LinkedBy`, `UnlinkedBy` e `DecidedBy` por `migracao-local`.
- Preservar administração, Home (incluindo Raio-X e instrutores), auditorias, filas, locks e históricos de importação do destino. Com o mesmo bucket R2, copiar apenas as referências de mídia. O JPEG de `SelectionPhoto` fica fora dessa carga.
- Comparar os valores por ID antes do commit e após a gravação. Em caso de divergência antes do commit, reverter a transação. Validar campeonatos, equipes, partidas, Wiki, imagens do R2 e visibilidade do Raio-X no ambiente publicado.

## Pipeline de publicação

1. O [workflow](../../.github/workflows/ci.yml) executa backend, MVC, Angular e Docker em paralelo. PRs não publicam. Em pushes na `main` com `DEPLOY_ENABLED=true`, o Admin para IIS e o MVC são empacotados sem segredos e reutilizados como artefatos da mesma execução (retenção de um dia). O job de produção exige sucesso de todos os jobs, é serializado e confere se o commit ainda é a ponta da `main`.
2. Gerar os três pacotes e executar o [script](../../.github/deploy/smarterasp.ps1). Antes de alterar o banco, o FluentFTP autentica as três contas, confere cada pasta de identificação, envia um arquivo temporário de três bytes, verifica o tamanho e o remove. Essa verificação não garante que o IIS liberará arquivos em uso.
3. Executar `dotnet ef database update` para `ViwDbContext` e depois `AdminIdentityDbContext`. Não há backup automático nem transação única entre os contextos. Revisar mudanças incompatíveis antes do merge: a API anterior ainda pode estar em operação.
4. Publicar API e conferir `/health/ready` e `/api/admin/session/csrf` com a origem do Admin. Publicar Angular com `index.html` por último e conferir `/players`. Publicar MVC e conferir `/health/live`. A transferência verifica o tamanho de cada arquivo, ignora `.well-known` e símbolos `.pdb` e não espelha exclusões. Revisar arquivos obsoletos periodicamente.
5. Após o primeiro deploy, conferir login, gravação com CSRF, consulta pública e fotos no navegador. Em caso de falha, verificar os passos já concluídos antes de repetir; não há rollback automático.

Durante a transferência da API e do MVC, `app_offline.htm` pausa a aplicação. O IIS exibe a [página de manutenção](../../.github/deploy/app_offline.htm), em UTF-8 e sem dependências externas. Enquanto o aviso estiver ativo, o JavaScript aciona “Tentar novamente” a cada 10 segundos. O link também funciona manualmente sem JavaScript e abre o mesmo endereço por GET, sem reenviar formulários.

Se o envio falhar, o arquivo permanece para evitar iniciar uma versão incompleta. Corrigir a causa e repetir a publicação, ou restaurar o pacote completo antes de retirar `app_offline.htm` manualmente. Rollback do pacote não desfaz migrações automaticamente. Planejar compatibilidade e recuperação dos dados antes de mudanças destrutivas.

O [envio incremental](../../.github/deploy/publish-files.ps1) compara SHA-256 do pacote final, inclusive `web.config`, com `viw-target-<site>/sha256-v1.config` no FTPS. O manifesto guarda caminhos e hashes, não o conteúdo. Sem mudanças, não há pausa nem reenvio; as verificações HTTP continuam. A versão informativa dos binários publicados não inclui o SHA do commit para evitar alterações artificiais. Consulte a execução do Actions para identificar o commit.

O primeiro envio, um manifesto ausente ou uma manutenção interrompida exigem envio completo. O script invalida o manifesto antes de alterar arquivos e só grava o novo após o envio. O manifesto não detecta alterações manuais no servidor. Após restauração externa, divergência ou manifesto corrompido, defina a variável `FORCE_FULL_DEPLOY=true` em `production`, execute novamente o pipeline da ponta da `main` e remova a variável. Se os artefatos expiraram, reexecute todos os jobs.

### Verificação opcional do Web Deploy

Em **Actions → Validate Web Deploy (dry run) → Run workflow**, selecione `main`. O [workflow manual](../../.github/workflows/validate-webdeploy.yml) usa as variáveis `WEBDEPLOY_HOST` (DNS sem porta), `API_SITE`, `ADMIN_SITE`, `MVC_SITE` (nomes IIS) e os secrets `WEBDEPLOY_USER` e `WEBDEPLOY_PASSWORD` de `production`. Simula `contentPath` com um arquivo local de teste, TLS na porta 8172, `-whatif` e `DoNotDeleteRule`. Não publica, não pausa sites, não acessa o banco e não bloqueia o FTPS. Sucesso não comprova permissão de escrita ou substituição de DLLs em uso. Em `ERROR_USER_UNAUTHORIZED`, conferir credenciais e autorização por site com a hospedagem.

## Operação

Monitorar falhas repetidas, tarefas abandonadas, atraso de atualização, concorrência e consumo de storage. Manter backups de banco e mídia com restauração testada. Separar detalhes operacionais autenticados de health checks públicos mínimos.

### Disponibilidade com Grafana Cloud

O Grafana Cloud chama os mesmos endereços públicos que o pipeline verifica após publicar. Os checks sintéticos não precisam de agente no IIS nem de variáveis no GitHub. Use o valor existente de `VIW_DOMAIN` para montar as URLs.

1. Crie a conta no [Grafana Cloud](https://grafana.com/auth/sign-up/create-user/) e abra a stack. Confira a franquia do plano antes de agendar os checks.
2. Em **Testing & synthetics → Synthetics → Create new check**, escolha **API Endpoint → HTTP**. Crie um check separado para cada destino:

   | Nome | URL HTTPS (substitua `SEU_DOMINIO`) | O que verifica |
   | --- | --- | --- |
   | `viw-mvc-live` | `https://SEU_DOMINIO/health/live` | O processo do portal responde. |
   | `viw-api-ready` | `https://api.SEU_DOMINIO/health/ready` | A API responde e o check de prontidão do SQL Server passa. |
   | `viw-admin-web` | `https://admin.SEU_DOMINIO/players` | O IIS serve a rota do Angular. Não testa login nem chamadas à API. |

3. Use `GET`, exija status 2xx, marque **Fail if SSL is not present** e use timeout de 10 segundos. Use a sonda de São Paulo com intervalo de 5 minutos. Execute **Test** antes de salvar.
4. Se habilitar alertas, configure um contato e confirme a entrega. Considere a pausa do MVC e da API durante o deploy ao definir quantas falhas consecutivas devem gerar uma notificação.

### Logs, traces e métricas da API

A API envia telemetria por OpenTelemetry (OTLP) somente quando `OTEL_EXPORTER_OTLP_ENDPOINT` existe. Sem essa configuração, desenvolvimento, testes e Compose não mudam. O MVC e o Worker não são instrumentados.

1. Na stack, abra **Connections → OpenTelemetry (OTLP)** ou **Configure OpenTelemetry**. Copie o endpoint e o Instance ID. Gere um token de Access Policy somente com escrita de logs, métricas e traces.
2. Cadastre `GRAFANA_OTLP_ENDPOINT`, `GRAFANA_OTLP_INSTANCE_ID` e `GRAFANA_OTLP_TOKEN` em `production`. O script de deploy valida os três juntos, monta `OTEL_EXPORTER_OTLP_HEADERS` com autenticação Basic e grava as variáveis `OTEL_*` somente no `web.config` da API.
3. Após o deploy, confira em **Explore**:
   - Logs (Loki): `{service_name="viw-api"}`. Inclui mensagem formatada, escopos e exceções do `ILogger`.
   - Traces (Tempo): requisições HTTP com spans filhos do SQL Server. `db.query.text` contém o SQL parametrizado do EF Core, sem valores dos parâmetros. `/health` não gera traces.
   - Métricas (Prometheus): duração HTTP, `db.client.operation.duration`, chamadas `HttpClient` e runtime .NET.

Não ative `OTEL_DOTNET_EXPERIMENTAL_SQLCLIENT_ENABLE_TRACE_DB_QUERY_PARAMETERS`: ela envia valores de parâmetros, que podem conter dados pessoais. Para desativar a telemetria, remova as três configurações e publique novamente.

Preservar o site La Liga existente durante o desenvolvimento desta plataforma. Migração de dados e domínio exige plano próprio; não substituir produção como efeito colateral de preparar o repositório.
