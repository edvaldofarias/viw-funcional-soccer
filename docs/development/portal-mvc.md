# Portal MVC

O projeto `frontend/mvc/Viw.Mvc` consome apenas a API pública. Renderiza HTML no servidor, sem depender de JavaScript para navegação ou leitura dos dados. Não acessa diretamente o banco e não recebe a chave de monitoramento do Worker.

## Executar

Com banco criado pelas migrations, dados importados e Web API disponível:

```sh
dotnet run --project backend/src/Viw.WebApi
dotnet run --project frontend/mvc/Viw.Mvc
```

Configure `ViwApi__BaseUrl` com a origem da API e barra final. Configure `Site__PublicBaseUrl` com a origem pública definitiva, incluindo barra final. Em produção ela deve usar HTTPS. `Site__EnableIndexing` controla indexação; desenvolvimento desabilita por padrão. Não usar domínios de exemplo em produção.

Docker: `docker compose up --build webapi mvc`. O portal fica em `http://localhost:5081/`; configure conexão do banco antes. `VIW_PUBLIC_BASE_URL` ajusta a origem dos links no Compose. O ambiente do Compose é Development; configurar Production, HTTPS e indexação explicitamente na hospedagem definitiva.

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
| Versus | `/versus` |
| Prêmios oficiais | `/campeonatos/{slug}/premiacoes` |
| Busca e perfil | `/wiki`, `/wiki/jogadores` e `/wiki/jogadores/{slug}` |
| Link estável por identidade | `/wiki/jogadores/id/{id}` redireciona 301 para o slug atual |

As rotas abreviadas da tabela continuam sob a copa correspondente. Slugs vêm do cadastro; nunca são deduzidos a partir do nome ou do identificador. Dentro de qualquer campeonato, clicar no nome ou foto de um jogador abre o modal do cadastro naquela edição, nunca navega diretamente para a Wiki. Isso vale para elenco (inclusive nome na edição), súmula, estatísticas, destaques da Visão Geral e premiações. A Wiki fica acessível apenas por um link opcional dentro do modal, quando houver vínculo ativo.

O cabeçalho e o rodapé usam a mesma lista de navegação principal definida no layout, mantendo rótulos, destinos e ordem sincronizados.

## Conteúdo e qualidade

- **Celular primeiro.** Toda tela é desenhada e conferida primeiro em 360px. Nenhuma página, menu ou grid rola na horizontal; em telas de até 760px o texto de leitura tem 12px ou mais (rótulos em caixa alta, 10px), links e botões isolados têm cerca de 40px de área de toque e os menus quebram em linhas.
- Paginação e filtros de edição/ano, jogos e busca de jogador.
- Todos os horários visíveis usam Brasília (UTC−3), sem sufixo de offset, independentemente do fuso da edição, do servidor ou do dispositivo. `PortalFormat.Date` centraliza essa apresentação em cartões, súmula e Wiki; instantes e fusos da API continuam preservados. Placar desconhecido aparece como travessão. Zero confirmado permanece zero.
- Estatísticas seguem os contratos da API: partidas encerradas, presença desconhecida e súmula incompleta são apresentados sem inventar participações ou regras de classificação.
- Na tabela de estatísticas de jogadores, não exibir a coluna “Registros”. A coluna “Jogos” mostra somente o valor de `KnownAppearances`, inclusive zero, sem “confirmados” ou avisos de presença na célula. Os campos técnicos permanecem na API; o aviso geral de estatísticas é preservado.
- Em edições encerradas, todos os líderes empatados em gols recebem reconhecimento de artilheiro. Ballon d’Or e demais categorias continuam dependentes de confirmação oficial.
- Técnicos, vínculos e nomes históricos são exibidos conforme o cadastro.
- Imagens usam monogramas enquanto não houver URL pública de mídia no contrato. IDs de assets não são convertidos em URLs privadas ou links com token do Firebase.
- Recursos ausentes retornam 404; filtros inválidos, 400; indisponibilidade ou resposta inválida da API, 503 com tentativa posterior. A API continua responsável pela preservação dos dados importados.

