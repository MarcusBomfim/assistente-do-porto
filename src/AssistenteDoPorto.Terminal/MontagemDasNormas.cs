using System.Net.Sockets;
using AssistenteDoPorto.Embeddings;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Normas;
using AssistenteDoPorto.Postgres;
using Npgsql;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// Monta as peças da Parte 3: o modelo de embeddings da pasta modelos/ e o
/// índice no Postgres do compose.yaml. Onde ficam, cada um pode mudar por
/// variável de ambiente.
/// </summary>
internal sealed class MontagemDasNormas : IAsyncDisposable
{
    /// <summary>O banco do compose.yaml. A senha é de desenvolvimento, só da máquina de quem estuda.</summary>
    public const string BancoLocal = "Host=127.0.0.1;Port=5433;Username=porto;Password=porto-local;Database=normas";

    private const string Indexar = "dotnet run --project src/AssistenteDoPorto.Terminal -- --indexar";

    private MontagemDasNormas(GeradorE5? gerador, IndicePostgres indice, string? problemaDoModelo)
    {
        Gerador = gerador;
        Indice = indice;
        ProblemaDoModelo = problemaDoModelo;
    }

    public GeradorE5? Gerador { get; }

    public IndicePostgres Indice { get; }

    /// <summary>Por que não dá para usar as normas, quando o modelo de embeddings não está na máquina.</summary>
    public string? ProblemaDoModelo { get; }

    public static MontagemDasNormas Abrir()
    {
        GeradorE5? gerador = null;
        string? problema = null;

        try
        {
            gerador = new GeradorE5(PastaDoModelo());
        }
        catch (FileNotFoundException erro)
        {
            problema = erro.Message;
        }

        var conexao = Environment.GetEnvironmentVariable("ASSISTENTE_BANCO") is { Length: > 0 } variavel ? variavel : BancoLocal;
        return new MontagemDasNormas(gerador, IndicePostgres.Abrir(conexao), problema);
    }

    /// <summary>As peças que a sessão usa, ou nulo se o modelo de embeddings não está aqui.</summary>
    public NormasDaSessao? ParaASessao(IModeloDeLinguagem modelo, TabelaDePrecos precos, TimeProvider relogio)
    {
        if (Gerador is null)
        {
            return null;
        }

        var busca = new BuscaNasNormas(Gerador, Indice, relogio);
        var consulta = new ConsultaAsNormas(busca, modelo, precos, relogio, Instrucoes.DaConsulta);
        var indexador = new Indexador(Gerador, Indice, relogio);

        return new NormasDaSessao(busca, consulta, async cancelamento =>
        {
            try
            {
                return await indexador.EstaEmDia(FontesDasNormas.Trechos, cancelamento)
                    ? null
                    : $"O índice das normas está vazio ou é de outra versão das normas. Rode: {Indexar}";
            }
            catch (Exception erro) when (erro is NpgsqlException or SocketException or TimeoutException)
            {
                return $"O banco das normas não respondeu ({erro.Message}). Suba com: docker compose up -d";
            }
        });
    }

    /// <summary>
    /// A pasta do modelo: a da variável ASSISTENTE_MODELO_EMBEDDINGS, ou a
    /// modelos/multilingual-e5-small mais perto, subindo a partir de onde o
    /// programa roda (assim funciona com dotnet run da raiz ou de bin/).
    /// </summary>
    public static string PastaDoModelo()
    {
        if (Environment.GetEnvironmentVariable("ASSISTENTE_MODELO_EMBEDDINGS") is { Length: > 0 } variavel)
        {
            return variavel;
        }

        foreach (var inicio in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var pasta = new DirectoryInfo(inicio); pasta is not null; pasta = pasta.Parent)
            {
                var candidata = Path.Combine(pasta.FullName, "modelos", "multilingual-e5-small");
                if (Directory.Exists(candidata))
                {
                    return candidata;
                }
            }
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "modelos", "multilingual-e5-small");
    }

    public async ValueTask DisposeAsync()
    {
        Gerador?.Dispose();
        await Indice.DisposeAsync();
    }
}
