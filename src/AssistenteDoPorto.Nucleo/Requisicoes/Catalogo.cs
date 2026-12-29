namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>As categorias do trabalho portuário avulso, as mesmas do Escala dos Avulsos.</summary>
public enum Categoria
{
    Capatazia,
    Estiva,
    ConferenciaDeCarga,
    ConsertoDeCarga,
    VigilanciaDeEmbarcacoes,
    Bloco,
}

/// <summary>Os quatro turnos de seis horas do porto de Santos.</summary>
public enum Turno
{
    /// <summary>Da 1h às 7h.</summary>
    Madrugada,

    /// <summary>Das 7h às 13h.</summary>
    Manha,

    /// <summary>Das 13h às 19h.</summary>
    Tarde,

    /// <summary>Das 19h à 1h do dia seguinte.</summary>
    Noite,
}

/// <summary>
/// As funções que o leitor de requisições conhece, cada uma na sua categoria.
/// É um catálogo de exemplo para o estudo, não a lista da convenção coletiva.
/// Daqui sai o <c>enum</c> do esquema (ADR-0010): o modelo só pode escolher o que
/// está aqui, ou dizer <see cref="Outra"/>.
/// </summary>
public static class CatalogoDeFuncoes
{
    /// <summary>A saída para uma função que o catálogo não tem: o modelo escolhe esta e copia o que leu.</summary>
    public const string Outra = "Outra";

    public static IReadOnlyDictionary<string, Categoria> Funcoes { get; } = new Dictionary<string, Categoria>(StringComparer.Ordinal)
    {
        ["Trabalhador de capatazia"] = Categoria.Capatazia,
        ["Operador de empilhadeira"] = Categoria.Capatazia,
        ["Estivador"] = Categoria.Estiva,
        ["Sinaleiro"] = Categoria.Estiva,
        ["Contramestre de terno"] = Categoria.Estiva,
        ["Operador de guindaste de bordo"] = Categoria.Estiva,
        ["Conferente"] = Categoria.ConferenciaDeCarga,
        ["Conferente chefe"] = Categoria.ConferenciaDeCarga,
        ["Consertador"] = Categoria.ConsertoDeCarga,
        ["Vigia de embarcação"] = Categoria.VigilanciaDeEmbarcacoes,
        ["Trabalhador de bloco"] = Categoria.Bloco,
    };

    public static string Nome(Categoria categoria) => categoria switch
    {
        Categoria.Capatazia => "capatazia",
        Categoria.Estiva => "estiva",
        Categoria.ConferenciaDeCarga => "conferência de carga",
        Categoria.ConsertoDeCarga => "conserto de carga",
        Categoria.VigilanciaDeEmbarcacoes => "vigilância de embarcações",
        Categoria.Bloco => "bloco",
        _ => throw new ArgumentOutOfRangeException(nameof(categoria)),
    };
}

/// <summary>Um período de trabalho: um dia e um turno, no horário de Brasília.</summary>
public sealed record Periodo(DateOnly Dia, Turno Turno)
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static TimeZoneInfo FusoDoPorto => Brasilia;

    /// <summary>Quando o período começa. A noite é do dia em que começa, às 19h.</summary>
    public DateTimeOffset Inicio
    {
        get
        {
            var hora = Turno switch
            {
                Turno.Madrugada => 1,
                Turno.Manha => 7,
                Turno.Tarde => 13,
                Turno.Noite => 19,
                _ => throw new InvalidOperationException(),
            };
            var local = Dia.ToDateTime(new TimeOnly(hora, 0));

            return new DateTimeOffset(local, Brasilia.GetUtcOffset(local));
        }
    }

    public string Horario => Turno switch
    {
        Turno.Madrugada => "da 1h às 7h",
        Turno.Manha => "das 7h às 13h",
        Turno.Tarde => "das 13h às 19h",
        Turno.Noite => "das 19h à 1h",
        _ => throw new InvalidOperationException(),
    };
}