### Estatísticas históricas

**Jogadores → Mais campeões** (`/estatisticas/mais-campeoes`) mostra os pódios das edições encerradas. Ordena por títulos, depois por vices e por terceiros, sempre do maior para o menor. O total é informativo. Empates nos três critérios compartilham a posição (1º, 2º, 2º, 4º). Cada edição conta pela melhor colocação entre as equipes do jogador. Cadastros sem vínculo permanecem separados.

As categorias são separadas em três grupos — Copas, Jogadores e Times — escolhidos por um seletor segmentado acima do menu; cada grupo abre na sua primeira categoria e o menu abaixo lista somente as categorias do grupo ativo. As rotas `/estatisticas/{categoria}` não mudam, e `/estatisticas` continua abrindo as melhores campanhas, no grupo Times. Duplas e trios artilheiros ficam em Jogadores, embora cada linha seja de uma equipe.

O menu de categorias se adapta em várias linhas, sem rolagem horizontal, e reúne campanhas por equipe e edição, sem consolidar nomes de equipes entre copas. O ranking calcula três pontos por vitória e um por empate e ordena por pontos, gols pró e saldo, nessa ordem; nos demais rankings de equipes esses critérios desempatarão a métrica principal. Ataques e defesas usam médias por jogo, sem pênaltis. Duplas e trios somam os maiores artilheiros com gols registrados da mesma equipe e edição; empates são ordenados por nome. Jogos sem sofrer gols e sequências usam partidas encerradas com placar conhecido. Posições mostram a ordem inicial depois dos filtros do formulário, e não são recalculadas pela ordenação ou busca local do DataTables.

Em **Times**, `/estatisticas/invencibilidade` exige pelo menos uma vitória no trecho sem derrotas. `/estatisticas/sem-vitoria` exige pelo menos uma derrota no trecho sem vitórias. Quando o time perde, contam também os empates desde a última vitória ou o início da campanha, até a próxima vitória. Nenhum ranking conta trechos só de empates. Ambos ignoram disputas de pênaltis e omitem campanhas com data, placar ou participante desconhecido ou partidas na mesma data/hora.

Em `/versus`, campanhas são comparadas por equipe e edição; como equipes não são unificadas entre edições, confrontos diretos só são apurados entre campanhas da mesma edição. A rota anterior `/estatisticas/versus` redireciona preservando os filtros. A comparação de jogadores usa identidades unificadas e totais da carreira; confrontos exigem presença confirmada de ambos em equipes opostas, sem atribuição ambígua. A posição na edição usa a classificação geral da campanha, provisória em edições em andamento e exibida como `—` quando desconhecida. Títulos de jogadores usam o pódio da carreira. Gols exibem o nome unificado quando houver vínculo. Nos confrontos, gols de equipes vêm dos placares e gols individuais e cartões vêm das súmulas, sem atribuir agregados de edição a partidas. Súmulas ausentes, presenças desconhecidas e gols ou cartões não registrados podem deixar os totais incompletos. Placar desconhecido não conta como vitória ou empate, e pênaltis não alteram o resultado. Indicadores favorecem valores menores para posição, derrotas, gols contra e cartões e valores maiores para os demais critérios; valores iguais usam `=`, enquanto dados parciais/desconhecidos não têm indicador.

O Versus aceita de 2 a 8 campanhas ou jogadores distintos. Os parâmetros `esquerda` e `direita` preservam os links de duelos; repita `extra` para adicionar até seis opções. Com três ou mais participantes, cada indicador destaca em verde os melhores valores conhecidos, inclusive empates. Em telas menores os valores aparecem com os nomes por indicador. Cada partida entre selecionados aparece uma vez; os totais do confronto são exclusivos dos duelos.

Antes dos confrontos, **Jogadores em comum** cruza os elencos pelo slug da Wiki vinculado, inclusive entre edições diferentes. Exige presença confirmada em pelo menos duas das campanhas selecionadas. Cada cartão lista somente as campanhas com presença confirmada, sem repetir inscrições. **Times em comum** lista cada equipe por edição em que pelo menos dois dos jogadores selecionados tiveram presença confirmada. O cartão identifica esses jogadores sem repetir inscrições. Não é necessário que tenham participado da mesma partida.

