using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>
/// O caso de uso da Parte 2: lê o texto livre de uma requisição e devolve os
/// dados conferidos, ou o que falta perguntar. O modelo faz a leitura (entender
/// "dois ternos de estiva amanhã cedo"); o código faz a conferência.
/// </summary>
public sealed class LeitorDeRequisicao(
    IModeloDeLinguagem modelo,
    TabelaDePrecos precos,
    TimeProvider relogio,
    string instrucoes)
{
    /// <summary>
    /// Quando a saída não cumpre o esquema, a API cobra e devolve nada que preste.
    /// Pedir de novo costuma resolver; mais de duas vezes, o problema é outro.
    /// </summary>
    public const int TentativasNoMaximo = 2;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly JsonObject Esquema = EsquemaDaRequisicao.Criar();

    /// <exception cref="FalhaDoModelo">A API não respondeu.</exception>
    public async Task<LeituraDaRequisicao> Ler(string texto, CancellationToken cancelamento = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);

        var agora = relogio.GetUtcNow();
        var pedido = new PedidoEmJson(instrucoes, MontarMensagem(texto, agora), Esquema);
        var cronometro = new Cronometro(relogio);
        var uso = UsoDeTokens.Zero;
        decimal? custo = 0m;
        string? modeloQueRespondeu = null;

        cronometro.Iniciar();

        for (var tentativa = 1; tentativa <= TentativasNoMaximo; tentativa++)
        {
            var resposta = await modelo.ResponderEmJson(pedido, cancelamento);
            uso += resposta.Uso;
            custo = Somar(custo, precos.Custo(resposta.ModeloQueRespondeu, resposta.Uso));
            modeloQueRespondeu = resposta.ModeloQueRespondeu;

            LeituraDaRequisicao Resultado(SituacaoDaLeitura situacao, RequisicaoLida? requisicao = null) =>
                new(situacao, requisicao, tentativa, uso, custo, cronometro.Parar(uso.Saida).Total, modeloQueRespondeu);

            switch (resposta.Motivo)
            {
                case MotivoDeParada.Recusou:
                    return Resultado(SituacaoDaLeitura.Recusada);

                case MotivoDeParada.LimiteDeTokens:
                    return Resultado(SituacaoDaLeitura.Cortada);

                case MotivoDeParada.Terminou when resposta.Json is { } json && TentarLer(json) is { } rascunho:
                    return Resultado(SituacaoDaLeitura.Lida, ValidadorDeRequisicao.Validar(rascunho, texto, agora));

                default:
                    // Esquema não cumprido, JSON que não se lê, motivo desconhecido: joga fora e tenta de novo.
                    if (tentativa == TentativasNoMaximo)
                    {
                        return Resultado(SituacaoDaLeitura.NaoLida);
                    }

                    break;
            }
        }

        throw new InvalidOperationException("O laço sempre devolve antes de acabar.");
    }

    /// <summary>
    /// A mensagem do pedido: o que muda a cada vez. A data de referência vem aqui,
    /// e não nas instruções, para as instruções ficarem iguais e irem para o cache
    /// (ADR-0003). O texto do operador vai entre marcas, separado do resto (ADR-0009).
    /// </summary>
    public static string MontarMensagem(string texto, DateTimeOffset agora)
    {
        var local = TimeZoneInfo.ConvertTime(agora, Periodo.FusoDoPorto);
        var referencia = local.ToString("dddd, dd/MM/yyyy, HH:mm", Br);

        return $"""
            Data de referência, no horário de Brasília: {referencia}.

            <requisicao>
            {texto.Trim()}
            </requisicao>
            """;
    }

    private static RascunhoDeRequisicao? TentarLer(string json)
    {
        try
        {
            return RascunhoDeRequisicao.Ler(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static decimal? Somar(decimal? total, decimal? parcela) => total is null || parcela is null ? null : total + parcela;
}

public enum SituacaoDaLeitura
{
    /// <summary>O modelo leu; a requisição pode estar pronta ou com pendências.</summary>
    Lida,

    /// <summary>O modelo recusou ler o texto.</summary>
    Recusada,

    /// <summary>A resposta bateu no limite de tokens.</summary>
    Cortada,

    /// <summary>Nenhuma tentativa devolveu um JSON que preste.</summary>
    NaoLida,
}

/// <summary>O resultado de uma leitura, com o que custou somando todas as tentativas.</summary>
public sealed record LeituraDaRequisicao(
    SituacaoDaLeitura Situacao,
    RequisicaoLida? Requisicao,
    int Tentativas,
    UsoDeTokens Uso,
    decimal? Custo,
    TimeSpan Tempo,
    string? ModeloQueRespondeu);
