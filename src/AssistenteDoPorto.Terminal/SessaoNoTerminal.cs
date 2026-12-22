using System.Globalization;
using AssistenteDoPorto.Nucleo;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// A conversa no terminal: lê a pergunta, mostra a resposta chegando aos poucos
/// e, no fim de cada uma, o tempo, os tokens e o custo. Recebe a entrada e a
/// saída de fora, para o teste poder conversar com ela sem um terminal de verdade.
/// </summary>
internal sealed class SessaoNoTerminal(
    Assistente assistente,
    TextReader entrada,
    TextWriter saida,
    string modeloPedido,
    string esforco)
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private readonly Lock _trava = new();
    private CancellationTokenSource? _respostaAtual;

    /// <summary>Interrompe a resposta que está chegando. Falso se nenhuma está.</summary>
    public bool InterromperResposta()
    {
        lock (_trava)
        {
            if (_respostaAtual is null)
            {
                return false;
            }

            _respostaAtual.Cancel();

            return true;
        }
    }

    public async Task Conversar()
    {
        saida.WriteLine($"Assistente do Porto. Modelo: {modeloPedido}, esforço {esforco}.");
        saida.WriteLine("Pergunte em português. Ctrl+C interrompe a resposta.");
        saida.WriteLine("Comandos: /nova começa outra conversa, /raciocinio mostra ou esconde o raciocínio, /custo mostra o gasto, /sair fecha.");

        while (true)
        {
            saida.WriteLine();
            saida.Write("Você: ");
            var linha = await entrada.ReadLineAsync();

            if (linha is null || linha.Trim() is "/sair")
            {
                MostrarCusto();

                return;
            }

            switch (linha.Trim())
            {
                case "":
                    continue;
                case "/nova":
                    assistente.Recomecar();
                    saida.WriteLine("Conversa nova. O que foi dito antes não vai mais junto.");
                    continue;
                case "/raciocinio":
                    assistente.MostrarRaciocinio = !assistente.MostrarRaciocinio;
                    saida.WriteLine(assistente.MostrarRaciocinio
                        ? "Agora o resumo do raciocínio aparece antes da resposta."
                        : "O raciocínio não aparece mais. O modelo continua pensando, e os tokens continuam contando.");
                    continue;
                case "/custo":
                    MostrarCusto();
                    continue;
                default:
                    await Responder(linha);
                    break;
            }
        }
    }

    /// <summary>Responde uma pergunta. Verdadeiro se a resposta veio.</summary>
    public async Task<bool> Responder(string pergunta)
    {
        using var cancelamento = new CancellationTokenSource();

        lock (_trava)
        {
            _respostaAtual = cancelamento;
        }

        var emRaciocinio = false;

        try
        {
            saida.WriteLine();

            await foreach (var evento in assistente.Perguntar(pergunta, cancelamento.Token))
            {
                switch (evento)
                {
                    case TrechoDeRaciocinio trecho:
                        if (!emRaciocinio)
                        {
                            saida.Write("[raciocínio] ");
                            emRaciocinio = true;
                        }

                        saida.Write(trecho.Texto);
                        break;

                    case TrechoDeTexto trecho:
                        if (emRaciocinio)
                        {
                            saida.WriteLine();
                            saida.WriteLine();
                            emRaciocinio = false;
                        }

                        saida.Write(trecho.Texto);
                        break;

                    case RespostaMedida medida:
                        return Concluir(medida);
                }
            }

            return false;
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            saida.WriteLine();
            saida.WriteLine("[Resposta interrompida. A pergunta saiu da conversa.]");

            return false;
        }
        catch (FalhaDoModelo falha)
        {
            saida.WriteLine();
            saida.WriteLine($"Não deu para responder. {falha.Message}");

            return false;
        }
        finally
        {
            lock (_trava)
            {
                _respostaAtual = null;
            }
        }
    }

    private bool Concluir(RespostaMedida medida)
    {
        var resposta = medida.Resposta;
        saida.WriteLine();

        switch (resposta.Motivo)
        {
            case MotivoDeParada.Recusou:
                saida.WriteLine("O modelo recusou responder. A pergunta saiu da conversa.");

                if (resposta.ExplicacaoDaRecusa is { Length: > 0 } explicacao)
                {
                    saida.WriteLine($"Motivo dado: {explicacao}");
                }

                break;
            case MotivoDeParada.LimiteDeTokens:
                saida.WriteLine("[A resposta foi cortada: chegou no limite de tokens.]");
                break;
        }

        if (!resposta.ModeloQueRespondeu.Equals(modeloPedido, StringComparison.Ordinal))
        {
            saida.WriteLine($"[Quem respondeu foi o modelo de reserva: {resposta.ModeloQueRespondeu}.]");
        }

        saida.WriteLine();
        saida.WriteLine(Medidas(medida, assistente.Sessao));

        return resposta.Motivo is not MotivoDeParada.Recusou;
    }

    internal static string Medidas(RespostaMedida medida, ResumoDaSessao sessao)
    {
        var m = medida.Medicao;
        var uso = medida.Resposta.Uso;
        var tempo = m.AtePrimeiroTexto is { } primeiro
            ? string.Format(Br, "{0:0.0} s até a primeira palavra, {1:0.0} s no total", primeiro.TotalSeconds, m.Total.TotalSeconds)
            : string.Format(Br, "{0:0.0} s no total, sem texto", m.Total.TotalSeconds);
        var tokens = string.Format(Br, "{0:N0} tokens de entrada, {1:N0} de saída", uso.EntradaTotal, uso.Saida);
        var custo = medida.Custo is { } valor
            ? string.Format(Br, "US$ {0:0.0000}; na sessão, US$ {1:0.0000}", valor, sessao.Custo)
            : "custo desconhecido: o modelo não está na tabela de preços";

        return $"[{tempo}. {tokens}. {custo}.]";
    }

    private void MostrarCusto()
    {
        var s = assistente.Sessao;
        saida.WriteLine(string.Format(
            Br,
            "Sessão: {0} pedido(s), {1:N0} tokens de entrada e {2:N0} de saída, US$ {3:0.0000}{4}. Preços conferidos em {5}.",
            s.Pedidos,
            s.Uso.EntradaTotal,
            s.Uso.Saida,
            s.Custo,
            s.CustoConhecido ? "" : " (sem contar modelos fora da tabela)",
            TabelaDePrecos.ConferidaEm));
    }
}