Cada confronto apresenta uma mini súmula com gols, cartões amarelos e vermelhos registrados sob a equipe correspondente. Eventos sem equipe identificada aparecem separadamente; nomes vinculados usam a identidade unificada.

Os grids apresentam os dados em colunas ordenáveis: jogos e resultados das campanhas, gols marcados ou sofridos, integrantes e gols individuais de duplas e trios, cartões amarelos e vermelhos e jogos finalizados das copas.

Cartões por equipe usam o total da edição do cadastro quando inscrições e súmulas apontam para uma única equipe e os cadastros nas súmulas estão identificados, substituindo e nunca somando os cartões das mesmas súmulas. Quando um cadastro aparece em mais de uma equipe, usam-se apenas as súmulas atribuídas a cada equipe; se diferirem do total da edição, as equipes são sinalizadas como parciais. Súmulas sem identificador do cadastro também impedem a substituição pelos totais e sinalizam a equipe como parcial. Cartões por jogador usam o total da edição retornado pela API, inclusive agregados históricos disponíveis; ambos podem ser incompletos. Artilheiros incluem todos os líderes empatados com gols, inclusive em edições em andamento, identificados como líderes e não como prêmio oficial. As categorias aceitam busca e filtro de edição e deixam as limitações visíveis.

Os rankings de copas contam jogos finalizados, inclusive sem placar conhecido, e gols nos placares conhecidos dessas partidas (inclusive sem fase e sem pênaltis). Jogadores com gols são contados uma vez por identidade vinculada ou por cadastro sem vínculo; cartões são contados por cadastro, sem duplicar inscrições ou transferências. Os cartões reúnem os cadastros com estatísticas de partida e os inscritos nos elencos, usando o total de disciplina da edição, com agregados disponíveis em edições arquivadas. Cadastros ausentes dessas fontes não são contados. Edições sem dados para a métrica são omitidas; valores podem ser parciais.

Em Geral, goleadas incluem partidas encerradas com diferença de pelo menos quatro gols. O filtro permite todas as fases, primeira fase ou mata-mata; o último considera as fases posteriores à primeira fase cadastrada. Partidas sem fase identificada aparecem apenas em todas as fases. A antiga rota de goleadas no mata-mata redireciona para o filtro correspondente. Em Copas ficam os rankings de gols, cartões e jogadores diferentes marcando. Cartões por copa usam os agregados disponíveis por cadastro e não atribuem cartões a jogos; a ausência de registros pode reduzir os totais. A antiga rota de cartões por jogo redireciona para cartões por copa.

Os grids históricos exibem o logo da edição junto à competição, usando o mesmo mecanismo de imagem e fallback dos demais cartões do portal. Nos rankings de cartões, CA e CV ficam em colunas numéricas separadas.

Nos rankings históricos de jogadores, duplas e trios, cadastros com vínculo ativo exibem o nome da identidade unificada da Wiki; sem vínculo, exibem o nome da edição. A busca também aceita o nome original. Em artilheiros, duplas e trios as métricas continuam separadas por cadastro e edição.

Em cartões por jogador, cadastros com identidade unificada aparecem em **uma única linha**, somando os cartões de todas as edições selecionadas; a coluna de campeonato mostra a quantidade de copas (ou a própria edição, quando há só uma) e a busca aceita o nome de qualquer uma delas. Cadastros sem vínculo continuam com uma linha por edição, pois não há como afirmar que são a mesma pessoa. O nome traz a foto — a da identidade unificada ou, sem vínculo, a do cadastro na edição — e a coluna “Jogos” soma as presenças confirmadas (`KnownAppearances`) das mesmas edições dos cartões. Artilheiros por copa também exibem a foto do cadastro na edição.

