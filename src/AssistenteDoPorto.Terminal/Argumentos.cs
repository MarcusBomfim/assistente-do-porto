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
/// <param name="Avaliacao">Com ela, o programa faz um dos comandos da avaliação (Parte 4) e fecha.</param>
internal sealed record Argumentos(
    OpcoesDoClaude Claude,
    bool MostrarRaciocinio,
    string? Pergunta,
    bool Ajuda,
    string? Requisicao = null,
    string? Busca = null,
    string? Norma = null,
    bool Indexar = false,
    bool MedirBusca = false,
    OpcoesDaAvaliacao? Avaliacao = null)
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

        Avaliação (Parte 4). Nada que custa roda sem --confirmar: sem ele, o programa mostra o plano.
          --avaliar              responde os casos com --norma e dá as notas
          --calibrar-juiz        põe o juiz para julgar os exemplos rotulados à mão
          --relatorio            mostra as notas das rodadas já feitas (sem custo)
          --comparar <a> <b>     compara duas variantes caso a caso (sem custo)
          --casos                lista os casos de avaliação (sem custo)
          --confirmar            faz de verdade o que o plano mostrou, e paga
          --variante <nome>      baseline, v1, v2... (padrão: baseline)
          --conjunto <qual>      ajuste, conferencia ou todos (padrão: ajuste ao avaliar e comparar)
          --repeticoes <n>       quantas vezes cada caso (padrão: 1)
          --limite <n>           só n casos, um de cada tipo por vez: o piloto que mede o custo
          --paralelos <n>        quantos casos ao mesmo tempo (padrão: 4)
          --modelo-juiz <id>     o modelo do juiz (padrão: claude-sonnet-5-6)
          --pasta <caminho>      onde ficam as rodadas (padrão: .claude/hillclimb/norma)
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
        ComandoDaAvaliacao? comando = null;
        var avaliacao = new OpcoesDaAvaliacao(ComandoDaAvaliacao.Avaliar);
        var opcaoDaAvaliacao = (string?)null;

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
                case "--avaliar" or "--relatorio" or "--calibrar-juiz" or "--casos" or "--comparar":
                    if (comando is not null)
                    {
                        throw new ArgumentException($"Use um comando da avaliação por vez: {args[i]} veio junto de outro.");
                    }

                    comando = args[i] switch
                    {
                        "--avaliar" => ComandoDaAvaliacao.Avaliar,
                        "--relatorio" => ComandoDaAvaliacao.Relatorio,
                        "--calibrar-juiz" => ComandoDaAvaliacao.CalibrarJuiz,
                        "--casos" => ComandoDaAvaliacao.Casos,
                        _ => ComandoDaAvaliacao.Comparar,
                    };

                    if (comando == ComandoDaAvaliacao.Comparar)
                    {
                        var antes = Valor(args, ref i);
                        avaliacao = avaliacao with { Variantes = (antes, Valor(args, ref i)) };
                    }

                    break;
                case "--confirmar":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Confirmar = true };
                    break;
                case "--variante":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Variante = Valor(args, ref i) };
                    break;
                case "--conjunto":
                    opcaoDaAvaliacao = args[i];
                    var conjunto = Valor(args, ref i);
                    avaliacao = avaliacao with
                    {
                        Escopo = conjunto.ToLowerInvariant() switch
                        {
                            "ajuste" => EscopoDosCasos.Ajuste,
                            "conferencia" or "conferência" => EscopoDosCasos.Conferencia,
                            "todos" => EscopoDosCasos.Todos,
                            _ => throw new ArgumentException($"Conjunto \"{conjunto}\" não existe. Use ajuste, conferencia ou todos."),
                        },
                    };
                    break;
                case "--repeticoes":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Repeticoes = Numero(args, ref i, 1, 10) };
                    break;
                case "--limite":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Limite = Numero(args, ref i, 1, 1_000) };
                    break;
                case "--paralelos":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Paralelos = Numero(args, ref i, 1, 16) };
                    break;
                case "--modelo-juiz":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { ModeloDoJuiz = Valor(args, ref i) };
                    break;
                case "--pasta":
                    opcaoDaAvaliacao = args[i];
                    avaliacao = avaliacao with { Pasta = Valor(args, ref i) };
                    break;
                case "--ajuda" or "-h" or "--help":
                    ajuda = true;
                    break;
                default:
                    throw new ArgumentException($"Opção \"{args[i]}\" não existe. Veja --ajuda.");
            }
        }

        if (comando is null && opcaoDaAvaliacao is not null)
        {
            throw new ArgumentException($"A opção {opcaoDaAvaliacao} é da avaliação: use junto de --avaliar, --calibrar-juiz, --relatorio, --comparar ou --casos.");
        }

        return new Argumentos(
            claude, raciocinio, pergunta, ajuda, requisicao, busca, norma, indexar, medirBusca,
            comando is { } escolhido ? avaliacao with { Comando = escolhido } : null);
    }

    private static int Numero(IReadOnlyList<string> args, ref int i, int minimo, int maximo)
    {
        var opcao = args[i];
        var texto = Valor(args, ref i);

        return int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var numero)
            && numero >= minimo && numero <= maximo
            ? numero
            : throw new ArgumentException($"A opção {opcao} pede um número de {minimo} a {maximo}, e veio \"{texto}\".");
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
