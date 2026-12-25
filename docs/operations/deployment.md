# Publicação e operação

Destino: SmarterASP.NET com três sites IIS e um SQL Server já criado. O pipeline não provisiona infraestrutura, DNS, certificados, mídia ou contas.

## Hosts e roteamento

1. Criar três sites **exclusivos do VIW**, com pastas distintas. Não apontar para o site La Liga. Usar pools separados para MVC e API (ASP.NET Core 10 in-process). Confirmar suporte a URL Rewrite no site estático do Angular.
2. Configurar DNS, certificado válido e HTTPS obrigatório para `exemplo.com.br` (MVC), `api.exemplo.com.br` (API) e `admin.exemplo.com.br` (Angular). O Admin usa a raiz e o IIS reescreve rotas como `/players` para `index.html`. Os cookies da API continuam HttpOnly, Secure e SameSite Strict. Não compartilhar cookies pelo domínio inteiro.
3. Confirmar que os três perfis VSWebDeploy usam o mesmo servidor, porta 8172, usuário e senha, com permissão de `contentPath`. Se forem diferentes, não ativar este fluxo antes de adaptar os destinos. O nome IIS é o **Nome do site** do perfil, não o subdomínio.
4. Confirmar acesso do runner Windows do GitHub ao Web Deploy e ao SQL Server, com TLS válido e permissões restritas. Se houver restrição de IP, usar um runner autorizado; não abrir o banco indiscriminadamente.

## Configuração do GitHub

Em **Settings → Environments → production**, permitir somente a branch `main`. Cadastrar:

| Tipo | Nome | Valor |
| --- | --- | --- |
| Variable | `VIW_DOMAIN` | Domínio público em minúsculas, sem `https://`, `www`, porta ou barra, por exemplo `exemplo.com.br` |
| Variable | `WEBDEPLOY_HOST` | Apenas o host da URL de serviço, sem protocolo, porta ou caminho |
| Variable | `MVC_SITE`, `API_SITE`, `ADMIN_SITE` | Três variáveis, uma para cada nome IIS |
| Secret | `WEBDEPLOY_USER`, `WEBDEPLOY_PASSWORD` | Credenciais de publicação, uma por segredo |
| Secret | `VIW_DATABASE` | Conexão de execução da API, com privilégios mínimos |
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

Em **Settings → Secrets and variables → Actions → Variables**, definir a variável **do repositório** `DEPLOY_ENABLED=true` somente depois de revisar os destinos, as migrations e o backup. O GitHub avalia a condição antes de carregar o ambiente. A alteração da variável não dispara o deploy: o próximo push na `main` com o workflow atualizado inicia a validação. Para impedir novas publicações, usar `false`.

O script escreve as configurações de execução nos respectivos `web.config` da API e do MVC no diretório temporário do runner e no IIS. Restringir leitura e backups; não anexar pacotes configurados a artifacts nem versionar perfis. A conexão de migrations não vai para o IIS. O Angular recebe apenas a origem pública da API. Configurar separadamente no servidor chaves persistentes de Data Protection fora da publicação. Não guardar ajustes manuais no `web.config` gerado: ele é substituído a cada publicação.

## Primeiro administrador

1. Antes da primeira publicação, cadastrar os dois secrets temporários em `production` e definir `ADMIN_BOOTSTRAP_ENABLED=true`. Usar senha exclusiva com pelo menos 12 caracteres, maiúscula, minúscula, número e símbolo.
2. Após as duas migrations e antes de publicar os sites, o runner executa `dotnet Viw.WebApi.dll --bootstrap-admin --skip-existing` com a conexão de execução da API. Em banco sem usuários, cria os perfis, a conta, o vínculo de administrador e o evento de auditoria em uma transação. Se qualquer conta já existir, registra a decisão e prossegue sem alterar dados. Outras falhas interrompem o deploy.
3. Confirmar o acesso pelo Admin. Definir `ADMIN_BOOTSTRAP_ENABLED=false` e excluir `ADMIN_BOOTSTRAP_EMAIL` e `ADMIN_BOOTSTRAP_PASSWORD`. A mudança não exige republicação. Não usar o bootstrap para recuperar senha ou promover usuários.

## Worker

O Worker continua na validação existente, mas não é publicado. Não há sincronização automática com a fonte. A transferência inicial do banco local é uma operação separada: após as migrations, importar somente os dados revisados, preservando chaves e dependências. Não copiar contas, perfis, vínculos de acesso ou históricos de migrations nem substituir o banco já migrado. Conferir referências aos usuários locais e disponibilidade da mídia antes da carga.

## Pipeline de publicação

1. O [workflow](../../.github/workflows/ci.yml) exige sucesso da CI. PRs não publicam. O job de produção é serializado e confere se o commit ainda é a ponta da `main`.
2. Gerar os três pacotes e executar o [script](../../.github/deploy/smarterasp.ps1). Ele simula os três destinos com `-whatif` antes de alterar o banco.
3. Executar `dotnet ef database update` para `ViwDbContext` e depois `AdminIdentityDbContext`. Não há backup automático nem transação única entre os contextos. Revisar mudanças incompatíveis antes do merge: a API anterior ainda pode estar em operação.
4. Publicar API e conferir `/health/ready` e `/api/admin/session/csrf` com a origem do Admin. Publicar Angular e conferir `/players`. Publicar MVC e conferir `/health/live`. Web Deploy preserva arquivos ausentes no pacote; revisar arquivos obsoletos periodicamente.
5. Após o primeiro deploy, conferir login, gravação com CSRF, consulta pública e fotos no navegador. Em caso de falha, verificar os passos já concluídos antes de repetir; não há rollback automático.

Rollback do pacote não desfaz migrações automaticamente. Planejar compatibilidade e recuperação dos dados antes de mudanças destrutivas.

## Operação

Monitorar falhas repetidas, tarefas abandonadas, atraso de atualização, concorrência e consumo de storage. Manter backups de banco e mídia com restauração testada. Separar detalhes operacionais autenticados de health checks públicos mínimos.

Preservar o site La Liga existente durante o desenvolvimento desta plataforma. Migração de dados e domínio exige plano próprio; não substituir produção como efeito colateral de preparar o repositório.
