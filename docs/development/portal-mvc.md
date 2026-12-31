# Portal MVC

O projeto `frontend/mvc/Viw.Mvc` consome apenas a API pública. Renderiza HTML no servidor, sem depender de JavaScript para navegação ou leitura dos dados. Não acessa diretamente o banco e não recebe a chave de monitoramento do Worker.

## Executar

Com banco criado pelas migrations, dados importados e Web API disponível:

```sh
dotnet run --project backend/src/Viw.WebApi
dotnet run --project frontend/mvc/Viw.Mvc
```

Configure `ViwApi__BaseUrl` com a origem da API e barra final. Configure `Site__PublicBaseUrl` com a origem pública definitiva, incluindo barra final. Em produção ela deve usar HTTPS. `Site__EnableIndexing` controla indexação; desenvolvimento desabilita por padrão. Não usar domínios de exemplo em produção.

O Compose inicia o Redis na rede interna (`ConnectionStrings__Redis=redis:6379`). Fora do Compose, a conexão é opcional. Nos GETs de Campeonatos (inclusive jogos), Estatísticas, Versus e Wiki, o MVC consulta primeiro a memória por processo (L1, até 15 minutos, orçamento de 32 MiB), depois o Redis (L2, uma hora) e por fim a API. O L1 não ultrapassa a validade original do L2. Requisições simultâneas da mesma chave compartilham a carga bem-sucedida no processo. A chave `viw:mvc:v2:` usa o hash da URL da API com filtros e paginação. HTML, votos individuais, relatos, links temporários e erros não entram no cache.

Alterações administrativas e importações não invalidam entradas: os dados podem ficar defasados por até uma hora. Em falha do Redis, o MVC registra um aviso e consulta a API diretamente nas ausências de L1 por 30 segundos antes de tentar novamente. Para conferir localmente, use `docker compose exec redis redis-cli --scan --pattern 'viw:mvc:v2:*'` e `docker compose exec redis redis-cli TTL CHAVE`.

TCP tem prioridade. Ambos os transportes usam strings JSON com as mesmas chaves `viw:mvc:v2:rest:` para reaproveitar entradas anteriores. Se TCP falhar em `GET` ou `SET`, o MVC repete a operação por HTTPS quando `UPSTASH_REDIS_REST_URL` e `UPSTASH_REDIS_REST_TOKEN` estão configurados e usa HTTPS por 30 segundos. Uma chave ausente não dispara uma segunda leitura. Sem TCP configurado, o par REST funciona sozinho.

`X-Viw-Cache` conta por resposta as leituras atendidas (`HIT` = `L1` + `L2`), ausências (`MISS`), falhas do cache (`ERROR`) e consultas durante a suspensão (`BYPASS`). `X-Viw-Transport` conta operações TCP concluídas, tentativas HTTPS e falhas TCP que acionaram HTTPS (`TCP_ERROR`). Um acerto exclusivamente em memória não usa transporte. Os avisos de falha não incluem credenciais nem conteúdo.

Docker: `docker compose up --build webapi mvc`. O portal fica em `http://localhost:5081/`; configure conexão do banco antes. `VIW_PUBLIC_BASE_URL` ajusta a origem dos links no Compose. O ambiente do Compose é Development; configurar Production, HTTPS e indexação explicitamente na hospedagem definitiva. Fora de Development, o MVC redireciona HTTP para HTTPS com 301 (porta 443) e envia HSTS.

Para testar em uma rede local confiável, crie `compose.override.yaml` (ignorado pelo Git) e adicione em `services.mvc.ports` a entrada `"<IPv4-do-Wi-Fi>:5081:8080"`. Aplique com `docker compose up -d --no-deps mvc`. O acesso por `localhost` continua disponível. Se o IP mudar, atualize a entrada. Para encerrar o compartilhamento, remova a entrada local e reaplique o comando. Restrinja eventuais permissões do firewall à sub-rede local.

## Rotas

| Página | Caminho |
| --- | --- |
| Home institucional | `/` |
| Fotos de unidades e professores (JPEG) | `/home/photos/{id}` |
| Catálogo | `/campeonatos` |
| Copa | `/campeonatos/{slug}` |
| Primeira fase | `/campeonatos/{slug}/primeira-fase` |
| Equipes e elenco | `/campeonatos/{slug}/equipes`, `/equipes/{id}` |
| Jogos e súmula | `/campeonatos/{slug}/jogos`, `/jogos/{id}` |
| Estatísticas | `/campeonatos/{slug}/estatisticas/jogadores` e `/estatisticas/equipes` |
| Estatísticas históricas | `/estatisticas` e `/estatisticas/{categoria}` |
| RAIO-X | `/raio-x`, `/raio-x/jogadores/{id}` e `/raio-x/cadastros/{id}` |
| Versus | `/versus` |
| Prêmios oficiais | `/campeonatos/{slug}/premiacoes` |
| Busca e perfil | `/wiki`, `/wiki/jogadores` e `/wiki/jogadores/{slug}` |
| Link estável por identidade | `/wiki/jogadores/id/{id}` redireciona 301 para o slug atual |

Em premiações, o portal reúne as páginas da API e separa os cartões por categoria: seleção do campeonato, craque do campeonato, artilheiro e demais prêmios. Os retratos ampliados abrem o modal da edição. A arte da seleção confirmada aparece uma vez na respectiva seção. O link `/imagens/selections/{photoId}` abre a imagem completa, sem cache.

Nas seleções do campeonato e da rodada, a ordem é Goleiro, Zagueiro, Meio-campo (Meia), Ala e Atacante. Quem não tem posição aparece ao final como **Jogador de linha**.

As rotas abreviadas da tabela continuam sob a copa correspondente. Slugs vêm do cadastro; nunca são deduzidos a partir do nome ou do identificador. Dentro de qualquer campeonato, clicar no nome ou foto de um jogador abre o modal do cadastro naquela edição, nunca navega diretamente para a Wiki. Isso vale para elenco (inclusive nome na edição), súmula, estatísticas, destaques da Visão Geral e premiações. A Wiki fica acessível apenas por um link opcional dentro do modal, quando houver vínculo ativo.

O cabeçalho e o rodapé usam a mesma lista de navegação principal definida no layout, mantendo rótulos, destinos e ordem sincronizados.

### RAIO-X