Mais vitórias, mais derrotas e melhor aproveitamento usam `/api/v1/players/results`: a API agrega os resultados no banco e o portal apenas ordena e exibe, sem consultar súmulas uma a uma. Valem os jogos encerrados com presença confirmada, sem pênaltis; jogadores unificados somam todas as copas e cadastros sem vínculo aparecem por edição. Aproveitamento é pontos conquistados sobre pontos disputados (3 por vitória, 1 por empate) e exige ao menos `StatisticsController.MinimumRateGames` (5) jogos com resultado. Desempates: em vitórias, maior aproveitamento; em derrotas, menor aproveitamento; em aproveitamento, mais jogos. Quem não tem vitória (ou derrota) não entra no ranking correspondente.

Mais gols e mais hat-tricks usam a mesma consulta. Gols são os registrados nas súmulas de partidas encerradas, mesmo sem presença confirmada; hat-trick é uma partida com três ou mais gols do jogador. Em gols, a coluna de média usa os jogos com presença confirmada (travessão quando não há) e desempata pela maior média; em hat-tricks, o desempate é o total de gols. Diferem de “Artilheiros por copa”, que lista apenas os líderes de cada edição.

Em Jogadores, **Goleiros menos vazados** ordena pela menor média de gols sofridos por jogo e, no empate, pelo menor total de gols sofridos. A média é `gols sofridos / jogos com placar conhecido`, sem mínimo de jogos; ambos exigem participação confirmada e partida encerrada. Os gols sofridos são os da equipe na partida inteira, não uma atribuição individual: o arquivo não informa minutos nem trocas de goleiro. **Goleiros artilheiros** ordena pelos gols registrados em partidas encerradas, mesmo sem presença confirmada. Ambos consideram apenas as edições em que o cadastro foi definido como goleiro, consolidam vínculos ativos e mantêm cadastros sem vínculo separados por edição. A posição é definida por copa, não por partida; dados ausentes ou parciais podem afetar os totais.

Mais gols em um jogo lista cada atuação com pelo menos três gols registrados em partida encerrada, em todas as edições. Uma pessoa pode aparecer mais de uma vez, em partidas diferentes; súmulas incompletas são sinalizadas.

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

## Home institucional

A rota `/` consulta `GET /api/v1/home` pelo `ViwApiClient` a cada acesso. Se `Enabled` for falso, o MVC redireciona para `/campeonatos` sem consultar o Instagram. Somente a API fornece o conteúdo original antes da primeira publicação. Se a configuração não puder ser consultada, o MVC retorna 503 para não reativar seções ou contatos desativados.

A página exibe apenas seções e cartões habilitados. Os professores ilustrativos aparecem apenas na versão original (`Version == Guid.Empty`) sem professores cadastrados. Após a publicação, uma lista vazia oculta a seção. As fotos são carregadas sob demanda pelo proxy MVC, que consulta `GET /api/v1/home/photos/{id}`. Sem `PhotoId`, a página usa uma ilustração local.

Cada unidade informa sua grade em texto livre, com uma linha por dia, por exemplo `Terça: 19h às 20h, 20h às 21h`. A Home não calcula a duração dos treinos, efetua reservas ou controla presenças.

O portal usa cópias locais otimizadas das marcas da VIW: `viw-circular.png` no cabeçalho e rodapé de todas as páginas (`_Brand.cshtml`) e no perfil do Instagram, `viw-ciano.png` no campo e `viw-icon.png` na aba do navegador. Os originais ficam no R2 em `media/viw-{circular,ciano,preto}-<sha256>.png`. A exibição não depende de acesso público ao bucket.

Com `VIW_VISITS_KEY` configurada, o MVC envia visualizações de páginas GET renderizadas com sucesso após concluir a resposta. Arquivos, redirecionamentos, erros e parâmetros de busca ficam de fora. Veja [Visitas no Admin](admin.md).

A abertura usa um campo SVG original (`_TrainingField.cshtml`). A rolagem nativa controla o circuito físico, as trocas de passe no jogo reduzido e a taça do campeonato interno. O `training-story.js` sincroniza cada cena com a posição do texto. Sem JavaScript, com movimento reduzido ou em telas com menos de 500 px de altura, a apresentação mantém o campo estático e todos os textos e links disponíveis.

