using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>O corte das normas de verdade, as que estão em fontes/ (ADR-0011).</summary>
public sealed class FragmentadorTestes
{
    private static IReadOnlyList<Trecho> Trechos => FontesDasNormas.Trechos;

    private static Trecho Trecho(string id) => Assert.Single(Trechos, t => t.Id == id);

    [Fact]
    public void Cada_trecho_tem_um_id_so_seu()
    {
        var repetidos = Trechos.GroupBy(t => t.Id).Where(g => g.Count() > 1).Select(g => g.Key);

        Assert.Empty(repetidos);
    }

    [Fact]
    public void Nenhum_trecho_passa_do_limite_que_o_modelo_de_embeddings_le()
    {
        Assert.All(Trechos, t => Assert.True(t.Texto.Length <= Fragmentador.Limite, $"{t.Id} tem {t.Texto.Length} caracteres."));
    }

    [Fact]
    public void As_duas_normas_estao_la()
    {
        Assert.Contains(Trechos, t => t.Norma == "Lei 12.815/2013");
        Assert.Contains(Trechos, t => t.Norma == "NR-29");
        Assert.InRange(Trechos.Count, 350, 500);
    }

    [Fact]
    public void O_texto_revogado_da_lei_nao_entra()
    {
        // A redação antiga do Art. 4º, riscada na página do Planalto com um
        // <span> de "line-through", e não com <strike>.
        const string Revogado = "A concessão e o arrendamento de bem público destinado à atividade portuária serão realizados";

        Assert.DoesNotContain(Trechos, t => t.Texto.Contains(Revogado, StringComparison.Ordinal));
        Assert.Contains("A concessão de bem público destinado à exploração do porto organizado", Trecho("lei-12815:art-4").Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void O_artigo_grande_vira_partes_e_a_segunda_leva_o_comeco_do_artigo_no_contexto()
    {
        var segunda = Trecho("lei-12815:art-40#2");

        Assert.Equal("Art. 40 (parte 2 de 2)", segunda.Referencia);
        Assert.Contains("§ 5º Desde que possuam a qualificação necessária", segunda.Texto, StringComparison.Ordinal);
        Assert.Contains("(Incluído pela Lei nº 14.047, de 2020)", segunda.Texto, StringComparison.Ordinal);
        Assert.Contains("CAPÍTULO VI - DO TRABALHO PORTUÁRIO", segunda.Contexto, StringComparison.Ordinal);
        Assert.Contains("Art. 40. O trabalho portuário de capatazia", segunda.Contexto, StringComparison.Ordinal);
        Assert.EndsWith("…", segunda.Contexto, StringComparison.Ordinal);
    }

    [Fact]
    public void O_artigo_com_letra_ganha_um_id_sem_simbolo()
    {
        Assert.Equal("Art. 5º-A", Trecho("lei-12815:art-5-a").Referencia);
    }

    [Fact]
    public void O_capitulo_a_secao_e_a_subsecao_entram_no_contexto_do_artigo()
    {
        Assert.Equal(
            "CAPÍTULO IV - DA ADMINISTRAÇÃO DO PORTO ORGANIZADO; Seção I - Das Competências",
            Trecho("lei-12815:art-17#1").Contexto);
        Assert.EndsWith("; Subseção I - Da Concessão de Porto Organizado", Trecho("lei-12815:art-4").Contexto, StringComparison.Ordinal);
        Assert.Equal("CAPÍTULO VI - DO TRABALHO PORTUÁRIO", Trecho("lei-12815:art-39").Contexto);
    }

    [Fact]
    public void Os_itens_da_nr_se_agrupam_pelos_tres_primeiros_numeros()
    {
        var item = Trecho("nr-29:29.21.3");

        Assert.Equal("item 29.21.3", item.Referencia);
        Assert.Equal("29.21 Segurança nos serviços do vigia de portaló", item.Contexto);
        Assert.Equal("NR-29, item 29.21.3", item.Titulo);
    }

    [Fact]
    public void As_alineas_ficam_com_o_item_de_cima()
    {
        var item = Trecho("nr-29:29.3.2");

        Assert.StartsWith("29.3.2 Compete aos operadores portuários", item.Texto, StringComparison.Ordinal);
        Assert.Contains("\na) cumprir e fazer cumprir esta NR", item.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Uma_referencia_no_comeco_da_linha_do_pdf_nao_vira_item_novo()
    {
        // No PDF, "...de que trata o subitem" quebra a linha antes de "29.27.6 com antecedência".
        Assert.Contains("o subitem 29.27.6 com antecedência mínima de quarenta e oito horas", Trecho("nr-29:29.27.9").Texto, StringComparison.Ordinal);
        Assert.StartsWith("29.27.6 O treinamento", Trecho("nr-29:29.27.6").Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void O_titulo_do_anexo_que_quebra_em_duas_linhas_fica_inteiro()
    {
        var anexo = Trecho("nr-29:anexo-iii");

        Assert.Equal("Anexo III", anexo.Referencia);
        Assert.EndsWith("FORA DO AMBIENTE FRIO", anexo.Contexto, StringComparison.Ordinal);
        Assert.StartsWith("Faixa de Temperatura", anexo.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Os_anexos_que_sao_tabelas_quebradas_ficam_de_fora()
    {
        Assert.DoesNotContain(Trechos, t => t.Id is "nr-29:anexo-ii" or "nr-29:anexo-iv" or "nr-29:anexo-v");
    }

    [Fact]
    public void Cada_termo_do_glossario_e_um_trecho()
    {
        var termo = Trecho("nr-29:glossario:portalo");

        Assert.Equal("Glossário, Portaló", termo.Referencia);
        Assert.StartsWith("Portaló - local de entrada da embarcação", termo.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void O_texto_indexado_leva_o_titulo_e_o_contexto()
    {
        var trecho = Trecho("nr-29:29.21.3");

        Assert.Equal(
            "NR-29, item 29.21.3. 29.21 Segurança nos serviços do vigia de portaló\n" + trecho.Texto,
            trecho.ParaIndexar);
    }

    [Fact]
    public void Numa_lei_pequena_o_capitulo_e_a_secao_vao_para_o_contexto()
    {
        var trechos = Fragmentador.DaLei("""
            LEI Nº 1, DE 2026.
            Dispõe sobre um teste.
            CAPÍTULO I
            DAS COISAS
            Seção I
            Das Primeiras
            Art. 1º Primeiro artigo.
            Parágrafo único. Com parágrafo.
            Art. 2º Segundo artigo.
            """);

        Assert.Equal(["lei-12815:ementa", "lei-12815:art-1", "lei-12815:art-2"], trechos.Select(t => t.Id));
        Assert.Equal("Art. 1º Primeiro artigo.\nParágrafo único. Com parágrafo.", trechos[1].Texto);
        Assert.Equal("CAPÍTULO I - DAS COISAS; Seção I - Das Primeiras", trechos[1].Contexto);
    }

    [Fact]
    public void Resumir_corta_no_fim_de_uma_palavra()
    {
        Assert.Equal("um dois…", Fragmentador.Resumir("um dois três quatro", 9));
        Assert.Equal("curto", Fragmentador.Resumir("curto", 9));
    }
}
