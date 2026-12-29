using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class ValidadorDeRequisicaoTestes
{
    private static readonly DateTimeOffset Agora = RelogioDeTeste.Inicio;

    private static RequisicaoLida Validar(RascunhoDeRequisicao rascunho, string texto = Exemplos.TextoCompleto) =>
        ValidadorDeRequisicao.Validar(rascunho, texto, Agora);

    private static RascunhoDeRequisicao Completo => RascunhoDeRequisicao.Ler(Exemplos.JsonCompleto);

    private static IEnumerable<string> Campos(RequisicaoLida lida) => lida.Pendencias.Select(p => p.Campo);

    [Fact]
    public void A_requisicao_completa_sai_pronta_com_os_ternos_numerados()
    {
        var lida = Validar(Completo);

        Assert.True(lida.Pronta, string.Join(" | ", lida.Pendencias.Select(p => p.Pergunta)));
        Assert.Equal(Categoria.Estiva, lida.Categoria);
        Assert.Equal(new Periodo(new DateOnly(2026, 12, 23), Turno.Manha), lida.Periodo);
        Assert.Equal("Atlântico Sul", lida.Navio);
        Assert.Equal([1, 2], lida.Ternos.Select(t => t.Numero));
        Assert.Equal(
            [new Vaga("Estivador", 12), new Vaga("Sinaleiro", 2), new Vaga("Contramestre de terno", 2)],
            lida.VagasPorFuncao);
    }

    [Fact]
    public void O_que_falta_vira_pergunta()
    {
        var lida = Validar(RascunhoDeRequisicao.Ler(Exemplos.JsonSemDiaNemBerco), Exemplos.TextoSemDiaNemBerco);

        Assert.False(lida.Pronta);
        Assert.Equal(["berco", "dia"], Campos(lida).Order());
        Assert.Contains(lida.Pendencias, p => p.Pergunta == "Para qual dia?");
        Assert.Equal(["O texto não diz o dia."], lida.Duvidas);
    }

    [Fact]
    public void Valor_cujo_trecho_nao_esta_no_texto_e_tratado_como_inventado()
    {
        var lida = Validar(Completo with { Navio = new CampoLido<string>("Mar Azul", "navio Mar Azul") });

        var pendencia = Assert.Single(lida.Pendencias);
        Assert.Equal("navio", pendencia.Campo);
        Assert.StartsWith("Não achei \"navio Mar Azul\" no texto.", pendencia.Pergunta, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BERÇO 4")]
    [InlineData("berco 4")]
    [InlineData("berço   4")]
    [InlineData("berço 4.")]
    public void O_trecho_pode_vir_com_outra_caixa_acento_espaco_ou_pontuacao(string trecho)
    {
        var lida = Validar(Completo with { Berco = new CampoLido<string>("4", trecho) });

        Assert.True(lida.Pronta);
    }

    [Theory]
    [InlineData("")]
    [InlineData("berço 5")]
    [InlineData("cais 4")]
    public void Trecho_vazio_ou_trocado_nao_passa(string trecho)
    {
        var lida = Validar(Completo with { Berco = new CampoLido<string>("4", trecho) });

        Assert.Equal(["berco"], Campos(lida));
    }

    [Fact]
    public void Dia_que_ja_passou_pede_outro_dia()
    {
        var lida = Validar(Completo with { Dia = new CampoLido<DateOnly>(new DateOnly(2026, 12, 21), "amanhã") });

        Assert.Contains(lida.Pendencias, p => p.Pergunta == "O dia 21/12/2026 já passou. Para qual dia?");
    }

    [Fact]
    public void Periodo_de_hoje_que_ja_comecou_pede_outro_periodo()
    {
        // Agora são 14h05: a tarde de hoje começou às 13h.
        var lida = Validar(Completo with
        {
            Dia = new CampoLido<DateOnly>(new DateOnly(2026, 12, 22), "amanhã"),
            Turno = new CampoLido<Turno>(Turno.Tarde, "de manhã"),
        });

        Assert.Equal(["turno"], Campos(lida));
    }

    [Fact]
    public void A_noite_de_hoje_ainda_nao_comecou()
    {
        var lida = Validar(Completo with
        {
            Dia = new CampoLido<DateOnly>(new DateOnly(2026, 12, 22), "amanhã"),
            Turno = new CampoLido<Turno>(Turno.Noite, "de manhã"),
        });

        Assert.True(lida.Pronta);
    }

    [Fact]
    public void Dia_muito_longe_pede_confirmacao()
    {
        var lida = Validar(Completo with { Dia = new CampoLido<DateOnly>(new DateOnly(2027, 3, 1), "amanhã") });

        Assert.Contains(lida.Pendencias, p => p.Pergunta.EndsWith("É isso mesmo?", StringComparison.Ordinal));
    }

    [Fact]
    public void Funcao_fora_do_catalogo_pergunta_qual_e()
    {
        var rascunho = Completo with
        {
            Ternos = [new GrupoDeTernos(1, [new VagaLida(CatalogoDeFuncoes.Outra, "peão de convés", 4)], "2 ternos de estiva")],
        };

        var lida = Validar(rascunho);

        Assert.Contains(lida.Pendencias, p => p.Pergunta == "Não conheço a função \"peão de convés\". Qual é, entre as do catálogo?");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-3)]
    public void Quantidade_de_vagas_que_falta_ou_nao_existe_pede_o_numero(int? quantidade)
    {
        // O esquema não aceita "minimum": quantidade menor que 1 só o código pega.
        var rascunho = Completo with
        {
            Ternos = [new GrupoDeTernos(1, [new VagaLida("Estivador", "estivadores", quantidade)], "2 ternos de estiva")],
        };

        var lida = Validar(rascunho);

        Assert.Contains(lida.Pendencias, p => p.Pergunta == "Quantas vagas de estivador em cada terno?");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Quantidade_de_ternos_que_falta_pede_o_numero(int? quantidade)
    {
        var rascunho = Completo with
        {
            Ternos = [new GrupoDeTernos(quantidade, [new VagaLida("Estivador", "estivadores", 6)], "2 ternos de estiva")],
        };

        Assert.Contains(Validar(rascunho).Pendencias, p => p.Pergunta == "Quantos ternos em \"2 ternos de estiva\"?");
    }

    [Fact]
    public void Sem_ternos_pergunta_os_ternos()
    {
        var lida = Validar(Completo with { Ternos = [] });

        Assert.Contains(lida.Pendencias, p => p.Pergunta == "Quantos ternos, e quantas vagas de cada função?");
    }

    [Fact]
    public void Funcao_repetida_no_mesmo_terno_pede_o_numero_certo()
    {
        var rascunho = Completo with
        {
            Ternos =
            [
                new GrupoDeTernos(
                    1,
                    [new VagaLida("Estivador", "estivadores", 6), new VagaLida("Estivador", "estivador", 2)],
                    "2 ternos de estiva"),
            ],
        };

        Assert.Contains(Validar(rascunho).Pendencias, p => p.Pergunta.Contains("aparece duas vezes", StringComparison.Ordinal));
    }

    [Fact]
    public void Categorias_misturadas_pedem_uma_requisicao_para_cada()
    {
        var rascunho = Completo with
        {
            Ternos =
            [
                new GrupoDeTernos(
                    1,
                    [new VagaLida("Estivador", "estivadores", 6), new VagaLida("Conferente", "conferente", 1)],
                    "2 ternos de estiva"),
            ],
        };

        var lida = Validar(rascunho);

        Assert.Null(lida.Categoria);
        Assert.Contains(lida.Pendencias, p => p.Pergunta == "O pedido mistura estiva e conferência de carga. Faça uma requisição para cada categoria.");
    }

    [Fact]
    public void Sem_a_categoria_escrita_as_funcoes_dizem_qual_e()
    {
        var lida = Validar(Completo with { Categoria = null });

        Assert.True(lida.Pronta);
        Assert.Equal(Categoria.Estiva, lida.Categoria);
    }

    [Fact]
    public void Categoria_que_nao_bate_com_as_funcoes_pergunta_qual_e()
    {
        var lida = Validar(Completo with { Categoria = new CampoLido<Categoria>(Categoria.Capatazia, "ternos de estiva") });

        Assert.Equal(["categoria"], Campos(lida));
    }

    [Fact]
    public void Ternos_demais_pedem_confirmacao()
    {
        var rascunho = Completo with
        {
            Ternos = [new GrupoDeTernos(25, [new VagaLida("Estivador", "estivadores", 6)], "2 ternos de estiva")],
        };

        Assert.Contains(Validar(rascunho).Pendencias, p => p.Pergunta == "São 25 ternos num pedido só. É isso mesmo?");
    }

    [Fact]
    public void Todas_as_pendencias_vem_de_uma_vez()
    {
        var lida = Validar(
            new RascunhoDeRequisicao(null, null, null, null, null, null, [], []),
            "preciso de gente");

        Assert.Equal(["berco", "dia", "navio", "terminal", "ternos", "turno"], Campos(lida).Order());
    }

    [Theory]
    [InlineData("Berço  Nº 4!", "berco no 4")]
    [InlineData("  Conferência\tde CARGA ", "conferencia de carga")]
    public void Normalizar_tira_acento_caixa_e_pontuacao(string texto, string esperado)
    {
        Assert.Equal(esperado, ValidadorDeRequisicao.Normalizar(texto));
    }
}
