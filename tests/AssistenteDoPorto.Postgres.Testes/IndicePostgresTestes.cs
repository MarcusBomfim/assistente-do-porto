using AssistenteDoPorto.Embeddings;
using AssistenteDoPorto.Nucleo.Normas;
using AssistenteDoPorto.Testes;
using Npgsql;

namespace AssistenteDoPorto.Postgres.Testes;

/// <summary>
/// O índice no Postgres do compose.yaml, num banco só dos testes (o índice de
/// verdade, no banco normas, fica intacto). Sem o banco, os testes são pulados; no CI, falham.
/// </summary>
// As duas classes usam o mesmo banco normas_testes: na mesma coleção, o xUnit roda uma de cada vez.
[Collection("banco de testes")]
public sealed class IndicePostgresTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static Trecho Novo(string id, string texto) => new(id, "NR-29", $"item {id}", "", texto);

    /// <summary>Vetores feitos à mão, com 3 dimensões: dá para ver a conta do cosseno de cabeça.</summary>
    private static TrechoIndexado ComVetor(Trecho trecho, params float[] vetor) => new(trecho, vetor);

    internal static async Task<IndicePostgres> Abrir()
    {
        var conexao = Recursos.ConexaoDeTestes;
        var construtor = new NpgsqlConnectionStringBuilder(conexao);
        var nome = construtor.Database!;
        construtor.Database = "postgres";

        try
        {
            await using var manutencao = new NpgsqlConnection(construtor.ConnectionString);
            await manutencao.OpenAsync(Cancelamento);
            await using var existe = new NpgsqlCommand("select 1 from pg_database where datname = $1", manutencao) { Parameters = { new() { Value = nome } } };
            if (await existe.ExecuteScalarAsync(Cancelamento) is null)
            {
                await using var criar = new NpgsqlCommand($"create database \"{nome}\"", manutencao);
                await criar.ExecuteNonQueryAsync(Cancelamento);
            }
        }
        catch (NpgsqlException erro)
        {
            Recursos.Exigir(false, $"O Postgres não respondeu ({erro.Message}). Suba com: docker compose up -d");
        }

        return IndicePostgres.Abrir(conexao);
    }

    [Fact]
    public async Task Num_banco_sem_indice_a_versao_e_nula()
    {
        await using var indice = await Abrir();
        await using (var limpar = NpgsqlDataSource.Create(Recursos.ConexaoDeTestes))
        {
            await limpar.CreateCommand("drop table if exists indice; drop table if exists trechos").ExecuteNonQueryAsync(Cancelamento);
        }

        Assert.Null(await indice.Versao(Cancelamento));
    }

    [Fact]
    public async Task Substituir_troca_os_trechos_e_a_versao_juntos()
    {
        await using var indice = await Abrir();
        await indice.Substituir([ComVetor(Novo("a", "velho"), 1, 0, 0)], "v1", Cancelamento);

        await indice.Substituir([ComVetor(Novo("b", "novo"), 1, 0, 0)], "v2", Cancelamento);

        Assert.Equal("v2", await indice.Versao(Cancelamento));
        Assert.Equal(["b"], (await indice.PorSentido([1, 0, 0], 10, Cancelamento)).Select(a => a.Trecho.Id));
    }

    [Fact]
    public async Task Por_sentido_vem_do_mais_parecido_e_os_pontos_sao_o_cosseno()
    {
        await using var indice = await Abrir();
        await indice.Substituir(
            [ComVetor(Novo("longe", "x"), 0, 1, 0), ComVetor(Novo("perto", "y"), 1, 1, 0), ComVetor(Novo("igual", "z"), 1, 0, 0)],
            "v1",
            Cancelamento);

        var achados = await indice.PorSentido([1, 0, 0], 2, Cancelamento);

        Assert.Equal(["igual", "perto"], achados.Select(a => a.Trecho.Id));
        Assert.Equal(1, achados[0].Pontos, 5);
        Assert.Equal(Math.Sqrt(0.5), achados[1].Pontos, 5);
    }

    [Fact]
    public async Task Por_palavras_acha_sem_acento_e_pelo_radical()
    {
        await using var indice = await Abrir();
        await indice.Substituir(
            [
                ComVetor(Novo("a", "O vigia de portaló deve dispor de assento."), 1, 0, 0),
                ComVetor(Novo("b", "Os estivadores usam capacete."), 1, 0, 0),
                ComVetor(Novo("c", "Iluminação dos porões."), 1, 0, 0),
            ],
            "v1",
            Cancelamento);

        Assert.Equal(["a"], (await indice.PorPalavras("portalo", 10, Cancelamento)).Select(a => a.Trecho.Id));
        Assert.Equal(["b"], (await indice.PorPalavras("estivador", 10, Cancelamento)).Select(a => a.Trecho.Id));
    }

    [Fact]
    public async Task Por_palavras_basta_uma_em_comum_e_quem_tem_mais_vem_antes()
    {
        await using var indice = await Abrir();
        await indice.Substituir(
            [
                ComVetor(Novo("um", "O vigia descansa."), 1, 0, 0),
                ComVetor(Novo("dois", "O vigia de portaló descansa no assento."), 1, 0, 0),
                ComVetor(Novo("nada", "Iluminação dos porões."), 1, 0, 0),
            ],
            "v1",
            Cancelamento);

        var achados = await indice.PorPalavras("o vigia tem assento?", 10, Cancelamento);

        Assert.Equal(["dois", "um"], achados.Select(a => a.Trecho.Id));
    }

    [Fact]
    public async Task Pela_referencia_vem_todas_as_partes_na_ordem_pedida()
    {
        await using var indice = await Abrir();
        await indice.Substituir(
            [ComVetor(Novo("x#1", "um"), 1, 0, 0), ComVetor(Novo("x#2", "dois"), 1, 0, 0), ComVetor(Novo("y", "três"), 1, 0, 0), ComVetor(Novo("xz", "outro"), 1, 0, 0)],
            "v1",
            Cancelamento);

        var trechos = await indice.PorReferencia(["y", "x"], Cancelamento);

        Assert.Equal(["y", "x#1", "x#2"], trechos.Select(t => t.Id));
    }
}

