using AssistenteDoPorto.Nucleo.Normas;
using Npgsql;
using NpgsqlTypes;
using Pgvector;
using Pgvector.Npgsql;

namespace AssistenteDoPorto.Postgres;

/// <summary>
/// O índice no Postgres (ADR-0013). As duas buscas no mesmo banco: a extensão
/// pgvector guarda os vetores e acha os mais próximos; a busca textual do
/// próprio Postgres acha as palavras, sem acento e pelo radical. Um banco só
/// para fazer backup, uma transação só para trocar o índice.
/// </summary>
public sealed class IndicePostgres(NpgsqlDataSource banco) : IIndiceDeTrechos, IAsyncDisposable
{
    private const string Colunas = "id, norma, referencia, contexto, texto";

    /// <summary>Abre o banco já sabendo ler e escrever o tipo vector do pgvector.</summary>
    public static IndicePostgres Abrir(string conexao)
    {
        var construtor = new NpgsqlDataSourceBuilder(conexao);
        construtor.UseVector();
        return new IndicePostgres(construtor.Build());
    }

    public async Task<string?> Versao(CancellationToken cancelamento)
    {
        // Duas consultas: o Postgres confere o nome da tabela antes de rodar, e
        // "select ... from indice" num banco novo dá erro em vez de nulo.
        await using var existe = banco.CreateCommand("select to_regclass('public.indice') is not null");
        if (await existe.ExecuteScalarAsync(cancelamento) is not true)
        {
            return null;
        }

        await using var comando = banco.CreateCommand("select valor from indice where chave = 'versao'");
        return await comando.ExecuteScalarAsync(cancelamento) as string;
    }

    /// <summary>
    /// Apaga e recria a tabela dentro de uma transação. Quem buscar durante a
    /// troca espera o fim dela e vê o índice novo inteiro; se algo falhar no
    /// meio, o velho continua lá, inteiro também.
    /// </summary>
    public async Task Substituir(IReadOnlyList<TrechoIndexado> trechos, string versao, CancellationToken cancelamento)
    {
        var dimensoes = trechos.Count > 0 ? trechos[0].Vetor.Length : 384;

        await using var conexao = await banco.OpenConnectionAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);

        await Executar(conexao, $"""
            create extension if not exists vector;
            create extension if not exists unaccent;

            -- A busca textual em português, mas sem acento: "nao" acha "não",
            -- "portalo" acha "portaló". O unaccent tira o acento antes de o
            -- radical ser calculado.
            do $$ begin
                if not exists (select 1 from pg_ts_config where cfgname = 'portugues_sem_acento') then
                    create text search configuration portugues_sem_acento (copy = portuguese);
                    alter text search configuration portugues_sem_acento
                        alter mapping for hword, hword_part, word with unaccent, portuguese_stem;
                end if;
            end $$;
            """, cancelamento);

        // O Npgsql leu os tipos do banco quando conectou, e num banco novo o
        // tipo vector ainda não existia: sem reler, ele não sabe gravá-lo.
        await conexao.ReloadTypesAsync(cancelamento);

        // Num comando à parte: a coluna calculada abaixo cita a configuração, e
        // o Postgres confere esse nome antes de rodar o comando.
        await Executar(conexao, $"""
            drop table if exists trechos;

            create table trechos (
                ordem integer not null,
                id text primary key,
                norma text not null,
                referencia text not null,
                contexto text not null,
                texto text not null,
                vetor vector({dimensoes}) not null,
                -- Calculada pelo banco a cada linha gravada: as palavras já
                -- normalizadas, prontas para a busca.
                palavras tsvector generated always as (
                    to_tsvector('portugues_sem_acento', norma || ' ' || referencia || ' ' || contexto || ' ' || texto)
                ) stored
            );

            create table if not exists indice (chave text primary key, valor text not null);
            """, cancelamento);

        // COPY em binário: uma ida ao banco para todos os trechos, em vez de um
        // INSERT por trecho.
        await using (var importacao = await conexao.BeginBinaryImportAsync(
            "copy trechos (ordem, id, norma, referencia, contexto, texto, vetor) from stdin (format binary)", cancelamento))
        {
            for (var i = 0; i < trechos.Count; i++)
            {
                var trecho = trechos[i].Trecho;
                await importacao.StartRowAsync(cancelamento);
                await importacao.WriteAsync(i, NpgsqlDbType.Integer, cancelamento);
                await importacao.WriteAsync(trecho.Id, NpgsqlDbType.Text, cancelamento);
                await importacao.WriteAsync(trecho.Norma, NpgsqlDbType.Text, cancelamento);
                await importacao.WriteAsync(trecho.Referencia, NpgsqlDbType.Text, cancelamento);
                await importacao.WriteAsync(trecho.Contexto, NpgsqlDbType.Text, cancelamento);
                await importacao.WriteAsync(trecho.Texto, NpgsqlDbType.Text, cancelamento);
                await importacao.WriteAsync(new Vector(trechos[i].Vetor), cancelamento);
            }

            await importacao.CompleteAsync(cancelamento);
        }

