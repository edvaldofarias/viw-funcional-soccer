namespace Viw.Contracts.Catalog;

/// <summary>Conteúdo editorial da página inicial. A versão vazia representa a página original.</summary>
public sealed record HomeContent(Guid Version, bool Enabled, string Instagram, string Phone, string Message,
    HomeSection[] Sections, HomeUnit[] Units, HomeTeacher[] Teachers)
{
    /// <summary>Exibe a Home de jogadores em vez da institucional.</summary>
    public bool LegendsHome { get; init; }

    /// <summary>Controla o RAIO-X independentemente da Home. Publicações antigas mantêm o recurso ativo.</summary>
    public bool RaioXEnabled { get; init; } = true;

    /// <summary>Conteúdo anterior à primeira publicação pelo administrador.</summary>
    public static HomeContent Default => new(Guid.Empty, true, "viwfuncionalsoccer", "", "",
    [
        new("hero", true, "VIW FUNCIONAL SOCCER", "Sai do sofá.", "Vem pra VIW.",
            "Ganhe fôlego, aprimore sua técnica e leve o que aprendeu para o campeonato interno da VIW.",
            "Conheça nossos treinos", [new(true, "", "TREINO."), new(true, "", "EVOLUÇÃO."), new(true, "", "RESENHA.")]),
        new("fitness", true, "01 / Preparo físico", "Mais fôlego.", "Mais ritmo.",
            "Acelere entre os cones, mude de direção e acerte a passada na escada de agilidade. A cada volta, você trabalha coordenação e resistência.", "", []),
        new("technique", true, "02 / Técnica e tática", "Menos espaço.", "Mais visão.",
            "No jogo reduzido, a marcação chega rápido. Domine a bola, procure o companheiro livre e escolha entre o passe e a finalização nos golzinhos.", "", []),
        new("cup", true, "03 / Campeonato interno", "Do treino", "à Copa VIW.",
            "Agora é pra valer. No campeonato interno da VIW, você usa o fôlego para voltar na marcação e a técnica para decidir a jogada com seu time.",
            "Conheça os campeonatos", []),
        new("gallery", true, "DENTRO E FORA DE CAMPO", "Nosso jogo em fotos.", "", "", "Ver perfil no Instagram", []),
        new("locations", true, "Unidades VIW", "Onde você joga?", "", "", "", []),
        new("about", true, "PRAZER, SOMOS A VIW", "Treino de verdade.", "Futebol de perto.",
            "Passe, condução, finalização, agilidade e coordenação: o futebol começa no treino. Entre circuitos, coletivos e copas, a VIW reúne aprendizado, convivência e vontade de jogar.",
            "Conheça nosso dia a dia no Instagram", [new(true, "", "Fundamentos, preparo e bola no pé.")]),
        new("training", true, "DO TREINO PARA O JOGO", "Encontre seu lugar em campo.", "", "", "",
        [
            new(true, "01 / FUNDAMENTOS", "Mais bola", "no pé.", "Trabalhos de passe, condução e finalização, com exercícios individuais e em parceria."),
            new(true, "02 / MOVIMENTO", "Evolução", "no treino.", "Circuitos, coordenação e agilidade para trabalhar o movimento que faz parte do futebol."),
            new(true, "03 / TURMAS E KIDS", "Futebol para", "compartilhar.", "Treinos em turma, coletivos e atividades para a garotada. Consulte as opções e os horários com a equipe.")
        ]),
        new("explore", true, "ENTRE NO NOSSO JOGO", "A VIW, em cada capítulo.", "", "", "",
        [
            new(true, "01 / AS COPAS", "A disputa", "tem história.", "Encontre as edições, conheça as equipes e acompanhe jogos, estatísticas e premiações.", "Explorar campeonatos", "/campeonatos"),
            new(true, "02 / OS PROTAGONISTAS", "Quem entra", "em campo.", "Conheça os jogadores e acompanhe suas trajetórias de uma copa à outra.", "Conhecer os jogadores", "/wiki/jogadores"),
            new(true, "03 / A NOSSA MEMÓRIA", "O jogo passa.", "A história fica.", "Revisite as copas e os registros que fazem parte da memória da VIW.", "Visitar a Wiki VIW", "/wiki")
        ]),
        new("coaches", true, "Nossos professores", "Quem treina com você.", "", "", "", []),
        new("social", true, "O JOGO CONTINUA POR LÁ", "Acompanhe a VIW.", "Faça parte dessa história.",
            "Conheça as turmas e fale com a VIW pelo Instagram para saber como participar.", "", []),
        new("whatsapp", true, "", "", "", "", "Agendar aula experimental", [])
    ],
    [
        new("Arena Santa Lídia", "Mauá", "SP", "R. dos Andradas, 121 - Jardim Santa Lídia", "09310-570",
            "Terça: 19h às 20h, 20h às 21h\nQuinta: 19h às 20h, 20h às 21h\nSábado: 08h às 09h"),
        new("Cobra Ball", "Santo André", "SP", "Av. dos Estados, 8361 - Tamanduateí 8", "09210-580",
            "Segunda: 18h às 19h, 19h às 20h\nQuarta: 18h às 19h, 19h às 20h"),
        new("Show de Bola - ABC", "Santo André", "SP", "R. Júlio Dantas, 210 - Jardim Stella", "09185-780",
            "Terça: 20h às 21h\nQuinta: 20h às 21h\nSábado: 08h às 09h, 09h às 10h"),
        new("Arena Pro Beach", "São Bernardo do Campo", "SP", "Av. Cézar Magnani, 840 - Paulicéia", "09694-000",
            "Segunda: 19h às 20h, 20h às 21h\nQuarta: 19h às 20h, 20h às 21h")
    ], []);
}

/// <summary>Bloco da Home com chave estável e cartões ordenados.</summary>
public sealed record HomeSection(string Key, bool Enabled, string Label, string Title, string Highlight,
    string Description, string Action, HomeCard[] Cards);

/// <summary>Item editorial, opcionalmente com link.</summary>
public sealed record HomeCard(bool Enabled, string Label, string Title, string Highlight = "",
    string Description = "", string Action = "", string Url = "");

/// <summary>Unidade com horários e foto opcional. Photo é enviado somente ao substituir o JPEG.</summary>
public sealed record HomeUnit(string Name, string City, string State, string Street, string PostalCode,
    string Schedule, Guid? PhotoId = null, string? Photo = null);

/// <summary>Apresentação do técnico na Home. O nome é sempre obtido do cadastro oficial.</summary>
public sealed record HomeTeacher(Guid CoachId, string Name, string Role, string Bio, Guid? PhotoId = null, string? Photo = null);
