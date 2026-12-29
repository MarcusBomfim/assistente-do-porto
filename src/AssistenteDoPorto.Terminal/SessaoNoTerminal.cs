using System.Globalization;
using System.Text.Json;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Normas;
using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// A conversa no terminal: lê a pergunta, mostra a resposta chegando aos poucos
/// e, no fim de cada uma, o tempo, os tokens e o custo. Recebe a entrada e a
/// saída de fora, para o teste poder conversar com ela sem um terminal de verdade.
/// </summary>
internal sealed class SessaoNoTerminal(
    Assistente assistente,
    LeitorDeRequisicao leitor,
    TextReader entrada,
    TextWriter saida,
    string modeloPedido,
    string esforco,
    NormasDaSessao? normas = null,
    string? semNormas = null)
{
    /// <summary>Quantos trechos o /busca mostra: os mesmos que o /norma manda para o modelo.</summary>
    private const int TrechosNaBusca = 6;

    private bool _normasConferidas;

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private readonly Lock _trava = new();
    // Para ler na tela: sem escapar acento e aspas. Para a API tanto faz, os dois são JSON válido.
    private static readonly JsonSerializerOptions Indentado = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private CancellationTokenSource? _respostaAtual;
    private ResumoDaSessao _gastoDasRequisicoes = ResumoDaSessao.Vazio;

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
        saida.WriteLine("Parte 2: /requisicao lê um pedido de mão de obra escrito do seu jeito, /esquema mostra o esquema JSON que o modelo segue.");
        saida.WriteLine("Parte 3: /busca <texto> mostra o que a busca acha nas normas (de graça), /norma <pergunta> responde com base nas normas e cita as fontes.");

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

            if (await Comando(linha, "/busca", "Buscar nas normas: ") is { } busca)
            {
                await Buscar(busca);
                continue;
            }

            if (await Comando(linha, "/norma", "Pergunta sobre as normas: ") is { } consulta)
            {
                await ConsultarNormas(consulta);
                continue;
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
                case "/esquema":
                    saida.WriteLine(EsquemaDaRequisicao.Criar().ToJsonString(Indentado));
                    continue;
                case "/requisicao":
                    saida.Write("Requisição: ");
                    var pedido = await entrada.ReadLineAsync();

                    if (!string.IsNullOrWhiteSpace(pedido))
                    {
                        await LerRequisicao(pedido);
                    }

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

    /// <summary>
    /// Lê uma requisição e, enquanto faltar alguma coisa, deixa o operador
    /// completar. O complemento vai junto do texto original, e a leitura começa
    /// de novo: o modelo não guarda nada entre uma leitura e outra.
    /// </summary>
    /// <returns>A última leitura, ou nulo se a API falhou.</returns>
    public async Task<LeituraDaRequisicao?> LerRequisicao(string texto)
    {
        while (true)
        {
            saida.WriteLine("[Lendo a requisição...]");
            LeituraDaRequisicao leitura;

            try
            {
                leitura = await leitor.Ler(texto);
            }
            catch (FalhaDoModelo falha)
            {
                saida.WriteLine($"Não deu para ler. {falha.Message}");

                return null;
            }

            _gastoDasRequisicoes = _gastoDasRequisicoes.Somar(leitura.Uso, leitura.Custo);
            saida.WriteLine();

            switch (leitura.Situacao)
            {
                case SituacaoDaLeitura.Lida:
                    saida.WriteLine(ApresentacaoDaRequisicao.Escrever(leitura.Requisicao!));
                    break;
                case SituacaoDaLeitura.Recusada:
                    saida.WriteLine("O modelo recusou ler esta requisição.");
                    break;
                case SituacaoDaLeitura.Cortada:
                    saida.WriteLine("A leitura foi cortada no limite de tokens. Tente um texto mais curto.");
                    break;
                case SituacaoDaLeitura.NaoLida:
                    saida.WriteLine($"Em {leitura.Tentativas} tentativas o modelo não devolveu um JSON que siga o esquema. Escreva de outro jeito.");
                    break;
            }

            saida.WriteLine();
            saida.WriteLine(MedidasDaLeitura(leitura));

            if (leitura.Requisicao is not { Pronta: false })
            {
                return leitura;
            }

            saida.WriteLine();
            saida.Write("Complete (Enter vazio deixa assim): ");
            var complemento = await entrada.ReadLineAsync();

            if (string.IsNullOrWhiteSpace(complemento))
            {
                return leitura;
            }

            texto = $"{texto.Trim()}\n{complemento.Trim()}";
        }
    }

    /// <summary>
    /// Mostra o que a busca acha, sem chamar o Claude: dá para estudar a busca
    /// de graça, e ver por que a resposta disse o que disse.
    /// </summary>
    public async Task<bool> Buscar(string texto)
    {
        if (await NormasProntas() is not { } prontas)
        {
            return false;
        }

        var resultado = await prontas.Busca.Buscar(texto, TrechosNaBusca);
        saida.WriteLine();
        saida.WriteLine(ApresentacaoDasNormas.Busca(resultado));

        return true;
    }

    /// <summary>Responde com base nas normas, com as marcas [1] no texto e as fontes no fim. Verdadeiro se a resposta veio.</summary>
    public async Task<bool> ConsultarNormas(string pergunta)
    {
        if (await NormasProntas() is not { } prontas)
        {
            return false;
        }

        using var cancelamento = new CancellationTokenSource();

        lock (_trava)
        {
            _respostaAtual = cancelamento;
        }

        try
        {
            saida.WriteLine();
            saida.WriteLine("[Buscando nas normas...]");

            await foreach (var evento in prontas.Consulta.Perguntar(pergunta, cancelamento.Token))
            {
                switch (evento)
                {
                    case BuscaFeita busca:
                        saida.WriteLine(ApresentacaoDasNormas.TrechosEnviados(busca.Resultado));
                        saida.WriteLine();
                        break;

                    case TrechoDeTexto trecho:
                        saida.Write(trecho.Texto);
                        break;

                    case MarcaDeCitacao marca:
                        saida.Write(ApresentacaoDasNormas.Marca(marca));
                        break;

                    case RespostaDaConsulta resposta:
                        return ConcluirConsulta(resposta);
                }
            }

            return false;
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            saida.WriteLine();
            saida.WriteLine("[Resposta interrompida.]");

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

    private bool ConcluirConsulta(RespostaDaConsulta consulta)
    {
        var resposta = consulta.Resposta;
        saida.WriteLine();

        switch (resposta.Motivo)
        {
            case MotivoDeParada.Recusou:
                saida.WriteLine("O modelo recusou responder.");
                if (resposta.ExplicacaoDaRecusa is { Length: > 0 } explicacao)
                {
                    saida.WriteLine($"Motivo dado: {explicacao}");
                }

                break;
            case MotivoDeParada.LimiteDeTokens:
                saida.WriteLine("[A resposta foi cortada: chegou no limite de tokens.]");
                break;
        }

        if (ApresentacaoDasNormas.Fontes(consulta) is { Length: > 0 } fontes)
        {
            saida.WriteLine();
            saida.WriteLine(fontes);
        }

        if (!resposta.ModeloQueRespondeu.Equals(modeloPedido, StringComparison.Ordinal))
        {
            saida.WriteLine($"[Quem respondeu foi o modelo de reserva: {resposta.ModeloQueRespondeu}.]");
        }

        saida.WriteLine();
        saida.WriteLine(Medidas(new RespostaMedida(resposta, consulta.Medicao, consulta.Custo), GastoDaSessao()));

        return resposta.Motivo is not MotivoDeParada.Recusou;
    }

    /// <summary>As normas, se o índice está pronto; senão, diz o que falta e devolve nulo.</summary>
    private async Task<NormasDaSessao?> NormasProntas()
    {
        if (normas is null)
        {
            saida.WriteLine(semNormas ?? "As normas não estão disponíveis nesta sessão.");
            return null;
        }

        if (!_normasConferidas)
        {
            if (await normas.Problema(CancellationToken.None) is { } problema)
            {
                saida.WriteLine(problema);
                return null;
            }

            _normasConferidas = true;
        }

        return normas;
    }

    /// <summary>"/busca texto" devolve o texto; "/busca" sozinho pergunta. Nulo se a linha não é este comando.</summary>
    private async Task<string?> Comando(string linha, string comando, string rotulo)
    {
        var limpa = linha.Trim();

        if (!limpa.StartsWith(comando, StringComparison.Ordinal) || (limpa.Length > comando.Length && limpa[comando.Length] != ' '))
        {
            return null;
        }

        var texto = limpa[comando.Length..].Trim();

        if (texto.Length == 0)
        {
            saida.Write(rotulo);
            texto = (await entrada.ReadLineAsync())?.Trim() ?? "";
        }

        return texto.Length > 0 ? texto : null;
    }

    private ResumoDaSessao GastoDaSessao() =>
        assistente.Sessao.Juntar(_gastoDasRequisicoes).Juntar(normas?.Consulta.Sessao ?? ResumoDaSessao.Vazio);

    internal static string MedidasDaLeitura(LeituraDaRequisicao leitura)
    {
        var custo = leitura.Custo is { } valor
            ? string.Format(Br, "US$ {0:0.0000}", valor)
            : "custo desconhecido";

        return string.Format(
            Br,
            "[{0:0.0} s, {1} tentativa(s). {2:N0} tokens de entrada, {3:N0} de saída. {4}.]",
            leitura.Tempo.TotalSeconds,
            leitura.Tentativas,
            leitura.Uso.EntradaTotal,
            leitura.Uso.Saida,
            custo);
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
        saida.WriteLine(Medidas(medida, GastoDaSessao()));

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
        var s = GastoDaSessao();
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
