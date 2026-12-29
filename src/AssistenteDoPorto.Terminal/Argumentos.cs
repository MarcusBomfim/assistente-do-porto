using Anthropic.Models.Beta.Messages;
using AssistenteDoPorto.Claude;

namespace AssistenteDoPorto.Terminal;

/// <summary>O que vem na linha de comando.</summary>
/// <param name="Pergunta">Com ela, o programa responde uma vez e fecha (bom para scripts e para comparar esforços).</param>
/// <param name="Requisicao">Com ela, o programa lê esta requisição (Parte 2) e fecha.</param>
internal sealed record Argumentos(OpcoesDoClaude Claude, bool MostrarRaciocinio, string? Pergunta, bool Ajuda, string? Requisicao = null)
{
    public const string Uso = """
        Uso: assistente-do-porto [opções]

          --modelo <id>          o modelo (padrão: claude-opus-5-6)
          --esforco <nível>      low, medium, high, xhigh ou max (padrão: medium)
          --raciocinio           mostra o resumo do raciocínio antes da resposta
          --pergunta "<texto>"   responde só esta pergunta e fecha
          --requisicao "<texto>" lê só esta requisição de mão de obra e fecha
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
                case "--ajuda" or "-h" or "--help":
                    ajuda = true;
                    break;
                default:
                    throw new ArgumentException($"Opção \"{args[i]}\" não existe. Veja --ajuda.");
            }
        }

        return new Argumentos(claude, raciocinio, pergunta, ajuda, requisicao);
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
