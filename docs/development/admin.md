# Administração da VIW

## Estrutura e execução

`frontend/viw-admin` contém somente o Angular, inclusive dependências e testes. `frontend/mvc` contém todo o .NET do frontend: solução, SDK, propriedades, portal MVC e testes. A API administrativa continua no backend.

No Compose, a Web API serve o Admin em `/admin/`, na mesma origem de `/api/admin`. Em desenvolvimento, o proxy Angular encaminha `/api` para a API local. Na [publicação em três sites](../operations/deployment.md), o Angular usa `/` e lê a origem da API da meta `viw-api`. A API permite CORS com credenciais somente para `Admin:Origin`. Os dois subdomínios precisam usar HTTPS no mesmo domínio registrável para manter `SameSite=Strict`.

## Aparência

O layout usa o CSS do AdminLTE 4 (já inclui Bootstrap 5) e Bootstrap Icons via `@ng-icons`, sem CDN. O Angular controla o menu e as preferências sem carregar o JavaScript do AdminLTE. No primeiro acesso, o tema segue a preferência de cor do sistema. Na barra superior, use o sol ou a lua para alternar entre claro e escuro. Em **Aparência**, escolha também a cor de destaque e o formato dos botões. Ações de exclusão de identidade mantêm a cor de alerta. As preferências são locais ao navegador e à origem (`localStorage`, prefixo `viw.admin.`), não à conta. O menu começa recolhido em telas de até 960 px.

O indicador global cobre a tela inteira durante a navegação e as requisições do `HttpClient`, incluindo consultas simultâneas. O anel ao redor do logo fica estático quando o sistema solicita movimento reduzido. Em **Jogadores** e **Técnicos**, o formulário abre em uma janela centralizada. Durante o salvamento, o botão indica o progresso e o fechamento fica bloqueado. Em caso de erro, a janela mantém os dados digitados.

## Exibir ou ocultar o RAIO-X

Em **Administração → RAIO-X** (`/admin/raio-x`), marque ou desmarque **Exibir RAIO-X no portal** e clique em **Salvar alteração**. Somente `Administrator` pode consultar e salvar essa configuração. O padrão é ativo. Quando desativado, o menu desaparece do cabeçalho e do rodapé e os links diretos da galeria e dos perfis retornam 404. A alteração vale na próxima requisição e não apaga o histórico.

`GET` e `PUT /api/admin/raio-x` usam a versão da linha de publicação. O `PUT` exige CSRF e registra a alteração na auditoria. Em caso de conflito, clique em **Recarregar** antes de editar novamente. A opção `RaioXEnabled` fica no JSON de `HomePublication`, mas não depende de **Home ativa** nem muda a versão editorial da Home. Publicar a Home preserva a opção.

## Publicar a Home

Em **Modelo da página inicial**, escolha **Institucional** (padrão) ou **Lendas da VIW** e clique em **Salvar Home**. O modelo fica no campo `LegendsHome` do JSON da publicação, sem migration. Lendas usa os jogadores públicos da Wiki e os contatos habilitados em Instagram e WhatsApp. As demais seções continuam editáveis para a versão institucional. Para visualizar Lendas sem publicar, abra `/?previa=lendas` no portal com a Home ativa. A prévia usa os contatos já publicados.

Em **Administração → Home** (`/admin/home`), somente `Administrator` pode editar a página inicial. **Home ativa** controla a página inteira. Abra cada seção para editar o conteúdo e marque **Exibir seção** para ativá-la. A ordem das seções é fixa. As setas alteram a ordem dos cartões de Treinos e Explore (até 20 por seção), das unidades e dos professores (até 50 de cada). As três assinaturas da abertura e o destaque de Sobre a VIW têm quantidade fixa.