Os botões de aula experimental na abertura e na seção de treinos usam o telefone e a mensagem publicados. Sem telefone, usam o link original `https://wa.me/message/VEKIJIMYIVQEA1`. Desabilitar `whatsapp` oculta os dois botões.

Com `gallery` habilitada, o carrossel consulta até dez publicações recentes pela API oficial com Instagram Login. Valida a conta profissional contra o perfil publicado, sem `@` (padrão: `viwfuncionalsoccer`), e mantém o resultado em memória por perfil por 15 minutos. É necessário criar um aplicativo Meta, conceder a permissão `instagram_business_basic` e configurar um token de acesso válido da própria conta em `Instagram__AccessToken` (ou `VIW_INSTAGRAM_ACCESS_TOKEN` no Compose). Mantenha o token fora do repositório, renove-o antes do vencimento e recrie o contêiner ao alterá-lo. Sem token, sem posts ou em caso de falha, o carrossel mantém o link do perfil e exibe cartões ilustrativos apenas na versão original. As imagens dos posts usam carregamento sob demanda do CDN do Instagram.

O `home.js` revela as seções por proximidade com a tela e sincroniza a rota com a rolagem quando há duas ou mais unidades. O desenho é esquemático e segue a ordem publicada. Cada link “Como chegar” abre o Google Maps com o endereço completo da unidade. Sem JavaScript ou com movimento reduzido, a rota completa e os perfis permanecem legíveis.

## Visão do campeonato

A aba **Jogos** abre na primeira rodada. O calendário separa a primeira fase por número de rodada e as demais fases por ordem cadastrada. A navegação mantém equipe e situação e reinicia a paginação. **Todos os jogos** inclui também partidas sem fase ou rodada.

O portal usa Bootstrap 5.3.8 com arquivos locais e licença MIT em `wwwroot/lib/bootstrap`. A Visão Geral não duplica listagens de jogos por fase, equipes/elencos ou a tabela de artilharia: essas informações continuam nas abas próprias. Os nomes confirmados das fases podem ser configurados em `PhaseNames` no catálogo do Worker, sem inferir regras de edições antigas.

A aba **Primeira Fase**, imediatamente após Visão Geral, usa `/campeonatos/{slug}/primeira-fase` e seleciona a fase pelo menor `SortOrder`. Mostra posição e pontos informados pela fonte; valores ausentes aparecem como traço. Quando a fase tem grupos — configurados em `PhaseGroups` no catálogo ou inferidos automaticamente dos confrontos na importação — exibe uma tabela por grupo (Grupo A, Grupo B...), fiel à apresentação da fonte. Dentro do grupo, as equipes são ordenadas pelos pontos oficiais e, no empate, pela posição global da fase registrada pela fonte; a posição exibida é relativa ao grupo. J/V/E/D e gols continuam considerando todos os jogos encerrados da fase, inclusive cruzados entre grupos. Fases sem grupos (pontos corridos, por exemplo) mantêm uma tabela única. As tabelas reutilizam `_Standings` com o mesmo `table-wrap`, escudos e DataTables das estatísticas dos jogadores; a primeira fase consulta apenas edição e visão de competição.

A inferência automática se limita à primeira fase; confrontos do mata-mata não criam grupos. A API resolve os participantes por `CompetitionGroupTeam` (edição/fase/equipe), não por um grupo único no cadastro da equipe. Após a migration `ScopeGroupTeamsToPhase`, o mapper v9 reconcilia dados antigos sem apagar o banco. A validação deve conferir os nomes e a quantidade de linhas em cada `tbody`, não apenas a presença dos títulos Grupo A/B. Letras inferidas não substituem a configuração editorial oficial; consulte [o fluxo de importação](../worker/import-pipeline.md).