A [configuração do Admin](admin.md#exibir-ou-ocultar-o-raio-x) controla a galeria, os perfis e os links nos dois menus. As páginas comuns consultam `/api/v1/raio-x/visibility`; em falha, o portal registra o erro e omite o link sem interromper a página. A Home já recebe o estado na própria resposta.

O menu ao lado de **Estatísticas** abre duas galerias de até 10 jogadores: artilheiros por gols e goleiros por jogos confirmados nas edições em que estavam cadastrados como goleiros. Só contam partidas encerradas. Nos empates de artilharia, prevalecem mais jogos confirmados; o ID estabiliza os demais empates. Vínculos ativos consolidam edições. Cada cadastro sem vínculo mantém um perfil restrito àquela edição.

Os perfis mostram retrato, capas de edições (com a imagem da edição como alternativa), números por campeonato, recordes e os cinco companheiros, adversários, goleiros enfrentados e marcadores mais frequentes de cada recorte. Jogar junto ou contra exige presença confirmada dos dois. Hat-trick é um jogo com três ou mais gols. Invencibilidade inclui empates em uma sequência com pelo menos uma vitória; presença ou placar desconhecido interrompe a sequência. Datas ausentes ou simultâneas impedem calcular a marca.

O recorte de goleiros usa o placar da equipe no jogo inteiro, sem pênaltis de desempate. Os confrontos cruzam os gols registrados em súmula com jogos de apenas um goleiro possível identificado e confirmado na equipe. Isso não atribui responsabilidade por gol: a fonte não informa minutos em campo nem trocas de goleiro.

Nos perfis, o gráfico de colunas verticais compara até oito edições por bloco, com a mesma escala em todos os blocos. Cada coluna leva ao respectivo capítulo. A escala de colocação é invertida: a coluna mais alta corresponde ao 1º lugar e o travessão indica resultado indisponível. A linha do tempo segue a ordem do gráfico, da edição mais antiga à mais recente. Ícones e resumos aparecem em sequência; a linha de progresso e as capas acompanham a rolagem nos navegadores compatíveis. Sem JavaScript, o conteúdo e os dois indicadores continuam disponíveis. A preferência por movimento reduzido desativa os efeitos.

Cada capítulo mostra cartões da edição pelo mesmo critério da Wiki, recorde positivo de gols e a posição da campanha no histórico individual. A classificação final vem das edições encerradas, usando a melhor colocação conhecida entre as equipes do jogador. Campanhas empatadas compartilham a posição, e edições sem colocação conhecida ficam fora da comparação.

## Conteúdo e qualidade

- **Celular primeiro.** Toda tela é desenhada e conferida primeiro em 360px. Nenhuma página, menu ou grid rola na horizontal; em telas de até 760px o texto de leitura tem 12px ou mais (rótulos em caixa alta, 10px), links e botões isolados têm cerca de 40px de área de toque e os menus quebram em linhas.
- Paginação e filtros de edição/ano, jogos e busca de jogador.
- Todos os horários visíveis usam Brasília (UTC−3), sem sufixo de offset, independentemente do fuso da edição, do servidor ou do dispositivo. `PortalFormat.Date` centraliza essa apresentação em cartões, súmula e Wiki; instantes e fusos da API continuam preservados. Placar desconhecido aparece como travessão. Zero confirmado permanece zero.
- Estatísticas seguem os contratos da API: partidas encerradas, presença desconhecida e súmula incompleta são apresentados sem inventar participações ou regras de classificação.
- Na tabela de estatísticas de jogadores, não exibir a coluna “Registros”. A coluna “Jogos” mostra somente o valor de `KnownAppearances`, inclusive zero, sem “confirmados” ou avisos de presença na célula. Os campos técnicos permanecem na API; o aviso geral de estatísticas é preservado.
- Em edições encerradas, todos os líderes empatados em gols recebem reconhecimento de artilheiro. Ballon d’Or e demais categorias continuam dependentes de confirmação oficial.
- Técnicos, vínculos e nomes históricos são exibidos conforme o cadastro.
- Avatares usam monogramas durante o carregamento. O MVC não precisa das credenciais do R2.
- Recursos ausentes retornam 404; filtros inválidos, 400; indisponibilidade ou resposta inválida da API, 503 com tentativa posterior. A API continua responsável pela preservação dos dados importados.

### Estatísticas históricas

**Jogadores → Sequências** mostra o maior trecho sem derrota (`/estatisticas/invencibilidade-jogadores`) e o maior trecho sem vencer (`/estatisticas/sem-vitoria-jogadores`). Em todas as edições, a ordem cronológica continua entre equipes e campeonatos da mesma identidade ativa. Cadastros avulsos ficam separados. Selecionar uma edição restringe os jogos antes do cálculo. A API de resultados recebe `includeStreaks=true` apenas nesses rankings.

Como no RAIO-X, a invencibilidade inclui empates antes e depois de uma vitória. A série sem vencer inclui empates antes e depois de uma derrota, até a próxima vitória. Só empates não classificam em nenhum dos dois rankings. Usam-se jogos encerrados sem desempate por pênaltis. Ausência confirmada não conta nem interrompe; presença ou resultado desconhecido interrompe. Datas ausentes ou simultâneas impedem a classificação. Apenas séries positivas entram, da maior para a menor, com desempate por nome.

**Jogadores → Maiores campeões** (`/estatisticas/mais-campeoes`) mostra os pódios das edições encerradas. Ordena por títulos, depois por vices e por terceiros, sempre do maior para o menor. O total é informativo. Empates nos três critérios compartilham a posição (1º, 2º, 2º, 4º). Cada edição conta pela melhor colocação entre as equipes do jogador. Cadastros sem vínculo permanecem separados.

As grades esportivas usam siglas como J, V, E, D, GP, GC, SG e PTS. Cada `<abbr title="...">` no cabeçalho gera uma entrada na legenda da própria grade, abaixo dos dados. O seletor de ordenação usa os títulos completos e os cartões podem personalizar os rótulos com `data-card-label`. Nas duplas e trios, G1, G2 e G3 indicam os gols de cada jogador, na ordem das colunas.

As abas são Partidas, Copas, Jogadores e Times. Partidas abre diretamente em goleadas. Nas demais abas, o seletor **Ranking** vira menu lateral a partir de 1050px. Jogadores e Times agrupam os links por assunto. `/estatisticas` abre as melhores campanhas de Times. O campeonato aplicado acompanha a troca de aba ou ranking, exceto no Dream Team (Jogadores → Seleções históricas), que reúne todas as copas.

Em Jogadores → Mais vitórias, **Fase** alterna entre o geral e as rotas existentes de primeira fase e mata-mata, mantendo a busca e o campeonato. Apenas os dois recortes por fase consideram os pênaltis de desempate.

As campanhas são separadas por equipe e edição, sem consolidar nomes de equipes entre copas. O ranking calcula três pontos por vitória e um por empate e ordena por pontos, gols pró e saldo, nessa ordem; nos demais rankings de equipes esses critérios desempatarão a métrica principal. Ataques e defesas usam médias por jogo, sem pênaltis. Duplas e trios somam os maiores artilheiros com gols registrados da mesma equipe e edição; empates são ordenados por nome. Jogos sem sofrer gols e sequências usam partidas encerradas com placar conhecido. Posições mostram a ordem inicial depois dos filtros do formulário, e não são recalculadas pela ordenação ou busca local do DataTables.

Em **Times**, `/estatisticas/invencibilidade` exige pelo menos uma vitória no trecho sem derrotas. `/estatisticas/sem-vitoria` exige pelo menos uma derrota no trecho sem vitórias. Quando o time perde, contam também os empates desde a última vitória ou o início da campanha, até a próxima vitória. Nenhum ranking conta trechos só de empates. Ambos ignoram disputas de pênaltis e omitem campanhas com data, placar ou participante desconhecido ou partidas na mesma data/hora.

Em `/versus`, campanhas são comparadas por equipe e edição; como equipes não são unificadas entre edições, confrontos diretos só são apurados entre campanhas da mesma edição. A rota anterior `/estatisticas/versus` redireciona preservando os filtros. A comparação de jogadores usa identidades unificadas e totais da carreira; confrontos exigem presença confirmada de ambos em equipes opostas, sem atribuição ambígua. A posição na edição usa a classificação geral da campanha, provisória em edições em andamento e exibida como `—` quando desconhecida. Títulos de jogadores usam o pódio da carreira. Gols exibem o nome unificado quando houver vínculo. Nos confrontos, gols de equipes vêm dos placares e gols individuais e cartões vêm das súmulas, sem atribuir agregados de edição a partidas. Súmulas ausentes, presenças desconhecidas e gols ou cartões não registrados podem deixar os totais incompletos. Placar desconhecido não conta como vitória ou empate, e pênaltis não alteram o resultado. Indicadores favorecem valores menores para posição, derrotas, gols contra e cartões e valores maiores para os demais critérios; valores iguais usam `=`, enquanto dados parciais/desconhecidos não têm indicador.

O Versus aceita de 2 a 8 campanhas ou jogadores distintos. Os parâmetros `esquerda` e `direita` preservam os links de duelos; repita `extra` para adicionar até seis opções. Com três ou mais participantes, cada indicador destaca em verde os melhores valores conhecidos, inclusive empates. Em telas menores os valores aparecem com os nomes por indicador. Cada partida entre selecionados aparece uma vez; os totais do confronto são exclusivos dos duelos.

Antes dos confrontos, **Jogadores em comum** cruza os elencos pelo slug da Wiki vinculado, inclusive entre edições diferentes. Exige presença confirmada em pelo menos duas das campanhas selecionadas. Cada cartão lista somente as campanhas com presença confirmada, sem repetir inscrições. **Times em comum** lista cada equipe por edição em que pelo menos dois dos jogadores selecionados tiveram presença confirmada. O cartão identifica esses jogadores sem repetir inscrições. Não é necessário que tenham participado da mesma partida.

Cada confronto apresenta uma mini súmula com gols, cartões amarelos e vermelhos registrados sob a equipe correspondente. Eventos sem equipe identificada aparecem separadamente; nomes vinculados usam a identidade unificada.

Os grids apresentam os dados em colunas ordenáveis: jogos e resultados das campanhas, gols marcados ou sofridos, integrantes e gols individuais de duplas e trios, cartões amarelos e vermelhos e jogos finalizados das copas.

Cartões por equipe usam o total da edição do cadastro quando inscrições e súmulas apontam para uma única equipe e os cadastros nas súmulas estão identificados, substituindo e nunca somando os cartões das mesmas súmulas. Quando um cadastro aparece em mais de uma equipe, usam-se apenas as súmulas atribuídas a cada equipe; se diferirem do total da edição, as equipes são sinalizadas como parciais. Súmulas sem identificador do cadastro também impedem a substituição pelos totais e sinalizam a equipe como parcial. Cartões por jogador usam o total da edição retornado pela API, inclusive agregados históricos disponíveis; ambos podem ser incompletos. Artilheiros incluem todos os líderes empatados com gols, inclusive em edições em andamento, identificados como líderes e não como prêmio oficial. As categorias aceitam busca e filtro de edição e deixam as limitações visíveis.

Os rankings de copas contam jogos finalizados, inclusive sem placar conhecido, e gols nos placares conhecidos dessas partidas (inclusive sem fase e sem pênaltis). Jogadores com gols são contados uma vez por identidade vinculada ou por cadastro sem vínculo; cartões são contados por cadastro, sem duplicar inscrições ou transferências. Os cartões reúnem os cadastros com estatísticas de partida e os inscritos nos elencos, usando o total de disciplina da edição, com agregados disponíveis em edições arquivadas. Cadastros ausentes dessas fontes não são contados. Edições sem dados para a métrica são omitidas; valores podem ser parciais.

Em Partidas, goleadas incluem partidas encerradas com diferença de pelo menos quatro gols. O filtro permite todas as fases, primeira fase ou mata-mata; o último considera as fases posteriores à primeira fase cadastrada. Partidas sem fase identificada aparecem apenas em todas as fases. A antiga rota de goleadas no mata-mata redireciona para o filtro correspondente. Em Copas ficam os rankings de gols, cartões e jogadores diferentes marcando. Cartões por copa usam os agregados disponíveis por cadastro e não atribuem cartões a jogos; a ausência de registros pode reduzir os totais. A antiga rota de cartões por jogo redireciona para cartões por copa.

Em **Copas com mais jogadores marcando**, o resultado mostra a quantidade de jogadores com gol, o total de jogadores nas súmulas de partidas encerradas e o percentual (quantidade com gol ÷ total × 100). Os dois totais contam cada identidade vinculada uma vez e cada cadastro sem vínculo separadamente. A classificação continua pela quantidade com gol.

#### Dream Team

`/estatisticas/dream-team` consulta `/api/v1/players/rankings/dream-team` uma vez. As abas Ouro, Prata e Bronze usam o mesmo resultado. Cada uma recebe os próximos 2 goleiros e 10 jogadores de linha, sem repetir identidades ou preencher vagas com outra função. Vínculos ativos consolidam a carreira; sem vínculo, cada cadastro é independente. Entram jogadores com presença confirmada ou gol em jogo encerrado. A maioria das presenças define a função; empate ou posição ausente vale linha. Sem presença, só é goleiro quem tem essa marcação em todas as edições.

Gol +2, amarelo −1, vermelho −3, vitória na primeira fase +3 e nas fases posteriores +6 (mesmas regras dos rankings por fase). Melhor pódio por edição encerrada: título +20, vice +12, terceiro +6. Cada premiação pública de jogador vale +5, inclusive artilharia compartilhada, sem duplicar a concessão editorial substituída. Desempate por títulos, vitórias nas fases posteriores, gols, nome e ID. O cálculo é de leitura e não cria premiações.

Os grids históricos exibem o logo da edição junto à competição, usando o mesmo mecanismo de imagem e fallback dos demais cartões do portal. Nos rankings de cartões, CA e CV ficam em colunas numéricas separadas.

Nos rankings históricos de jogadores, duplas e trios, cadastros com vínculo ativo exibem o nome da identidade unificada da Wiki; sem vínculo, exibem o nome da edição. A busca também aceita o nome original. Em artilheiros, duplas e trios as métricas continuam separadas por cadastro e edição.

Em cartões por jogador, cadastros com identidade unificada aparecem em **uma única linha**, somando os cartões de todas as edições selecionadas; a coluna de campeonato mostra a quantidade de copas (ou a própria edição, quando há só uma) e a busca aceita o nome de qualquer uma delas. Cadastros sem vínculo continuam com uma linha por edição, pois não há como afirmar que são a mesma pessoa. O nome traz a foto — a da identidade unificada ou, sem vínculo, a do cadastro na edição — e a coluna “Jogos” soma as presenças confirmadas (`KnownAppearances`) das mesmas edições dos cartões. Artilheiros por copa também exibem a foto do cadastro na edição.

Mais vitórias, mais derrotas e melhor aproveitamento usam `/api/v1/players/results`: a API agrega os resultados no banco e o portal apenas ordena e exibe, sem consultar súmulas uma a uma. Valem os jogos encerrados com presença confirmada, sem pênaltis; jogadores unificados somam todas as copas e cadastros sem vínculo aparecem por edição. Aproveitamento é pontos conquistados sobre pontos disputados (3 por vitória, 1 por empate) e exige ao menos `StatisticsController.MinimumRateGames` (5) jogos com resultado. Desempates: em vitórias, maior aproveitamento; em derrotas, menor aproveitamento; em aproveitamento, mais jogos. Quem não tem vitória (ou derrota) não entra no ranking correspondente.

Em **Jogadores**, `/estatisticas/vitorias-primeira-fase` usa `/api/v1/players/results?phase=First` (menor `SortOrder` de cada edição). `/estatisticas/vitorias-segunda-fase` usa `phase=Knockout` (todo o mata-mata, ou seja, as fases posteriores). Entram somente partidas encerradas com fase conhecida, placar e presença confirmada pela equipe. Só nesses dois rankings, se o placar empatar, a equipe vencedora nos pênaltis recebe uma vitória e a outra recebe uma derrota. Sem dois placares de pênaltis não negativos e diferentes, permanece o empate.

Os dois rankings incluem quem só perdeu. As colunas ordenáveis mostram jogos, vitórias, empates, derrotas e os percentuais de vitórias e derrotas sobre todos os jogos válidos do jogador no recorte, incluindo empates. A ordem inicial é por vitórias e depois por percentual de vitórias, ambos decrescentes. A busca e o filtro de campeonato continuam disponíveis.

Artilharia geral e Ranking de hat-tricks usam a mesma consulta. Gols são os registrados nas súmulas de partidas encerradas, mesmo sem presença confirmada; hat-trick é uma partida com três ou mais gols do jogador. Em gols, a coluna de média usa os jogos com presença confirmada (travessão quando não há) e desempata pela maior média; em hat-tricks, o desempate é o total de gols. Diferem de “Artilheiros por copa”, que lista apenas os líderes de cada edição.

Em Jogadores, **Goleiros menos vazados** ordena pela menor média de gols sofridos por jogo e, no empate, pelo menor total de gols sofridos. A média é `gols sofridos / jogos com placar conhecido`, sem mínimo de jogos; ambos exigem participação confirmada e partida encerrada. Os gols sofridos são os da equipe na partida inteira, não uma atribuição individual: o arquivo não informa minutos nem trocas de goleiro. **Goleiros artilheiros** ordena pelos gols registrados em partidas encerradas, mesmo sem presença confirmada. Ambos consideram apenas as edições em que o cadastro foi definido como goleiro, consolidam vínculos ativos e mantêm cadastros sem vínculo separados por edição. A posição é definida por copa, não por partida; dados ausentes ou parciais podem afetar os totais.

Mais gols em uma partida lista cada atuação com pelo menos três gols registrados em partida encerrada, em todas as edições. Uma pessoa pode aparecer mais de uma vez, em partidas diferentes; súmulas incompletas são sinalizadas.

### Tabelas ordenáveis (DataTables)

Todas as tabelas HTML do portal usam DataTables 3 com integração Bootstrap 5, sem jQuery ou CDN: classificações gerais e por grupo, elenco, súmula, estatísticas de jogadores/equipes e histórico da Wiki. Cabeçalhos permitem ordenar; Shift + clique combina colunas. Há busca local e páginas de 20 linhas inicialmente, com opções de 10, 20, 50 ou 100. A ordenação inicial da API é preservada, especialmente nas classificações; reordenar não recalcula posições oficiais.

`CollectTableAsync` reúne **todas** as páginas da API antes de renderizar os grids. Nunca inicializar a biblioteca sobre apenas uma página do servidor: isso ordenaria só uma parte do campeonato. As antigas URLs `?page=N` continuam válidas e escolhem a página inicial do DataTables; páginas fora do intervalo retornam 404. Os grids não exibem o paginador Razor. Sem JavaScript, todo o conjunto permanece legível no HTML; navegação por cartões continua paginada no servidor.

`site.js` prepara dados ortogonais: nomes sem monogramas/textos de acessibilidade, números com sinais e decimais em formato canônico e travessões como valores ausentes. Não alterar o texto exibido para conseguir ordená-lo. O modal do elenco continua associado aos botões, inclusive depois de ordenar ou mudar de página. Totais do rodapé da Wiki permanecem totais da carreira, não apenas da página visível.

As opções e os textos pt-BR ficam em `frontend/shared/table-options.json`, também consumido pelo Angular. O tema comum está em `frontend/shared/table-theme.css`: herda as cores do portal, alinha busca/seletor/paginador, usa setas compactas com nomes acessíveis em português e empilha os controles no celular. O paginador inferior fica oculto quando o resultado filtrado tem zero ou uma página, mantendo a contagem visível; reaparece automaticamente se busca ou tamanho de página voltarem a produzir mais páginas. O tema identifica esse estado pelos controles anterior e próxima simultaneamente desabilitados, conforme o markup acessível do DataTables.

Os grids são **mobile first** e nunca rolam na horizontal. Por padrão cada linha é um cartão: o nome vira o título, a posição fica no canto e os demais valores aparecem rotulados (números em blocos lado a lado). O `site.js` mede cada grid e marca o contêiner com `.is-table` somente quando a tabela cabe inteira na largura disponível — a decisão é por espaço real, não por breakpoint, e é refeita ao redimensionar, paginar ou ordenar. Em formato de tabela, nomes e cabeçalhos quebram linha para caber. Nos cartões o cabeçalho some, então um seletor “Ordenar por” (com inversão de direção) substitui o clique nas colunas.

Os rótulos dos cartões vêm do cabeçalho: o `title` do `<abbr>` quando existir, senão o texto; `data-card-label` no `<th>` define um rótulo mais curto só para os cartões. A coluna de título é a primeira não numérica que não seja de posição. Novas tabelas não precisam de configuração: basta ficarem dentro de `.table-wrap` (ou `.table-responsive`). Sem JavaScript não há a classe `js` no `<html>` e o grid permanece como tabela com cabeçalho.

Não reintroduzir os gutters e as margens padrão do Bootstrap no wrapper.

Os assets e a licença MIT são versionados em `wwwroot/lib/datatables`; o publish .NET não exige Node. Para atualizar a dependência ou regenerar as opções e o tema locais:

```sh
cd frontend/mvc
npm ci
npm run vendor
```

Versionar o lockfile e os arquivos regenerados. Depois de alterar opções compartilhadas, regenerar os assets MVC e recompilar o Angular. Falhas de inicialização são registradas no console e exibem aviso na tabela, sem ocultar os dados.

### Súmula da partida

A súmula separa os jogadores pelo `TeamId` dos fatos da partida, com um bloco para cada equipe, escudo e nome no cabeçalho. Os blocos ficam lado a lado em telas largas e empilhados até 1000 px; cada tabela mantém sua própria ordenação, busca e paginação DataTables sobre todos os registros daquela equipe. Não inferir a equipe pelo elenco atual: transferências não podem mudar o lado histórico da súmula.

Fotos usam `SourcePlayerId` com `/imagens/sourceplayers/{id}?editionId={editionId}`, inclusive quando `PlayerId` é null (sem identidade Wiki). Para respostas antigas sem o novo campo, preserva-se a foto canônica quando houver `PlayerId`; sem imagem disponível, mantém-se o placeholder existente. As tabelas exibem jogador, gols, cartões e jogos; desconhecido continua “—”, não zero. Não exibir coluna “Súmula” com os estados técnicos “Completa”/“Parcial”; `IsComplete` permanece no contrato da API para controle interno.

Uma equipe sem fatos mostra uma mensagem própria, sem atribuir a ela jogadores do outro lado. Fatos cujo `TeamId` não corresponde a nenhum participante aparecem em um bloco explícito “Equipe não identificada”, nunca são descartados ou atribuídos por suposição. Sem fatos em toda a partida, mantém-se o estado de súmula indisponível.

### Elenco da equipe

A tabela do elenco mostra gols, cartões amarelos (CA) e vermelhos (CV). Gols são os fatos das partidas encerradas da equipe e edição consultadas; cartões são da edição inteira, pela mesma regra da Wiki: agregados históricos disponíveis em edições arquivadas, senão súmulas encerradas. Em transferências, os cartões incluem todas as equipes da edição, conforme a observação exibida na página. Consultas são em lote, restritas aos cadastros da página, e não exigem identidade na Wiki.

Não exibir o estado técnico da inscrição como “Registro”, “Aberto” ou “Encerrado” em nenhuma interface. `ObservedFrom`/`ObservedUntil` continuam no contrato para compatibilidade e controle interno, não indicam inscrições públicas ou situação do campeonato. Estatísticas ausentes em uma resposta aparecem como travessão, não como zero inventado.

No contrato atual do elenco, `Player.Name` e `OriginalName` são ambos o nome importado da edição; por isso “Jogador” e “Nome na edição” podem ser idênticos. O slug canônico eventualmente recebido não deve ser usado nesta tela. O nome é um botão que abre detalhes do **cadastro da edição**, nunca um link para a Wiki.

O modal usa `<dialog>` nativo: foco contido e devolvido ao botão de origem, fechamento pelo botão, Escape ou fundo, rolagem interna e layout responsivo. `_EditionHeader` inclui uma única instância de `_EditionPlayerDialog`; `_EditionPlayerTrigger` centraliza botão, nome e foto em todas as telas da edição. Não duplicar markup ou criar links de jogador para a Wiki nessas telas.

O conteúdo é carregado sob demanda de `/campeonatos/{slug}/equipes/{id}/jogadores/{sourcePlayerId}` quando há equipe no contexto (elenco/súmula), ou `/campeonatos/{slug}/jogadores/{sourcePlayerId}` em estatísticas, destaques e prêmios. Ambas retornam a mesma parcial não indexável, com `no-store`. O contexto de equipe aceita inscrição ou fato de participação, preservando o lado histórico da súmula. Sem contexto, usa a inscrição observada mais recente; sem inscrição, a equipe da partida mais recente, por data e ID. Sem equipe conhecida, o perfil permanece disponível e não inventa colocação. Falhas e 404 são informados no modal com tentativa posterior; fechar cancela a requisição pendente. Nenhum cadastro canônico é necessário. `WikiSlug` é consultado somente no vínculo ativo e habilita “Ver carreira na Wiki” dentro do modal; `Player.Id` e `Player.Name` continuam sendo os do cadastro da edição.

O cabeçalho mantém foto/nome/camisa/posição da edição e a equipe do elenco consultado. Os números do modal são da **edição inteira**, inclusive outras equipes em transferências: gols, cartões, presenças confirmadas, vitórias, empates e derrotas. As limitações de presença e súmulas são sinalizadas. A artilharia é `1 + quantidade de cadastros com mais gols`, preserva empates e fica indisponível sem gols. Ao encerrar o campeonato, todos os líderes com gols recebem reconhecimento de artilheiro. Em edições arquivadas, a posição final da equipe reutiliza a classificação geral existente e mostra indisponibilidade quando desconhecida. Reconhecimentos incluem concessões editoriais confirmadas e artilharia automática do cadastro nesta edição, sem duplicação. A mesma regra alimenta a página de premiações e a Wiki vinculada; a interface identifica os reconhecimentos automáticos. Não reproduzir pesos, pontuação ou gráfico de MVP da referência visual: não há regra de MVP cadastrada.

## Busca e compartilhamento

Título, descrição, URL canônica, Open Graph, Twitter e JSON-LD por página; imagem social local de 1200 × 630. A origem canônica vem da configuração e não do cabeçalho Host. Dados estruturados são serializados com escape seguro. Páginas filtradas e erros não são indexáveis.

`/robots.txt`, `/sitemap.xml` e três sitemaps (copas/equipes, jogadores, partidas) são gerados a partir da API paginada. Falha da API não produz um sitemap incompleto com sucesso. O limite atual é 50 mil URLs por arquivo; ampliar o particionamento antes de superar esse volume. Não há datas de atualização inventadas.

## Validação

```sh
dotnet test frontend/mvc/Viw.Frontend.slnx --configuration Release
```

Também podem rodar com `docker compose --profile tests run --build --rm mvc-tests`.

Os testes HTTP usam a aplicação MVC real com API simulada, AAA e Shouldly: HTML renderizado, metadados, navegação, erros, filtros, sitemaps e segurança dos nomes. Não exigem SQL Server. Os testes de integração do backend continuam necessários para validar as consultas reais.

Listagens em grades de cartões (jogadores, campeonatos, equipes e jogos) usam 24 registros por página, completando linhas de duas ou três colunas. A prévia de jogos da equipe usa seis cartões. A última página pode ter uma linha incompleta quando restarem menos registros; nenhum item é duplicado ou omitido para preencher espaços. Listagens tabulares carregam o conjunto completo e usam paginação local do DataTables, inicialmente com 20 registros. Limites explícitos de prévias e consultas completas são preservados.

Não publica, não aplica migrations e não altera prêmios ou identidades ao abrir uma página. Autenticação administrativa, acompanhamento restrito do Worker, entrega de mídia e publicação no SmarterASP.NET são trabalhos separados.

## Home institucional e Lendas da VIW

Somente a versão Lendas usa o campo com bola, trave, cone e cartões de arbitragem. Os elementos flutuam e acompanham o mouse sem bloquear a busca. Em telas de toque, a rolagem permanece nativa. A preferência por movimento reduzido desativa o deslocamento, a flutuação e as animações de entrada.

A moldura da carta segue a melhor colocação da carreira: dourado para campeão, prata para vice e bronze para terceiro lugar. Sem pódio registrado, a moldura é verde. O número ao lado da foto indica jogos confirmados, não uma nota. A carta também exibe vitórias, empates e derrotas de `Results`; sem resultado disponível, exibe `—`.

O álbum usa `GET /api/v1/players?legendsOnly=true` antes do sorteio. Exige foto oficial ou importada e inscrição vinculada em pelo menos quatro edições distintas, inclusive em andamento. Se a imagem falhar mesmo após a tentativa alternativa, a carta sai do álbum. A busca e o total de jogadores continuam sem esse filtro. Quando o perfil tem dados de goleiro, a carta mostra `Goalkeeping.GoalsAgainst` apenas das edições como goleiro, no lugar dos gols marcados.

`LegendsHome` ausente ou falso mantém a versão institucional. Quando ativo, ou na prévia pública não indexável `/?previa=lendas`, a Home usa a busca da Wiki, sem carregar o feed do Instagram. O MVC cruza os candidatos com o ranking histórico de pódios e sorteia uma carta por grupo, na ordem: campeão, vice, terceiro e sem pódio. Grupos vazios são omitidos, sem repetir categorias. As cartas usam `Results.Played`, gols, soma de amarelos e vermelhos e `Podium.Titles`. O link de premiações usa a primeira edição arquivada da página mais recente de campeonatos. A animação acompanha a rolagem nos navegadores com `animation-timeline` e respeita a preferência por movimento reduzido.

A rota `/` consulta `GET /api/v1/home` pelo `ViwApiClient` a cada acesso. Se `Enabled` for falso, o MVC redireciona para `/campeonatos` sem consultar o Instagram. Somente a API fornece o conteúdo original antes da primeira publicação. Se a configuração não puder ser consultada, o MVC retorna 503 para não reativar seções ou contatos desativados.

A página exibe apenas seções e cartões habilitados. Os professores ilustrativos aparecem apenas na versão original (`Version == Guid.Empty`) sem professores cadastrados. Após a publicação, uma lista vazia oculta a seção. As fotos são carregadas sob demanda pelo proxy MVC, que consulta `GET /api/v1/home/photos/{id}`. Sem `PhotoId`, a página usa uma ilustração local.

Cada unidade informa sua grade em texto livre, com uma linha por dia, por exemplo `Terça: 19h às 20h, 20h às 21h`. A Home não calcula a duração dos treinos, efetua reservas ou controla presenças.

O portal usa cópias locais otimizadas das marcas da VIW: `viw-circular.png` no cabeçalho e rodapé de todas as páginas (`_Brand.cshtml`) e no perfil do Instagram, `viw-ciano.png` no campo e `viw-icon.png` na aba do navegador. Os originais ficam no R2 em `media/viw-{circular,ciano,preto}-<sha256>.png`. A exibição não depende de acesso público ao bucket.

Na Wiki, cada conquista individual tem seu próprio cartão, mesmo quando a categoria se repete. O cartão identifica a edição e, quando aplicável, a rodada ou partida.

Na Wiki, o filtro de mídia também resolve `bola-de-ouro.png` e `luva-de-ouro.png` para os objetos privados `media/{nome}-<sha256>.png` do R2. Os PNGs locais são usados com o driver local ou se a assinatura ou o carregamento remoto falhar.

Com `VIW_VISITS_KEY` configurada, o MVC envia visualizações de páginas GET renderizadas com sucesso após concluir a resposta. Arquivos, redirecionamentos, erros e parâmetros de busca ficam de fora. Veja [Visitas no Admin](admin.md).

### Avaliações da comunidade

O sumário de cada perfil leva a `#avaliacoes`. A leitura das médias é pública. Entrar, votar e sair usam POST com antifalsificação. A sessão `Viw.Wiki.Session` dura até 12 horas e não dá acesso ao Admin. A aplicação não salva tokens do Google, nome ou e-mail do votante. A saída encerra a sessão local, não a sessão do Google.

1. Aplique a migration de competição `AddPlayerRatings` antes de atualizar Web API e MVC: `docker compose --profile migrations run --rm --build migrations`.
2. No [Google Auth Platform](https://console.cloud.google.com/auth/clients), configure a tela de consentimento, o público e os usuários de teste, se aplicável. Crie um cliente OAuth do tipo **Aplicativo da Web**. Cadastre `http://localhost:5081/signin-google` para o Compose local e o endereço HTTPS exato do portal seguido de `/signin-google` para cada ambiente publicado. O proxy deve encaminhar o host e o protocolo externos corretamente ao MVC.
3. Configure `VIW_GOOGLE_CLIENT_ID` e `VIW_GOOGLE_CLIENT_SECRET` somente no `.env` local ou no gerenciador de segredos do ambiente (`Google:ClientId` e `Google:ClientSecret` no MVC). Não versionar valores reais. O MVC e a API também precisam da mesma `VIW_VISITS_KEY` de no mínimo 32 caracteres. Não exponha `/internal/` na internet.
4. Execute `docker compose up -d --build --no-deps webapi mvc`. Sem credenciais Google, o portal mantém as médias disponíveis e informa que o login não está habilitado. Sem a chave interna, não há consulta nem gravação de votos.
5. Entre pelo perfil de um jogador. Dê notas nos seis critérios e salve. Ao voltar ao mesmo perfil, altere uma nota: a média deve mudar sem aumentar o total de contas. Uma segunda conta não deve ver as seleções da primeira.

Cada conta avalia o jogador da Wiki, não a inscrição em uma edição. As notas são inteiras, obrigatórias e independentes, de **0 a 5**. Zero participa da média; sem votos, a tela mostra “Sem nota”. Em **Pipoqueiro**, cinco indica que o jogador sente mais pressão. Não há média geral que misture esse critério com os positivos.

```mermaid
erDiagram
    Player ||--o{ PlayerRating : recebe
    PlayerRating {
        uniqueidentifier Id PK
        uniqueidentifier PlayerId FK
        varchar Voter
        int Group
        int Skill
        int Pressure
        int Effort
        int FairPlay
        int Vision
        datetimeoffset CreatedAt
        rowversion RowVersion
    }
```

`viw.PlayerRating` não aceita nulos. `Id` identifica a linha; `PlayerId` referencia `viw.Player.Id`. `Voter` é um pseudônimo estável de 64 caracteres hexadecimais derivado no servidor do identificador Google validado. O navegador não escolhe o votante. O índice único `(PlayerId, Voter)` impede duplicação e atende consultas por jogador. As gravações de um mesmo jogador são serializadas em uma transação.

`Group` (bom de grupo), `Skill` (bom de bola), `Pressure` (pipoqueiro), `Effort` (raça), `FairPlay` (respeito) e `Vision` (visão de jogo) são limitados por `CK_PlayerRating_Scores`. `CreatedAt` registra a criação e `RowVersion` é atualizado pelo SQL Server. A edição substitui as seis notas na linha original. Alterar o nome, slug ou vínculos não move os votos. Ao excluir a identidade no Admin, seus votos são removidos na mesma transação antes da exclusão do jogador, pois a FK é restritiva.

### Relatos de erro na Wiki

O link “Encontrou um erro neste perfil?” no cabeçalho abre o modal `#relatar`, mesmo sem histórico. Em caso de erro de validação, o modal reabre com os dados preenchidos. O tipo e a descrição são obrigatórios. Edições, times ausentes ou indevidos, outro perfil e referências públicas são opcionais. O envio não modifica vínculos. O MVC exige antifalsificação e limita a cinco tentativas por minuto por IP observado (um proxy pode agrupar visitantes).

Aplique a migration administrativa `AddWikiReports` antes de publicar a API e o MVC. Ambos usam a chave interna `VIW_VISITS_KEY` (mínimo de 32 caracteres) já configurada para visitas. Não exponha `/internal/wiki-reports` nos túneis. Sem a chave correta não há confirmação de envio.

`admin.WikiReports` guarda uma linha por relato. `Id` é a chave primária e `PlayerId` é a referência lógica ao jogador (ambos `uniqueidentifier`). Não há FK entre contextos: o servidor valida a identidade e preserva `PlayerName` e `Slug` do envio, mesmo se o perfil mudar. `Category` e `Details` são obrigatórios; `Edition`, `MissingTeams`, `IncorrectTeams`, `RelatedPlayer` e `Evidence` aceitam nulo. Os textos usam `nvarchar` com limites definidos na migration. `CreatedAt` registra o envio; `ReadAt` e `FinishedAt` ficam nulos até cada etapa (`datetime2` UTC). `FinishedBy` e `Resolution` guardam a conta e a justificativa da decisão. `Status` começa em `Enviado`, é protegido por constraint e controle de concorrência e compõe o índice com `CreatedAt` para o contador e os filtros. Consulte [o fluxo no Admin](admin.md).

A abertura usa um campo SVG original (`_TrainingField.cshtml`). A rolagem nativa controla o circuito físico, as trocas de passe no jogo reduzido e a taça do campeonato interno. O `training-story.js` sincroniza cada cena com a posição do texto. Sem JavaScript, com movimento reduzido ou em telas com menos de 500 px de altura, a apresentação mantém o campo estático e todos os textos e links disponíveis.

Os botões de aula experimental na abertura e na seção de treinos usam o telefone e a mensagem publicados. Sem telefone, usam o link original `https://wa.me/message/VEKIJIMYIVQEA1`. Desabilitar `whatsapp` oculta os dois botões.

Com `gallery` habilitada, o carrossel consulta até dez publicações recentes pela API oficial com Instagram Login. Valida a conta profissional contra o perfil publicado, sem `@` (padrão: `viwfuncionalsoccer`), e mantém o resultado em memória por perfil por 15 minutos. É necessário criar um aplicativo Meta, conceder a permissão `instagram_business_basic` e configurar um token de acesso válido da própria conta em `Instagram__AccessToken` (ou `VIW_INSTAGRAM_ACCESS_TOKEN` no Compose). Mantenha o token fora do repositório, renove-o antes do vencimento e recrie o contêiner ao alterá-lo. Sem token, sem posts ou em caso de falha, o carrossel mantém o link do perfil e exibe cartões ilustrativos apenas na versão original. As imagens dos posts usam carregamento sob demanda do CDN do Instagram.

O `home.js` revela as seções por proximidade com a tela e sincroniza a rota com a rolagem quando há duas ou mais unidades. O desenho é esquemático e segue a ordem publicada. Cada link “Como chegar” abre o Google Maps com o endereço completo da unidade. Sem JavaScript ou com movimento reduzido, a rota completa e os perfis permanecem legíveis.

## Visão do campeonato

A aba **Jogos** abre na primeira rodada. O calendário separa a primeira fase por número de rodada e as demais fases por ordem cadastrada. A navegação mantém equipe e situação e reinicia a paginação. **Todos os jogos** inclui também partidas sem fase ou rodada.

O portal usa Bootstrap 5.3.8 com arquivos locais e licença MIT em `wwwroot/lib/bootstrap`. A Visão Geral não duplica listagens de jogos por fase, equipes/elencos ou a tabela de artilharia: essas informações continuam nas abas próprias. Os nomes confirmados das fases podem ser configurados em `PhaseNames` no catálogo do Worker, sem inferir regras de edições antigas.

A aba **Primeira Fase**, imediatamente após Visão Geral, usa `/campeonatos/{slug}/primeira-fase` e seleciona a fase pelo menor `SortOrder`. Mostra posição e pontos informados pela fonte; valores ausentes aparecem como traço. Quando a fase tem grupos — configurados em `PhaseGroups` no catálogo ou inferidos automaticamente dos confrontos na importação — exibe uma tabela por grupo (Grupo A, Grupo B...), fiel à apresentação da fonte. Dentro do grupo, as equipes são ordenadas pelos pontos oficiais e, no empate, pela posição global da fase registrada pela fonte; a posição exibida é relativa ao grupo. J/V/E/D e gols continuam considerando todos os jogos encerrados da fase, inclusive cruzados entre grupos. Fases sem grupos (pontos corridos, por exemplo) mantêm uma tabela única. As tabelas reutilizam `_Standings` com o mesmo `table-wrap`, escudos e DataTables das estatísticas dos jogadores; a primeira fase consulta apenas edição e visão de competição.

A inferência automática se limita à primeira fase; confrontos do mata-mata não criam grupos. A API resolve os participantes por `CompetitionGroupTeam` (edição/fase/equipe), não por um grupo único no cadastro da equipe. Após a migration `ScopeGroupTeamsToPhase`, o mapper v9 reconcilia dados antigos sem apagar o banco. A validação deve conferir os nomes e a quantidade de linhas em cada `tbody`, não apenas a presença dos títulos Grupo A/B. Letras inferidas não substituem a configuração editorial oficial; consulte [o fluxo de importação](../worker/import-pipeline.md).

Edições arquivadas mostram no topo um pódio com campeão em dourado, vice em prata e terceiro em bronze, preservando todos os empatados e posições desconhecidas da API. Abaixo vêm os três maiores totais **positivos e distintos** da artilharia, com todos os jogadores empatados em cada total (dois líderes não eliminam o segundo maior total). Isso é uma apresentação estatística; apenas a liderança gera o reconhecimento automático já existente. Melhor jogador (Ballon d’Or) e melhor goleiro do campeonato são destaques separados. Ambos dependem de confirmação no Admin e mostram uma mensagem quando o prêmio ainda não foi confirmado. Não criar concessões em GET ou inferir esses prêmios a partir de estatísticas.

A classificação completa, do primeiro ao último, fica abaixo dos destaques; em edições em andamento não há pódio ou vencedores finais. A tabela usa `Overview.Overall`, sem recalcular posições no MVC. Em edições encerradas, o resultado oficial da origem (`teams.*.col`) tem prioridade e pode definir o pódio sem placar dos pênaltis. Sem resultado oficial, a classificação considera a fase mais avançada disputada e decisões de colocação, mantendo empates; pênaltis podem decidir posições, mas nunca entram nos gols. O método fica em um expansível, não em um parágrafo longo inicial. URLs antigas `?visao=fase` e `?visao=geral` redirecionam permanentemente para a nova aba e a Visão Geral, respectivamente; a nova aba também está no sitemap.

O painel estatístico usa todas as páginas das estatísticas individuais e todos os jogos da visão de competição, deduplicados por ID: equipes, jogadores com estatísticas, jogos encerrados, gols no placar, média por jogo com placar conhecido, cartões amarelos/vermelhos, empates, vitórias mandantes/visitantes, jogos sem gols e jogadores que marcaram. Jogos em andamento/cancelados, participantes indefinidos ou placares desconhecidos não entram nas métricas de placar; sem partidas válidas, a média é “—”. Cartões seguem os totais da API, inclusive disciplina histórica de edições arquivadas; não são reconstruídos por equipe.

Melhores ataques, piores defesas, melhores defesas e mais vitórias mostram as três primeiras equipes por total e todos os empatados no corte, sempre com a quantidade de jogos; não confundir total com média. Jogos com mais gols e maiores goleadas mostram até três partidas encerradas com placares conhecidos, com desempate apenas de exibição por data/ID; goleadas excluem empates e não somam pênaltis. Não há classificação por eficiência presumida ou estatísticas não disponíveis nos contratos.

O Angular Admin usa o mesmo Bootstrap e é servido pela Web API em `http://localhost:5080/admin/`, sem contêiner Angular separado. Após atualizar o código, reconstrua os serviços de aplicação pelo Compose mantendo as variáveis de conexão e os volumes existentes.

## Wiki do jogador

**Aparência** fica junto ao sumário do perfil do jogador. Permite escolher texto pequeno, padrão ou grande, largura padrão ou ampla e cor automática, clara ou escura. A opção automática acompanha o sistema. As preferências ficam no navegador (`viw.wiki.appearance`) e se aplicam apenas aos perfis. A lista de jogadores mantém as cores padrão do portal.

A ficha lateral exibe ano/semestre, equipe, campeonato e jogos (gols) por clube em cada edição. O total vem dos números oficiais da carreira. O gráfico **Desempenho por campeonato** compara jogos, gols, vitórias, empates, derrotas e cartões amarelos ou vermelhos. A escala usa o maior valor do indicador escolhido. Uma mesma equipe na mesma edição conta uma vez, mesmo com reinscrição; em transferências, os cartões consolidados da edição não são somados duas vezes. Sem o consolidado, usa os cartões registrados nas partidas de cada equipe. “—” indica informação ausente e não equivale a zero.

O destaque de pódio usa a primeira edição encerrada do catálogo (ano e semestre decrescentes), não a última participação do jogador. Vale a melhor colocação final entre suas equipes nessa edição. Os três primeiros recebem medalha, equipe e campeonato no cabeçalho. Somente esses perfis carregam a celebração de cinco segundos com confetes e fogos de artifício. Clique na faixa ou use Enter ou Espaço no botão de repetição para reiniciar a festa. O nome da equipe continua sendo um link. Com movimento reduzido, não há animação nem botão de repetição.

O perfil canônico tem carreira por equipe e edição, tabela de estatísticas individuais e resultados nos jogos com presença conhecida, totais, disciplina, marcas e galeria com fotos originais de cada campeonato. As imagens e nomes históricos são preservados. Pontos 3/1/0 são uma métrica comparativa explicitada na página; não alteram a classificação oficial. A reatribuição no Admin reorganiza a Wiki sem mover fatos entre campeonatos.

A carreira e a tabela identificam a posição definida em cada copa, inclusive a alternância entre goleiro e jogador de linha; posições específicas de linha são identificadas como tal. Quando há pelo menos um cadastro definido como goleiro, a biografia apresenta as edições correspondentes e os números de goleiro disponíveis para toda a carreira vinculada, independentemente do histórico paginado: jogos com placar, gols sofridos pelas equipes, jogos sem sofrer gols e gols marcados nessas edições. Sem partidas elegíveis, informa que faltam dados. A posição é uma classificação da copa e não garante atuação como goleiro durante toda a partida; a metodologia informa essa limitação.

A seção de confrontos e companheiros usa `/api/v1/players/{slug}/connections` para listar jogadores mais enfrentados, adversários mais vencidos, adversários para quem mais perdeu e companheiros com mais jogos juntos. As listas abrangem toda a carreira, ordenadas por quantidade e nome, e preservam todos os empates; mostram três jogadores inicialmente e usam “Ver mais” para os demais, inclusive sem JavaScript. Cada partida encerrada conta uma vez quando os dois têm participação confirmada e equipe identificada. Vitórias e derrotas consideram o placar antes dos pênaltis; empates e placares desconhecidos não entram nesses rankings. Cadastros sem vínculo permanecem separados por edição e são identificados pelo campeonato; identidades vinculadas têm link para a Wiki. Súmulas ausentes, parciais ou desatualizadas podem tornar os números incompletos.

As colunas CA/CV e o rodapé exibem cartões por campeonato e totais da carreira. O campo `Discipline` do histórico é da edição inteira, enquanto `Statistics` e `Results` permanecem restritos à equipe. Se houver transferências, os cartões da edição se repetem nas passagens, sem duplicação no total da carreira. Em edições arquivadas, cartões usam as chaves `14/16` dos agregados do Copa Fácil, quando disponíveis; sem cada chave, usam os eventos correspondentes das partidas encerradas. Em edições em andamento, usam somente súmulas de jogos encerrados. A mesma regra é usada nos totais do perfil e nas estatísticas de jogadores do campeonato. Não são fabricados eventos por partida e não é necessário reimportar ou migrar o banco para aplicar a correção aos agregados já preservados.

Todos os perfis de jogadores mantêm os sete recordes visíveis: partidas com mais gols, maior vitória, maior derrota, melhor/pior classificação final e maiores sequências de vitórias/derrotas. `Records` no perfil da API considera toda a carreira vinculada, independentemente da página do histórico. Gols individuais usam fatos conhecidos; resultados e sequências usam presença registrada. Vitórias/derrotas são comparadas pela diferença de gols, sem pênaltis de desempate, preservando recordes empatados. Sequências continuam entre campeonatos, seguem as datas e são interrompidas por empate ou presença desconhecida; ausências confirmadas não contam como jogos do jogador. Datas ausentes ou coincidentes impedem confirmar a sequência. Classificações usam a visão geral das edições encerradas, sem inventar posições ausentes.

O quadro do jogador exibe jogos, gols, cartões amarelos/vermelhos e vitórias/empates/derrotas da carreira inteira. `Results` conta cada partida encerrada com participação confirmada uma vez, mesmo com cadastros duplicados; jogos sem placar conhecido não recebem resultado. `CupsPlayed` conta edições distintas com inscrição vinculada, incluindo campeonatos em andamento, sem duplicar transferências nem depender da página do histórico. Na interface, a contagem de presenças é rotulada como “Jogos” e participações registradas como “Copas disputadas”; os nomes dos campos existentes da API permanecem compatíveis.
O perfil tem sumário lateral no desktop, títulos de seção em estilo enciclopédico e identificação do clube na legenda da foto. `Podium` conta títulos, vice-campeonatos e terceiros lugares da carreira inteira, independentemente da paginação. Cada edição encerrada conta uma conquista, pela melhor posição entre as equipes vinculadas. O lateral usa dourado quando existe título, senão prata quando existe vice, senão bronze quando existe terceiro; sem pódio, mantém a aparência neutra. As conquistas seguem a classificação final e não dependem de premiações individuais. Não são inventados dados biográficos ausentes. `Results` conta cada partida encerrada com participação confirmada uma vez, mesmo com cadastros duplicados; jogos sem placar conhecido não recebem resultado. `CupsPlayed` conta edições distintas com inscrição vinculada, incluindo campeonatos em andamento, sem duplicar transferências nem depender da página do histórico. Na interface, a contagem de presenças é rotulada como “Jogos” e participações registradas como “Copas disputadas”; os nomes dos campos existentes da API permanecem compatíveis.

`Awards` reúne concessões individuais confirmadas e a artilharia automática das edições encerradas dos vínculos ativos, incluindo edição, rodada/partida e posição na seleção quando aplicáveis. A seção de prêmios e seu link no sumário aparecem somente quando existe ao menos um reconhecimento. Apenas categorias com reconhecimentos são exibidas, incluindo artilheiro, craque do campeonato (Ballon d’Or), melhor goleiro do campeonato, seleções do campeonato/rodada, craque da partida e categorias cadastradas. Na Wiki, os cartões de melhor jogador (Bola de Ouro), melhor goleiro (Luva de Ouro) e artilheiro (Chuteira de Ouro) aparecem primeiro, com fotos dos troféus em fundo transparente e as respectivas edições. A Chuteira de Ouro usa o PNG local do MVC. Somente artilharia tem reconhecimento automático, para todos os líderes empatados com gols. Demais categorias exigem confirmação. Os sete recordes continuam visíveis mesmo sem dados.

Carreira e galeria mostram os escudos das equipes pelos endpoints de mídia existentes. Cada participação da página tem um quadro na galeria, mesmo sem foto, com a classificação final do clube (`FinalPosition`) usando os mesmos critérios da visão geral e dos recordes. Campeonatos não encerrados e posições desconhecidas são indicados explicitamente. Fotos, escudos e avatares ausentes ou que falham ao carregar usam imagens cinzas do `https://placehold.co/`, também no Angular Admin. As URLs têm somente dimensões/cores e avisos genéricos fixos (“Sem foto” / “Sem foto disponível”) e as requisições usam `no-referrer`, sem enviar nomes ou endereços dos perfis ao serviço. Nenhum placeholder é armazenado como imagem no projeto; logotipo, compartilhamento e mídias importadas são preservados.

A apresentação no topo do artigo é gerada por `PlayerBiography` a partir dos dados registrados, com o mesmo roteiro para qualquer jogador: estreia, copas e equipes; totais, média de gols, resultados e disciplina; temporada mais artilheira, melhor colocação, pódios e prêmios; e um resumo de cada passagem (jogos, gols e desfecho). Frases sem dado correspondente são omitidas — nada é inferido —, colocações só aparecem em edições encerradas e o artigo da copa (“na Copa…”, “no Campeonato…”) só é usado para nomes de gênero inequívoco; os demais usam “em”.

Títulos, vice-campeonatos e terceiros lugares ficam somente no quadro lateral, sem seção repetida no artigo ou no sumário. As seções amplas começam abaixo desse quadro. Carreira, recordes, prêmios e galeria reduzem o número de colunas conforme a largura realmente disponível, preservando cartões legíveis. A tabela de estatísticas segue os demais grids: cabe sem rolagem horizontal e vira cartões rotulados quando não há largura, inclusive a linha de totais da carreira.

A busca pública usa os mesmos critérios do Admin: acentos ignorados, partes e iniciais preservadas, sugestões de pequenas diferenças com Fastenshtein e resultados exatos primeiro. Filtros de edição e vínculos ativos são aplicados antes da comparação; nomes originais de vínculos encerrados não geram sugestões. Somente IDs/nomes/apelidos são lidos antes da classificação, e fotos são consultadas apenas para os jogadores da página.

## Imagens próprias e alternativa da origem

Com `Media__Driver=R2` na API e no MVC, `MediaLinkFilter` resolve as referências distintas de cada página ou fragmento Razor em lotes de até 256. Use `src` e `data-media-placeholder` com aspas duplas e `/imagens/{kind}/{id}` (`players`, `sourceplayers`, `teams` ou `editions`). `?editionId={id}` escolhe a foto histórica e `?cover=true` a capa. O HTML recebe URLs HTTPS assinadas e o navegador baixa os objetos diretamente do R2 privado, sem passar pelo ngrok. Não registre nem compartilhe essas URLs: permitem leitura por duas horas.

Se o download direto falhar, o navegador tenta a origem cadastrada via `original=true` e depois a alternativa visual da página. Sem link assinado ou no modo Local, permanece a rota `/imagens/{kind}/{id}`. Fotos editoriais da Home e das seleções ficam no banco e mantêm a validação de publicação. O GZIP é negociado por `Accept-Encoding` em GETs de conteúdo compressível, exceto nos perfis `/wiki/jogadores` com formulários antifalsificação. Compressão reduz bytes, não o número de requisições.

No Docker, API e Worker compartilham `worker-media`: o Worker grava em `/data/media` e a API monta o mesmo volume em `/media` somente para leitura e lê `/media/media`, separado das chaves do Admin. A origem Firebase permanece no banco. No R2, configure a mesma seção Media e credenciais nos dois serviços. A galeria usa a foto da edição, não substitui todas as fotos pela foto atual.