- **Unidades:** informe todos os dados do endereço e os horários, uma linha por dia. Exemplo: `Terça: 19h às 20h, 20h às 21h`.
- **Professores:** selecione técnicos existentes, sem repetir, ou use **Cadastrar novo professor** mesmo com a lista vazia. Confira o endereço sugerido a partir do nome. **Cadastrar e adicionar** grava o técnico imediatamente e seleciona-o na lista em edição. **Salvar Home** publica o vínculo, a função, a biografia e a foto. Remover o professor da Home não apaga o técnico. Os professores ilustrativos aparecem apenas antes da primeira publicação. Salvar a lista vazia oculta a seção.
- **Fotos:** selecione um arquivo local, ajuste zoom e posição X/Y e clique em **Aplicar foto**. O navegador gera um JPEG de até 300.000 bytes (unidade: 960 × 360; professor: 480 × 480). Cancelar o recorte preserva a foto anterior. Remover foto limpa a referência e o conteúdo. Só **Salvar Home** envia as alterações.
- **Explore:** use caminhos locais iniciados por `/` (não `//`) ou endereços HTTPS. Informe o Instagram sem `@`. Para WhatsApp, use 8 a 15 dígitos com DDI, sem zero inicial. Para preservar o link anterior, deixe número e mensagem vazios.

O editor carrega `GET /api/admin/home` e os técnicos de `/api/admin/coaches`. **Salvar Home** envia a página inteira por `PUT /api/admin/home`, com versão e CSRF. A resposta atualiza a versão e as referências das fotos (`GET /api/admin/home/photos/{id}`). Se ultrapassar 16 MB, aplique e salve as fotos em etapas. Em conflito de versão, copie as edições pendentes antes de recarregar e reaplicá-las. Não há salvamento automático.

## Encerrar um campeonato

Em **Administração → Campeonatos**, o perfil `Administrator` seleciona uma edição e confere o campeão previsto e a quantidade de partidas encerradas e pendentes. **Forçar encerramento** exige confirmação e motivo de 5 a 200 caracteres. Não há escolha livre do campeão. A prévia usa a mesma classificação do portal para edições encerradas: ordem oficial antes da decisão por placar ou pênaltis. Sem ordem oficial, a campanha acumulada de várias fases não basta. Partidas pendentes, ausência de jogos encerrados ou de campeão único impedem a ação.

`GET /api/admin/championships/{id}/closure` fornece a prévia. O `POST` na mesma rota exige CSRF, versão e identificação do campeão exibido. A API recalcula o resultado em transação serializável e grava `ChampionshipEdition.Status = Archived` e a auditoria em `AuditEntry`. Em conflito, atualize a prévia. Não há migration, alteração de placar ou escrita no Copa Fácil. O encerramento também habilita as regras existentes para pódios, artilharia e cartões de edições arquivadas.

O Worker importa o encerramento oficial no próximo ciclo habilitado, sem reabrir a edição local. A equipe campeã continua derivada dos resultados, não da auditoria. Consulte o [contrato do Copa Fácil](../integrations/copa-facil.md).

## Banco e primeiro acesso

Não há migrations automáticas no startup e não há cadastro público. Faça backup e aplique os dois conjuntos de migrations de maneira controlada. `ViwDbContext` contém os dados esportivos e as categorias oficiais; `AdminIdentityDbContext` contém contas, perfis e eventos no schema `admin`, com histórico próprio `admin.__AdminMigrationsHistory`.

Com SDK .NET 10 e EF CLI 10, configure `ConnectionStrings__ViwDatabase` no ambiente ou User Secrets, sem versionar a senha:

```sh
cd backend
dotnet tool restore
dotnet ef database update --project src/Viw.Infrastructure --context ViwDbContext
dotnet ef database update --project src/Viw.WebApi --context AdminIdentityDbContext
cd ..
```

O manifesto da ferramenta está em `backend/.config/dotnet-tools.json`. Use `dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json` para restaurar; execute a partir de `backend` para usar EF 10 do manifesto, em vez da ferramenta global antiga. A fábrica de design das migrations usa a variável de ambiente da conexão.

Para criar **somente a primeira conta**, configure temporariamente `Admin__BootstrapEmail` e `Admin__BootstrapPassword` via ambiente ou `Admin:BootstrapEmail`/`Admin:BootstrapPassword` via User Secrets da API. A senha exige 12 caracteres, maiúscula, minúscula, número e símbolo. Não há valores padrão.

```sh
dotnet run --project backend/src/Viw.WebApi -- --bootstrap-admin
```