Edições arquivadas mostram no topo um pódio com campeão em dourado, vice em prata e terceiro em bronze, preservando todos os empatados e posições desconhecidas da API. Abaixo vêm os três maiores totais **positivos e distintos** da artilharia, com todos os jogadores empatados em cada total (dois líderes não eliminam o segundo maior total). Isso é uma apresentação estatística; apenas a liderança gera o reconhecimento automático já existente. Melhor jogador depende de Ballon d’Or de âmbito Championship confirmado no Admin; sem atribuição, uma mensagem explícita é exibida. Não criar concessões em GET ou inferir craque a partir de gols.

A classificação completa, do primeiro ao último, fica abaixo dos destaques; em edições em andamento não há pódio ou vencedores finais. A tabela usa `Overview.Overall`, sem recalcular posições no MVC. Em edições encerradas, o resultado oficial da origem (`teams.*.col`) tem prioridade e pode definir o pódio sem placar dos pênaltis. Sem resultado oficial, a classificação considera a fase mais avançada disputada e decisões de colocação, mantendo empates; pênaltis podem decidir posições, mas nunca entram nos gols. O método fica em um expansível, não em um parágrafo longo inicial. URLs antigas `?visao=fase` e `?visao=geral` redirecionam permanentemente para a nova aba e a Visão Geral, respectivamente; a nova aba também está no sitemap.

O painel estatístico usa todas as páginas das estatísticas individuais e todos os jogos da visão de competição, deduplicados por ID: equipes, jogadores com estatísticas, jogos encerrados, gols no placar, média por jogo com placar conhecido, cartões amarelos/vermelhos, empates, vitórias mandantes/visitantes, jogos sem gols e jogadores que marcaram. Jogos em andamento/cancelados, participantes indefinidos ou placares desconhecidos não entram nas métricas de placar; sem partidas válidas, a média é “—”. Cartões seguem os totais da API, inclusive disciplina histórica de edições arquivadas; não são reconstruídos por equipe.

Melhores ataques, piores defesas, melhores defesas e mais vitórias mostram as três primeiras equipes por total e todos os empatados no corte, sempre com a quantidade de jogos; não confundir total com média. Jogos com mais gols e maiores goleadas mostram até três partidas encerradas com placares conhecidos, com desempate apenas de exibição por data/ID; goleadas excluem empates e não somam pênaltis. Não há classificação por eficiência presumida ou estatísticas não disponíveis nos contratos.

O Angular Admin usa o mesmo Bootstrap e é servido pela Web API em `http://localhost:5080/admin/`, sem contêiner Angular separado. Após atualizar o código, reconstrua os serviços de aplicação pelo Compose mantendo as variáveis de conexão e os volumes existentes.

## Wiki do jogador

O destaque de pódio usa a primeira edição encerrada do catálogo (ano e semestre decrescentes), não a última participação do jogador. Vale a melhor colocação final entre suas equipes nessa edição. Os três primeiros recebem medalha, equipe e campeonato no cabeçalho. Somente esses perfis carregam a celebração de cinco segundos com confetes e fogos de artifício. Clique na faixa ou use Enter ou Espaço no botão de repetição para reiniciar a festa. O nome da equipe continua sendo um link. Com movimento reduzido, não há animação nem botão de repetição.

O perfil canônico tem carreira por equipe e edição, tabela de estatísticas individuais e resultados nos jogos com presença conhecida, totais, disciplina, marcas e galeria com fotos originais de cada campeonato. As imagens e nomes históricos são preservados. Pontos 3/1/0 são uma métrica comparativa explicitada na página; não alteram a classificação oficial. A reatribuição no Admin reorganiza a Wiki sem mover fatos entre campeonatos.

A carreira e a tabela identificam a posição definida em cada copa, inclusive a alternância entre goleiro e jogador de linha; posições específicas de linha são identificadas como tal. Quando há pelo menos um cadastro definido como goleiro, a biografia apresenta as edições correspondentes e os números de goleiro disponíveis para toda a carreira vinculada, independentemente do histórico paginado: jogos com placar, gols sofridos pelas equipes, jogos sem sofrer gols e gols marcados nessas edições. Sem partidas elegíveis, informa que faltam dados. A posição é uma classificação da copa e não garante atuação como goleiro durante toda a partida; a metodologia informa essa limitação.

