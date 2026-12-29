# ADR-0013 — O índice mora no Postgres, com pgvector e a busca textual do próprio banco

**Status:** aceita

## Contexto

São 411 trechos. Caberiam numa lista em memória, e o `IndiceEmMemoria` existe justamente para mostrar as contas. Mas o projeto é um estudo de arquitetura de verdade, e a Parte 8 vai rodar em contêiner, com mais de um processo. As opções eram:

- um banco só de vetores (Qdrant, Chroma, Weaviate), mais um serviço para manter;
- o Postgres, que já é o banco de quase todo sistema, com a extensão pgvector para os vetores e a busca textual que ele já tem.

## Decisão

- Postgres 18 com pgvector 1.0, pela imagem `pgvector/pgvector:1.0.0-pg18`, no `compose.yaml` e como serviço no CI (fixada pelo digest).
- `IndicePostgres` é o único que conhece o Npgsql. A tabela `trechos` tem:
  - `vetor vector(384)` com índice HNSW (`vector_cosine_ops`). O `<=>` é a distância de cosseno, e os pontos são `1 - distância`;
  - `palavras tsvector`, uma coluna gerada a partir da norma, da referência, do contexto e do texto, com índice GIN. A configuração `portugues_sem_acento` (unaccent + o radical do português) faz "portaló" achar "portalo", e "estivador" achar "estivadores".
- A busca por palavras usa **OU** entre as palavras: o `plainto_tsquery` faz E, e o código troca `&` por `|`. Com E, a pergunta "o vigia tem direito a uma cadeira?" só acharia trechos que tivessem todas as palavras, e nenhum tem. A nota é o `ts_rank_cd`.
- `Substituir` troca tudo numa transação só (cria a extensão, a configuração e a tabela, faz o `COPY` binário, cria os índices e grava a versão). Quem busca no meio da troca vê o índice velho ou o novo, nunca a metade.
- A conexão vem de `ASSISTENTE_BANCO`. Sem ela, vale a do `compose.yaml`, com uma senha só de desenvolvimento.

## Consequências

- Um banco só para fazer backup, uma transação só, SQL que qualquer pessoa da equipe lê.
- O `ts_rank_cd` **não tem IDF**: uma palavra que aparece em quase todo trecho ("trabalhador") pesa o mesmo que uma rara ("portaló"). O BM25 do `IndiceEmMemoria` tem IDF, e por isso a busca só por palavras do Postgres mede pior (MRR 0,37 contra 0,57). Como a busca completa junta as duas, ela fica igual nos dois índices (0,69). Quem quiser BM25 no Postgres tem extensões para isso, e esse é um dos exercícios.
- O radical ajuda, mas não é dicionário: junta "trabalhador" e "trabalhadores", e separa "temporário" ("temporari") de "temporária" ("tempor"), e "lucro" ("lucr") de "lucrativos" ("lucrat").
- O HNSW é aproximado. Com 411 trechos, não faz diferença; com milhões, o `ef_search` passa a importar.