O comando manual encerra após criar a conta e recusa executar se qualquer conta já existir. No [deploy de produção](../operations/deployment.md#primeiro-administrador), `ADMIN_BOOTSTRAP_ENABLED=true` habilita a execução com `--skip-existing`: se já houver conta, o comando registra a decisão e encerra com sucesso. Nenhum dos modos reseta senhas ou promove contas existentes. Remova as configurações de bootstrap após usá-lo. O Admin cria os acessos seguintes; cada usuário pode trocar a própria senha. Recuperação por e-mail, MFA e edição de perfis de contas existentes ainda não foram implementadas; não são simuladas pela interface.

## Permissões e sessão

- **Administrator:** publicação da Home, cadastros esportivos, auditoria, criação de contas e bloqueio/liberação de acessos.
- **Editor:** jogadores, vínculos de identidade, técnicos, designações, prêmios, seleções e leitura da auditoria esportiva. Não gerencia contas.
- Cookie de sessão HttpOnly, SameSite Strict, HTTPS obrigatório em produção e duração máxima de oito horas. Senhas são hashes do ASP.NET Core Identity, sem armazenamento no Angular.
- Login limitado por endereço remoto e bloqueio temporário da conta após cinco falhas. A chave do monitoramento do Worker **não** autentica o Admin.
- Mutações exigem token CSRF no cabeçalho `X-VIW-CSRF`. O cliente obtém `/api/admin/session/csrf` antes do login e novamente após mudanças da sessão.
- Bloqueio de conta invalida sessões existentes; não é permitido bloquear a própria conta. O perfil existente não pode ser trocado nesta primeira interface: criar o novo acesso adequado e bloquear o anterior preserva a trilha.
- Persistir as chaves de Data Protection em `Admin__DataProtectionKeysPath`, com acesso restrito e backup. O Compose usa volume próprio, acessível ao usuário do contêiner. Para múltiplas instâncias, compartilhar as mesmas chaves. Não usar a chave de monitoramento como senha administrativa.

## Relatos da Wiki

**Editor** e **Administrator** acessam `/admin/wiki-reports` pelo menu **Relatos da Wiki** ou pelo sino do cabeçalho. O contador consulta `GET /api/admin/wiki-reports/unread` ao entrar, a cada 60 segundos e após leitura ou finalização. Essa consulta não abre o indicador de carregamento. Se falhar, o sino continua disponível sem número até a próxima atualização.

- A lista usa cartões e paginação da API (`GET /api/admin/wiki-reports?page=1`, com `status` opcional). Selecione **Todos**, **Enviado**, **Lido**, **Resolvido** ou **Fechado**. Use **Atualizar** para buscar novos relatos sem mudar o filtro.
- **Ver detalhes** registra a leitura (`POST /api/admin/wiki-reports/{id}/read`) sem reabrir relatos finalizados. Confira o jogador, os dados enviados e o histórico em horário de Brasília. O link abre a Wiki pelo ID em outra aba. Configure `Site:PublicBaseUrl` na Web API e no MVC com a mesma origem pública do portal (`VIW_PUBLIC_BASE_URL` no Compose, padrão local `http://localhost:5081/`).
- **Resolver** e **Fechar sem correção** exigem justificativa de até 3.000 caracteres. **Nenhuma das ações altera a Wiki.** Faça as correções necessárias separadamente. O histórico mostra o resultado, a data, o responsável e a justificativa retornados pela API.
- Se `POST /api/admin/wiki-reports/{id}/finish` retornar `409`, o painel mantém o texto para consulta e impede novo envio. Use **Voltar à lista** e confira o estado atualizado antes de decidir como prosseguir.

## Gestão esportiva

**Jogadores:** pesquisa, nome e slug oficiais. Os nomes originais ficam na fonte. Slugs precisam ser únicos. O contrato também aceita foto oficial como referência a asset público já cadastrado; a tela preserva a imagem atual. Upload de novas fotos e entrega pública do storage continuam na etapa de mídia.

Em **Editar cadastro**, confira foto, nome de origem, equipes e posição por campeonato. **Remover** e **Desfazer** alteram apenas a seleção até salvar. Para adicionar, busque por nome, apelido ou campeonato entre os cadastros livres. Para substituir, remova o vínculo da mesma edição antes de adicionar o correto. Mantenha pelo menos um cadastro e no máximo um por edição. Informe o motivo e salve. Quando a seleção muda, `PUT /api/admin/players/{id}` recebe `sourceIds` com a lista completa e grava perfil, vínculos e auditoria na mesma transação. Sem `sourceIds`, mantém os vínculos existentes.

Em **Relatos da Wiki**, **Editar jogador e vínculos** abre `/admin/players?playerId={id}` em uma nova aba com o modal preenchido por `GET /api/admin/identities/{id}`. O relato permanece aberto na aba original para registrar a decisão após a correção.

**Visitas** (`/admin/visits`): apenas Administrator. Aplique a migration administrativa `AddVisits`. Para coletar páginas do portal, defina `VIW_VISITS_KEY` no `.env` com pelo menos 32 caracteres aleatórios, compartilhados somente por MVC e Web API. Recrie os dois serviços. Não publique `/internal/visits` no túnel. Sem a chave, o MVC não envia visitas e a API recusa a ingestão. A coleta do Admin usa a sessão autenticada e CSRF.

O filtro **Período** abre em **Últimas 12 horas**. As opções de 30 minutos, 1, 3, 6 e 12 horas e 1 dia (24 horas) são janelas móveis até o instante da consulta (`GET /api/admin/visits?minutes=30..1440`). **Hoje**, **Últimos 7 dias** e **Últimos 30 dias** usam dias de calendário de Brasília (`?days=1..30`). Métricas, visitas por dia, rankings e atividade recente respeitam o mesmo período.

**Termos mais buscados** mostra até 50 termos dos formulários da Wiki (incluindo o atalho em Lendas) e das Estatísticas históricas, ordenados por quantidade no período. Conta buscas sem resultado, mas não termos vazios ou a navegação da paginação. Recarregar ou compartilhar a URL de um formulário já enviado pode contar outra busca. O Admin mostra apenas as contagens agregadas, não o termo por sessão na atividade recente.

Os rankings **Páginas do portal**, **Copas mais vistas** e **Jogadores na Wiki** mostram os cinco primeiros resultados por visualizações. **Ver mais** exibe todos os itens do período selecionado naquele cartão e **Ver menos** volta aos cinco primeiros. Os links abrem o portal em outra aba quando `Site:PublicBaseUrl` está configurado na API. A Wiki agrupa por slug e exibe o nome atual do jogador ou “Perfil indisponível” se não houver correspondência. Os três rankings mostram as contagens inteiras alinhadas à direita, sem quebra de linha.

Na **Atividade recente**, a coluna **Página** abre a página visitada: as do portal em outra aba (com `Site:PublicBaseUrl`) e as do Admin na própria aplicação. Para perfis da Wiki, o link mostra o nome do jogador (`playerName`) e a URL logo abaixo. Eventos de login não têm link.

O relatório agrupa visualizações por dia de Brasília e sessões de navegador (cookie aleatório HttpOnly `Viw.Visit`, renovado por 30 minutos). Ativas = sessões com visualização ou login aceito em cinco minutos. Não são pessoas únicas nem conexões abertas. Os horários de entrada e última atividade são do período selecionado; só a grade é limitada aos 500 eventos mais recentes. Login recusado refere-se à tentativa avaliada pelo Identity, não a requisições barradas antes dele. A conta é exibida apenas em eventos autenticados. País e cidade dependem dos cabeçalhos da borda e não comprovam identidade.

`admin.Visits` guarda `Id` (bigint identity, PK), `AtUtc` (datetime2 UTC, indexado), `Visitor` (uniqueidentifier aleatório), `UserId` (uniqueidentifier opcional, FK indexada para `admin.AspNetUsers`, 1:N, SET NULL), `Event` (nvarchar 24), `Path` (nvarchar 400, sem query), `Device` (nvarchar 64), `Location` (nvarchar 100, opcional) e `SearchTerm` (nvarchar 100, opcional, sem default e sem índice próprio). A migration administrativa `AddVisitSearchTerm` adiciona a coluna sem preencher visitas antigas. A API grava o termo sem espaços nas pontas e em minúsculas; não guarda os demais parâmetros. Não armazena IP nem agente bruto. Limpeza no início da API e a cada hora para eventos com mais de 30 dias. A tabela não substitui auditoria nem inclui logs antigos. Termos são texto livre e podem conter dados pessoais: revise o aviso de privacidade e a base legal antes de ativar em produção.

**Unir jogadores:** escolha um cadastro, filtrando por copa. O assistente percorre as demais copas: escolha um jogador ou nenhum em cada etapa. Nomes diferentes podem ser pesquisados. Revise os cadastros e escolha o nome final; não é necessário motivo. Um único cadastro também pode criar a pessoa. Para editar, abra qualquer cadastro já vinculado; adicione ou remova cadastros e salve. Excluir a pessoa libera os cadastros e remove sua Wiki e as avaliações da comunidade, preservando fotos, estatísticas e prêmios das copas. Corrigir os vínculos sem excluir a pessoa mantém os votos. A auditoria registra automaticamente autor, instante e estado anterior.

**Posições e goleiros:** filtre por copa e equipe, escolha Goleiro, Zagueiro, Meio-campo, Ala ou Atacante e salve. Sem posição definida, o cadastro é tratado como Jogador de linha. O filtro Só goleiros mostra os goleiros confirmados. O filtro opcional Somente equipes sem goleiro lista as equipes da copa sem cadastro definido como goleiro e os jogadores inscritos nelas; a busca por nome não altera a identificação dessas equipes. Equipes sem inscrições continuam no seletor, mas não têm jogadores para listar. Cadastros com inscrições em várias equipes contam em todas elas; cadastros sem equipe não aparecem nesse filtro. Os filtros Só goleiros e Somente equipes sem goleiro são alternativos. Após salvar uma posição, a lista é atualizada. A posição vale apenas para a copa selecionada e não é sobrescrita pelo Worker.

**Prêmios:** Ballon d’Or, melhor goleiro do campeonato, craque da partida, melhor técnico e seleções por posição da rodada/campeonato; o artilheiro não é categoria editorial. Cada concessão editorial pode ser rascunho, confirmada ou revogada, sem motivo; somente as confirmadas aparecem na API pública. O portal reconhece automaticamente todos os líderes empatados com gols em uma edição encerrada, sem criar concessões no Admin. Sem gols registrados, não há artilharia automática. A migração adiciona categorias sem conceder nenhum prêmio e preserva categorias já cadastradas. Partidas e rodadas precisam ser da edição; jogador precisa ser um SourcePlayer dessa copa, técnico precisa ter designação. Seleções exigem posição.

Para conceder **Melhor goleiro do campeonato**, escolha a edição, selecione a categoria, busque o jogador e salve como **Confirmado**. A categoria é da edição inteira: não exige rodada, partida nem posição cadastrada. O prêmio não é calculado pelo ranking de goleiros menos vazados.

**Seleção do campeonato:** escolha a categoria ou use **Editar seleção**. O editor carrega os prêmios não revogados dessa seleção. Busque por jogador ou equipe da edição e adicione os atletas. A lista de **Posições e goleiros** vem preenchida com a posição salva na seleção ou, na ausência dela, com a posição da copa. Se ambas estiverem vazias, o editor seleciona **Jogador de linha**. Vários atletas podem ocupar a mesma posição. A posição editorial não altera o cadastro da copa. A foto opcional (JPEG, PNG ou WebP) é convertida em JPEG sem recorte, com até 2048 px no maior lado e 300 KB antes do envio. Substitua a foto se a lista mudar.

O grid mostra uma linha por seleção do campeonato, com a quantidade de jogadores não revogados, as posições e a situação do grupo. A busca aceita nomes dos selecionados. **Editar seleção** abre a lista completa.

`PUT /api/admin/championships/{id}/selection` recebe a lista completa, as versões anteriores e a referência da foto anterior. A situação vale para todos; em caso de situações mistas, revise antes de salvar como rascunho ou confirmar. A gravação é atômica. Jogadores removidos ficam revogados no histórico. Revogar a seleção inteira também exclui a foto. A seleção da rodada continua individual.

 Corrigir ou encerrar com justificativa. Todos os horários visíveis no Admin usam Brasília (UTC−3), sem exibir offset, inclusive auditoria e datas das partidas. O formulário de designação edita o horário de Brasília e converte para UTC ao enviar, independentemente do fuso do dispositivo; não altera o instante armazenado nem o fuso cadastrado da edição.

Na busca de jogadores para prêmios de partida, selecione primeiro a partida: somente cadastros inscritos em uma das duas equipes são retornados. Trocar a partida ou categoria limpa o destinatário e invalida buscas pendentes. Prêmios da rodada/campeonato mantêm a busca por toda a edição. O filtro opcional `matchId` de `/api/admin/sources` é aplicado antes da busca por nome e da paginação; partidas inexistentes ou de outra edição retornam 404.

**Técnicos:** cadastro oficial e designação à equipe por período, opcionalmente por rodada. Corrigir ou encerrar com justificativa. Todos os horários visíveis no Admin usam Brasília (UTC−3), sem exibir offset, inclusive auditoria e datas das partidas. O formulário de designação edita o horário de Brasília e converte para UTC ao enviar, independentemente do fuso do dispositivo; não altera o instante armazenado nem o fuso cadastrado da edição.

**Auditoria:** responsável autenticado, data, motivo e antes/depois. Alteração esportiva e auditoria são gravadas na mesma unidade transacional. Registros de gestão de contas ficam nos eventos de segurança, sem senhas, tokens ou hashes. O histórico é somente leitura no painel.

Concorrência usa RowVersion em cadastros/prêmios/designações e identidades. Alterações desatualizadas retornam 409 em vez de sobrescrever outra decisão. As alterações manuais não modificam snapshots ou o método estatístico.

## Tabelas ordenáveis

Todos os grids HTML usam DataTables 3 / Bootstrap 5, sem jQuery ou serviços externos. As listagens de jogadores, técnicos, cadastros para unir, posições, prêmios editoriais, designações e contas usam `Api.all` para obter **todas as páginas do conjunto filtrado** antes da ordenação local. Preservar os filtros de nome, copa, equipe, vínculo e goleiros. Em posições, o filtro de equipes sem goleiro identifica os goleiros de toda a copa e restringe os jogadores após carregar todas as páginas, sem usar o nome pesquisado para identificar as equipes. Não substituir por uma única chamada paginada, pois isso limitaria a ordenação aos registros daquela página. Busca, tamanho de página e ordenação são locais; ações editoriais continuam na API, com CSRF e RowVersion.

`ViwDataTable` centraliza o ciclo de vida: destrói a instância e restaura os nós originais do `tbody`, **inclusive as âncoras de comentário do `@for`**, antes de o Angular reconciliar outra coleção. Inicializa após renderizar e destrói ao sair da tela. Restaurar apenas as linhas não basta: a transição vazio → registros perde a âncora do Angular. Alterações dos selects invalidam o cache de ordenação/busca; `data-order`/`data-search` usam o nome sem monograma e a posição selecionada, nunca todas as opções do select. Datas de designação ordenam por instante absoluto.

Os testes reais da diretiva cobrem mais de uma página, números 2/10, busca sem acentos, botões após ordenar/paginar, atualização de linhas rastreadas, selects, vazio → registros e destruição. Ordens, busca e tamanho de página são preservados nas recargas da mesma tabela; a página é limitada ao novo tamanho. Auditoria em cartões e candidatos do assistente **não** são tabelas e mantêm paginação no servidor.

As configurações pt-BR e os tamanhos de página são compartilhados com o MVC em `frontend/shared/table-options.json`. O CSS comum `frontend/shared/table-theme.css` é carregado depois dos estilos do Admin, com as cores administrativas, paginação compacta acessível e controles responsivos fora da rolagem horizontal dos dados. O paginador inferior só aparece com mais de uma página do resultado filtrado; a contagem permanece visível, inclusive após buscas, mudanças no tamanho de página ou recargas. Alterações nesse tema também exigem `npm run vendor` em `frontend/mvc`. As rotas Angular carregam componentes sob demanda para manter o bundle inicial dentro do orçamento existente. O Docker copia também a pasta compartilhada antes do build.

## Publicação e Docker

`docker compose up --build webapi` compila o Angular e o inclui no pacote da API; acessar `http://localhost:5080/admin/` em desenvolvimento. Para build manual:

```sh
cd frontend/viw-admin
npm ci
npm test
npm run build
```

Somente para o modo integrado, copiar o conteúdo de `dist/viw-admin/browser` para `backend/src/Viw.WebApi/wwwroot/admin` antes de publicar a API. Esses arquivos gerados são ignorados no Git. No SmarterASP.NET, o pipeline envia o Angular ao site administrativo, não à API nem ao MVC.

Em Docker, aplicar separadamente `docker compose --profile migrations run --build --rm migrations` e `docker compose --profile migrations run --build --rm admin-migrations` após configurar a conexão.

Antes de produção: aplicar migrations, configurar HTTPS, chaves persistentes e conexão restrita; criar o primeiro administrador e remover bootstrap. A publicação não foi executada por esta implementação.

## Testes

- Angular: `npm test` em `frontend/viw-admin`; sessão, CSRF, expiração e erros.
- Backend: testes HTTP de autorização/CSRF; fluxo real de login, troca de senha e logout com Identity sobre SQLite isolado; testes SQL das migrations, vínculos reversíveis, RowVersion, auditoria e concessões.
- MVC: `dotnet test frontend/mvc/Viw.Frontend.slnx`.
- CI executa SQL Server isolado. Localmente testes SQL ficam ignorados se `ConnectionStrings__ViwTestServer` não estiver configurada. Nenhum teste deve usar o banco de produção.

## Uma pessoa em vários campeonatos

O Worker cria somente SourcePlayer. Copas, inscrições, estatísticas e prêmios consultam esse cadastro mesmo sem Wiki. Player nasce apenas na confirmação do assistente. A Wiki reúne os cadastros vinculados, mostra seus nomes originais e permite busca por qualquer nome ou apelido importado.

Cada SourcePlayer pertence a no máximo um Player ativo. Cada Player aceita no máximo um SourcePlayer por edição. Dois homônimos na mesma copa são pessoas diferentes. O banco reforça essas regras com índices únicos filtrados e chave estrangeira composta por edição e cadastro.

A busca de destinatários de prêmios usa GET /api/admin/sources?editionId=...; não exige Player. Identidades usam POST/PUT/DELETE /api/admin/identities, com versão para alterações e exclusões. Posições usam PUT /api/admin/sources/{id}/position. Os contratos estão documentados no OpenAPI.

### Filtros da união de jogadores
Em **Unir jogadores**, a opção **Ainda sem Player** começa ativada. Desative-a para incluir também os cadastros com Player ativo. A lista é atualizada automaticamente, mantendo os filtros de copa, equipe e nome. Em cada etapa da união, o filtro de equipe corresponde à copa atual e é limpo ao mudar de copa. Para buscar pelo time sem lembrar o nome, deixe a busca por nome vazia. Os filtros são aplicados antes da paginação.

A busca por nome considera qualquer parte significativa do nome composto, apelidos e iniciais: “Edvaldo Farias” também encontra “Edvaldo”, “Farias” e “E. Santana”. Os mesmos critérios são usados na busca dos jogadores principais e na Wiki; vínculos encerrados não fornecem apelidos para a identidade. Resultados não são confirmações nem disparam uniões automáticas.

As buscas ignoram acentos, diferenças entre maiúsculas/minúsculas e separadores. Fastenshtein compara palavras para sugerir pequenas diferenças de escrita: até uma edição para termos de 3–5 letras e duas para termos de 6 ou mais letras. Termos menores e números não recebem comparação aproximada. Nomes completos exatos vêm primeiro, seguidos de partes exatas, iniciais e aproximações. Os filtros de copa/equipe, goleiros e vínculos são aplicados no SQL antes de ler somente IDs e nomes/apelidos. A classificação é feita antes da paginação, sem truncar candidatos nem duplicar identidades; apenas os registros da página recebem os demais detalhes. Comparadores e resultados de nomes repetidos são reutilizados dentro da requisição, nunca entre requisições, evitando buffers concorrentes ou resultados antigos após edição/importação. Sem texto, permanece a consulta paginada diretamente no SQL. Não há migração ou reimportação.

Os candidatos mostram retratos de 120 × 150 pixels sem recortar a foto e todas as equipes registradas para o cadastro naquela copa. `SourceRow.Teams` preserva transferências e remove repetições da mesma equipe; ausência de inscrição é indicada como “Equipe não registrada”. O retrato maior também aparece na revisão da seleção. Fotos indisponíveis usam o aviso genérico “Sem foto disponível”, sem enviar nomes ao serviço externo.

O topo do assistente mostra o jogador base de comparação com o mesmo retrato ampliado, nome, copa e equipes. A referência é o cadastro clicado ao iniciar ou editar a pessoa, não o primeiro vínculo retornado nem o candidato selecionado na etapa atual. Ela permanece ao mudar copas, buscar/paginar candidatos e revisar a seleção, sem bloquear a remoção de vínculos. Ao fechar o assistente, a referência é limpa; uma nova união usa sua própria base.