A seção de confrontos e companheiros usa `/api/v1/players/{slug}/connections` para listar jogadores mais enfrentados, adversários mais vencidos, adversários para quem mais perdeu e companheiros com mais jogos juntos. As listas abrangem toda a carreira, ordenadas por quantidade e nome, e preservam todos os empates; mostram três jogadores inicialmente e usam “Ver mais” para os demais, inclusive sem JavaScript. Cada partida encerrada conta uma vez quando os dois têm participação confirmada e equipe identificada. Vitórias e derrotas consideram o placar antes dos pênaltis; empates e placares desconhecidos não entram nesses rankings. Cadastros sem vínculo permanecem separados por edição e são identificados pelo campeonato; identidades vinculadas têm link para a Wiki. Súmulas ausentes, parciais ou desatualizadas podem tornar os números incompletos.

As colunas CA/CV e o rodapé exibem cartões por campeonato e totais da carreira. O campo `Discipline` do histórico é da edição inteira, enquanto `Statistics` e `Results` permanecem restritos à equipe. Se houver transferências, os cartões da edição se repetem nas passagens, sem duplicação no total da carreira. Em edições arquivadas, cartões usam as chaves `14/16` dos agregados do Copa Fácil, quando disponíveis; sem cada chave, usam os eventos correspondentes das partidas encerradas. Em edições em andamento, usam somente súmulas de jogos encerrados. A mesma regra é usada nos totais do perfil e nas estatísticas de jogadores do campeonato. Não são fabricados eventos por partida e não é necessário reimportar ou migrar o banco para aplicar a correção aos agregados já preservados.

Todos os perfis de jogadores mantêm os sete recordes visíveis: partidas com mais gols, maior vitória, maior derrota, melhor/pior classificação final e maiores sequências de vitórias/derrotas. `Records` no perfil da API considera toda a carreira vinculada, independentemente da página do histórico. Gols individuais usam fatos conhecidos; resultados e sequências usam presença registrada. Vitórias/derrotas são comparadas pela diferença de gols, sem pênaltis de desempate, preservando recordes empatados. Sequências continuam entre campeonatos, seguem as datas e são interrompidas por empate ou presença desconhecida; ausências confirmadas não contam como jogos do jogador. Datas ausentes ou coincidentes impedem confirmar a sequência. Classificações usam a visão geral das edições encerradas, sem inventar posições ausentes.

O quadro do jogador exibe jogos, gols, cartões amarelos/vermelhos e vitórias/empates/derrotas da carreira inteira. `Results` conta cada partida encerrada com participação confirmada uma vez, mesmo com cadastros duplicados; jogos sem placar conhecido não recebem resultado. `CupsPlayed` conta edições distintas com inscrição vinculada, incluindo campeonatos em andamento, sem duplicar transferências nem depender da página do histórico. Na interface, a contagem de presenças é rotulada como “Jogos” e participações registradas como “Copas disputadas”; os nomes dos campos existentes da API permanecem compatíveis.
O perfil tem sumário lateral no desktop, títulos de seção em estilo enciclopédico e identificação do clube na legenda da foto. `Podium` conta títulos, vice-campeonatos e terceiros lugares da carreira inteira, independentemente da paginação. Cada edição encerrada conta uma conquista, pela melhor posição entre as equipes vinculadas. O lateral usa dourado quando existe título, senão prata quando existe vice, senão bronze quando existe terceiro; sem pódio, mantém a aparência neutra. As conquistas seguem a classificação final e não dependem de premiações individuais. Não são inventados dados biográficos ausentes. `Results` conta cada partida encerrada com participação confirmada uma vez, mesmo com cadastros duplicados; jogos sem placar conhecido não recebem resultado. `CupsPlayed` conta edições distintas com inscrição vinculada, incluindo campeonatos em andamento, sem duplicar transferências nem depender da página do histórico. Na interface, a contagem de presenças é rotulada como “Jogos” e participações registradas como “Copas disputadas”; os nomes dos campos existentes da API permanecem compatíveis.

