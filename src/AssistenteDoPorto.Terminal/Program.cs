using Anthropic;
using AssistenteDoPorto.Claude;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Normas;
using AssistenteDoPorto.Nucleo.Requisicoes;
using AssistenteDoPorto.Terminal;

// A montagem do programa: aqui, e só aqui, as peças se conhecem (ADR-0001).
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.InputEncoding = System.Text.Encoding.UTF8;

Argumentos argumentos;

try
{
    argumentos = Argumentos.Ler(args);
}
catch (ArgumentException erro)
{
    Console.Error.WriteLine(erro.Message);

    return 2;
}

if (argumentos.Ajuda)
{
    Console.WriteLine(Argumentos.Uso);

    return 0;
}

// Sem chave no código: o cliente acha a credencial sozinho, em ANTHROPIC_API_KEY
// ou no login do "ant auth login".
var cliente = new AnthropicClient();
var modelo = new ModeloClaude(cliente, argumentos.Claude);
var assistente = new Assistente(modelo, TabelaDePrecos.Oficial, TimeProvider.System, Instrucoes.DoSistema)
{
    MostrarRaciocinio = argumentos.MostrarRaciocinio,
};
var leitor = new LeitorDeRequisicao(modelo, TabelaDePrecos.Oficial, TimeProvider.System, Instrucoes.DaRequisicao);

// Parte 3: o modelo de embeddings roda aqui, o índice mora no Postgres.
await using var montagem = MontagemDasNormas.Abrir();
var normas = montagem.ParaASessao(modelo, TabelaDePrecos.Oficial, TimeProvider.System);

if (argumentos.Indexar)
{
    return await Ferramentas.Indexar(montagem);
}

if (argumentos.MedirBusca)
{
    return await Ferramentas.MedirBusca(montagem, normas);
}

// Parte 4: a avaliação. O juiz é outro ModeloClaude, com as opções do juiz.
if (argumentos.Avaliacao is { } opcoesDaAvaliacao)
{
    using var parar = new CancellationTokenSource();
    Console.CancelKeyPress += (_, evento) =>
    {
        evento.Cancel = true;
        parar.Cancel();
    };

    var avaliacao = new AvaliacaoNoTerminal(
        opcoesDaAvaliacao,
        argumentos.Claude.Modelo,
        modeloDoJuiz => new ModeloClaude(cliente, OpcoesDoClaude.DoJuiz with { Modelo = modeloDoJuiz }),
        normas,
        montagem.ProblemaDoModelo,
        Console.Out,
        Console.Error);

    return await avaliacao.Executar(parar.Token);
}

var sessao = new SessaoNoTerminal(
    assistente,
    leitor,
    Console.In,
    Console.Out,
    argumentos.Claude.Modelo,
    argumentos.Claude.Esforco.ToString().ToLowerInvariant(),
    normas,
    montagem.ProblemaDoModelo);

// Ctrl+C com uma resposta chegando só interrompe a resposta; sem resposta, fecha o programa.
Console.CancelKeyPress += (_, evento) => evento.Cancel = sessao.InterromperResposta();

if (argumentos.Busca is { } busca)
{
    return await sessao.Buscar(busca) ? 0 : 1;
}

if (argumentos.Norma is { } norma)
{
    return await sessao.ConsultarNormas(norma) ? 0 : 1;
}

if (argumentos.Requisicao is { } requisicao)
{
    return await sessao.LerRequisicao(requisicao) is { Situacao: SituacaoDaLeitura.Lida } ? 0 : 1;
}

if (argumentos.Pergunta is { } pergunta)
{
    return await sessao.Responder(pergunta) ? 0 : 1;
}

await sessao.Conversar();

return 0;
