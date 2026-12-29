using Anthropic.Models.Beta.Messages;
using AssistenteDoPorto.Claude;

namespace AssistenteDoPorto.Terminal;

/// <summary>O que vem na linha de comando.</summary>
/// <param name="Pergunta">Com ela, o programa responde uma vez e fecha (bom para scripts e para comparar esforços).</param>
/// <param name="Requisicao">Com ela, o programa lê esta requisição (Parte 2) e fecha.</param>
/// <param name="Busca">Com ela, o programa mostra o que a busca acha nas normas (Parte 3) e fecha.</param>
/// <param name="Norma">Com ela, o programa responde esta pergunta com base nas normas e fecha.</param>
/// <param name="Indexar">Põe as normas no índice (ou confere que já estão) e fecha.</param>
/// <param name="MedirBusca">Mede a busca com as perguntas de referência e fecha.</param>
internal sealed record Argumentos(
    OpcoesDoClaude Claude,
    bool MostrarRaciocinio,
    string? Pergunta,
    bool Ajuda,
    string? Requisicao = null,
    string? Busca = null,
    string? Norma = null,
    bool Indexar = false,
    bool MedirBusca = false)
{
    public const string Uso = """
        Uso: assistente-do-porto [opções]

          --modelo <id>          o modelo (padrão: claude-opus-5-6)
          --esforco <nível>      low, medium, high, xhigh ou max (padrão: medium)
          --raciocinio           mostra o resumo do raciocínio antes da resposta
          --pergunta "<texto>"   responde só esta pergunta e fecha
          --requisicao "<texto>" lê só esta requisição de mão de obra e fecha
          --busca "<texto>"      mostra o que a busca acha nas normas e fecha (sem custo)
          --norma "<pergunta>"   responde com base nas normas, citando as fontes, e fecha
          --indexar              põe as normas no índice do Postgres e fecha
          --medir-busca          mede a busca com as perguntas de referência e fecha (sem custo)
          --ajuda                mostra esta ajuda
        """;

    private static readonly Dictionary<string, Effort> Esforcos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["low"] = Effort.Low,
        ["medium"] = Effort.Medium,
        ["high"] = Effort.High,
        ["xhigh"] = Effort.Xhigh,
        ["max"] = Effort.Max,
    };

    /// <exception cref="ArgumentException">Uma opção desconhecida ou sem valor; a mensagem diz qual.</exception>
    public static Argumentos Ler(IReadOnlyList<string> args)
    {
        var claude = new OpcoesDoClaude();
        var raciocinio = false;
        string? pergunta = null;
        string? requisicao = null;
        string? busca = null;
        string? norma = null;
        var indexar = false;
        var medirBusca = false;
        var ajuda = false;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--modelo":
                    claude = claude with { Modelo = Valor(args, ref i) };
                    break;
                case "--esforco":
                    var nivel = Valor(args, ref i);
                    claude = claude with
                    {
                        Esforco = Esforcos.TryGetValue(nivel, out var esforco)
                            ? esforco
                            : throw new ArgumentException($"Esforço \"{nivel}\" não existe. Use low, medium, high, xhigh ou max."),
                    };
                    break;
                case "--raciocinio":
                    raciocinio = true;
                    break;
                case "--pergunta":
                    pergunta = Valor(args, ref i);
                    break;
                case "--requisicao":
                    requisicao = Valor(args, ref i);
                    break;
                case "--busca":
                    busca = Valor(args, ref i);
                    break;
                case "--norma":
                    norma = Valor(args, ref i);
                    break;
                case "--indexar":
                    indexar = true;
                    break;
                case "--medir-busca":
                    medirBusca = true;
                    break;
                case "--ajuda" or "-h" or "--help":
                    ajuda = true;
                    break;
                default:
                    throw new ArgumentException($"Opção \"{args[i]}\" não existe. Veja --ajuda.");
            }
        }

        return new Argumentos(claude, raciocinio, pergunta, ajuda, requisicao, busca, norma, indexar, medirBusca);
    }

    private static string Valor(IReadOnlyList<string> args, ref int i)
    {
        if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1]))
        {
            throw new ArgumentException($"A opção {args[i]} precisa de um valor.");
        }

        i++;

        return args[i];
    }
}