`Awards` reúne concessões individuais confirmadas e a artilharia automática das edições encerradas dos vínculos ativos, incluindo edição, rodada/partida e posição na seleção quando aplicáveis. A seção de prêmios e seu link no sumário aparecem somente quando existe ao menos um reconhecimento. Apenas categorias com reconhecimentos são exibidas, incluindo artilheiro, craque do campeonato (Ballon d’Or), seleções do campeonato/rodada, craque da partida e categorias cadastradas. Somente artilharia tem reconhecimento automático, para todos os líderes empatados com gols; demais categorias exigem confirmação. Os sete recordes continuam visíveis mesmo sem dados.

Carreira e galeria mostram os escudos das equipes pelos endpoints de mídia existentes. Cada participação da página tem um quadro na galeria, mesmo sem foto, com a classificação final do clube (`FinalPosition`) usando os mesmos critérios da visão geral e dos recordes. Campeonatos não encerrados e posições desconhecidas são indicados explicitamente. Fotos, escudos e avatares ausentes ou que falham ao carregar usam imagens cinzas do `https://placehold.co/`, também no Angular Admin. As URLs têm somente dimensões/cores e avisos genéricos fixos (“Sem foto” / “Sem foto disponível”) e as requisições usam `no-referrer`, sem enviar nomes ou endereços dos perfis ao serviço. Nenhum placeholder é armazenado como imagem no projeto; logotipo, compartilhamento e mídias importadas são preservados.

A apresentação no topo do artigo é gerada por `PlayerBiography` a partir dos dados registrados, com o mesmo roteiro para qualquer jogador: estreia, copas e equipes; totais, média de gols, resultados e disciplina; temporada mais artilheira, melhor colocação, pódios e prêmios; e um resumo de cada passagem (jogos, gols e desfecho). Frases sem dado correspondente são omitidas — nada é inferido —, colocações só aparecem em edições encerradas e o artigo da copa (“na Copa…”, “no Campeonato…”) só é usado para nomes de gênero inequívoco; os demais usam “em”.

Títulos, vice-campeonatos e terceiros lugares ficam somente no quadro lateral, sem seção repetida no artigo ou no sumário. As seções amplas começam abaixo desse quadro. Carreira, recordes, prêmios e galeria reduzem o número de colunas conforme a largura realmente disponível, preservando cartões legíveis. A tabela de estatísticas segue os demais grids: cabe sem rolagem horizontal e vira cartões rotulados quando não há largura, inclusive a linha de totais da carreira.

A busca pública usa os mesmos critérios do Admin: acentos ignorados, partes e iniciais preservadas, sugestões de pequenas diferenças com Fastenshtein e resultados exatos primeiro. Filtros de edição e vínculos ativos são aplicados antes da comparação; nomes originais de vínculos encerrados não geram sugestões. Somente IDs/nomes/apelidos são lidos antes da classificação, e fotos são consultadas apenas para os jogadores da página.

## Imagens próprias e alternativa da origem

O portal usa `/imagens/{kind}/{id}`, encaminhando para `/api/media/{kind}/{id}` na API. `kind`: players, teams ou editions; `editionId` escolhe foto histórica e `cover=true` a capa da edição. A API lê primeiro o arquivo identificado por hash no storage Local ou R2. Se faltar ou falhar (tempo limite de 2 segundos), redireciona para a URL original HTTPS cadastrada de um host permitido. Sem ambas, o cliente exibe a imagem cinza do placehold.co. A API não recebe URL nem caminho arbitrário do cliente.

No Docker, API e Worker compartilham `worker-media`: o Worker grava em `/data/media` e a API monta o mesmo volume em `/media` somente para leitura e lê `/media/media`, separado das chaves do Admin. A origem Firebase permanece no banco. No R2, configure a mesma seção Media e credenciais nos dois serviços. A galeria usa a foto da edição, não substitui todas as fotos pela foto atual.