        // Os índices depois dos dados: criar uma vez com tudo é mais rápido que
        // atualizar a cada linha.
        await Executar(conexao, """
            -- HNSW: um grafo em que cada vetor aponta para vizinhos próximos. A
            -- busca anda pelo grafo em vez de comparar com todos; é aproximada,
            -- e com 400 trechos acha o mesmo que a busca exata.
            create index trechos_vetor on trechos using hnsw (vetor vector_cosine_ops);
            create index trechos_palavras on trechos using gin (palavras);
            """, cancelamento);

        await using (var comando = new NpgsqlCommand(
            "insert into indice (chave, valor) values ('versao', $1) on conflict (chave) do update set valor = excluded.valor",
            conexao,
            transacao))
        {
            comando.Parameters.Add(new NpgsqlParameter { Value = versao });
            await comando.ExecuteNonQueryAsync(cancelamento);
        }

        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>
    /// "&lt;=&gt;" é a distância de cosseno do pgvector (1 menos a semelhança):
    /// ordenar por ela, do menor para o maior, é ir do mais parecido ao menos.
    /// </summary>
    public async Task<IReadOnlyList<Achado>> PorSentido(float[] vetor, int quantos, CancellationToken cancelamento)
    {
        await using var comando = banco.CreateCommand(
            $"select {Colunas}, 1 - (vetor <=> $1) from trechos order by vetor <=> $1 limit $2");
        comando.Parameters.Add(new NpgsqlParameter { Value = new Vector(vetor) });
        comando.Parameters.Add(new NpgsqlParameter { Value = quantos });

        return await Ler(comando, cancelamento);
    }

    /// <summary>
    /// O plainto_tsquery junta as palavras com E ("&amp;"): só voltariam os
    /// trechos com todas as palavras da pergunta, e uma pergunta de dez palavras
    /// quase nunca acha nada. Trocando por OU ("|"), basta uma, e o ts_rank_cd
    /// põe na frente quem tem mais e mais perto umas das outras (ADR-0013).
    /// </summary>
    public async Task<IReadOnlyList<Achado>> PorPalavras(string consulta, int quantos, CancellationToken cancelamento)
    {
        await using var comando = banco.CreateCommand($"""
            select {Colunas}, ts_rank_cd(palavras, consulta) as pontos
            from trechos, (select replace(plainto_tsquery('portugues_sem_acento', $1)::text, '&', '|')::tsquery) as q (consulta)
            where palavras @@ consulta
            order by pontos desc, ordem
            limit $2
            """);
        comando.Parameters.Add(new NpgsqlParameter { Value = consulta });
        comando.Parameters.Add(new NpgsqlParameter { Value = quantos });

        return await Ler(comando, cancelamento);
    }

    public async Task<IReadOnlyList<Trecho>> PorReferencia(IReadOnlyList<string> ids, CancellationToken cancelamento)
    {
        await using var comando = banco.CreateCommand($"""
            select {Colunas}, 0 from trechos
            where split_part(id, '#', 1) = any($1)
            order by array_position($1, split_part(id, '#', 1)), ordem
            """);
        comando.Parameters.Add(new NpgsqlParameter { Value = ids.ToArray() });

        return [.. (await Ler(comando, cancelamento)).Select(a => a.Trecho)];
    }

    private static async Task<IReadOnlyList<Achado>> Ler(NpgsqlCommand comando, CancellationToken cancelamento)
    {
        var achados = new List<Achado>();
        await using var leitor = await comando.ExecuteReaderAsync(cancelamento);

        while (await leitor.ReadAsync(cancelamento))
        {
            var trecho = new Trecho(leitor.GetString(0), leitor.GetString(1), leitor.GetString(2), leitor.GetString(3), leitor.GetString(4));
            achados.Add(new Achado(trecho, Convert.ToDouble(leitor.GetValue(5), System.Globalization.CultureInfo.InvariantCulture)));
        }

        return achados;
    }

    private static async Task Executar(NpgsqlConnection conexao, string sql, CancellationToken cancelamento)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync(cancelamento);
    }

    public ValueTask DisposeAsync() => banco.DisposeAsync();
}