/// <summary>
/// A busca inteira, com o modelo e o banco de verdade, nas 18 perguntas de
/// referência. É uma trava: se uma mudança no corte, no modelo ou na fusão
/// piorar a busca, este teste cai. Os números estão em docs/estudo/parte-3.
/// </summary>
[Collection("banco de testes")]
public sealed class BuscaDeVerdadeTestes
{
    [Fact]
    public async Task A_busca_completa_acha_o_trecho_certo_entre_os_seis_primeiros_quase_sempre()
    {
        var cancelamento = TestContext.Current.CancellationToken;
        using var gerador = new GeradorE5(Recursos.ExigirModelo());
        await using var indice = await IndicePostgresTestes.Abrir();
        await new Indexador(gerador, indice, TimeProvider.System).Indexar(FontesDasNormas.Trechos, cancelamento: cancelamento);
        var medidor = new MedidorDaBusca(new BuscaNasNormas(gerador, indice, TimeProvider.System));

        var completa = await medidor.Medir(PerguntaDeReferencia.Todas, ModoDeBusca.Completa, cancelamento);
        var palavras = await medidor.Medir(PerguntaDeReferencia.Todas, ModoDeBusca.Palavras, cancelamento);

        Assert.True(completa.AcertosAte(6) >= 0.85, $"Até 6º: {completa.AcertosAte(6):P0}.");
        Assert.True(completa.PosicaoReciprocaMedia >= 0.6, $"MRR: {completa.PosicaoReciprocaMedia:0.00}.");
        // A fusão precisa ganhar da busca só por palavras; senão, não serve para nada.
        Assert.True(completa.PosicaoReciprocaMedia > palavras.PosicaoReciprocaMedia);
        Assert.Equal(0, gerador.TextosCortados);
    }
}
