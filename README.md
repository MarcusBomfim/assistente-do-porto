# Assistente do Porto

Um assistente que tira dúvidas do trabalhador portuário avulso, feito em C# para estudar a arquitetura de aplicações com modelos de linguagem, uma camada por vez.

Ele usa só informação pública (a NR-29, a Lei dos Portos, a documentação do projeto Escala dos Avulsos) e dados inventados. Nenhum dado de trabalhador de verdade.

## As oito partes

| Parte | O que se aprende | Situação |
|---|---|---|
| 1. Falando com o modelo | O pedido, as instruções do sistema, o histórico, o streaming, o raciocínio e o esforço, os tokens, o tempo, o custo e os erros | **Feita** |
| 2. Saída estruturada | A requisição escrita do jeito do operador vira dados: esquema JSON, nulo em vez de inventar, cada valor com o trecho de onde saiu, regras no código | **Feita** |
| 3. RAG nas normas | Extrair e cortar as normas pela estrutura, embeddings abertos rodando na máquina, busca híbrida no PostgreSQL com pgvector, fusão RRF, medir a busca de graça, resposta com citação | **Feita** |
| 4. Avaliações | Casos com o que se espera, notas que o código dá sozinho, um modelo juiz que prova o que diz e é calibrado contra uma pessoa, ajuste e conferência separados, intervalos e comparação pareada | **Feita** |
| 5. Ferramentas | O modelo consulta a API da Escala dos Avulsos, só leitura, com as entradas validadas | |
| 6. Agentes | Trabalho em vários passos, aprovação humana para escrever, limite de passos | |
| 7. Segurança | Injeção de prompt, LGPD, limites de uso | |
| 8. Produção | Cache de prompt, custo por pergunta, OpenTelemetry, Docker, CI rodando as avaliações | |

Cada parte tem código, testes, decisões registradas (ADRs) e um texto de estudo.

Os textos de estudo, na ordem:

1. [Falando com o modelo](docs/estudo/parte-1-falando-com-o-modelo.md)
2. [Do texto livre ao dado conferido](docs/estudo/parte-2-saida-estruturada.md)
3. [Respostas com fonte: busca nas normas e citação](docs/estudo/parte-3-respostas-com-fonte.md)
4. [Avaliações: medir a resposta antes de mudar o assistente](docs/estudo/parte-4-avaliacoes-com-juiz.md)

## Como rodar

Precisa do .NET 10. Para a Parte 3, também do Docker (para o Postgres) e de 470 MB para o modelo de embeddings.

### Credenciais

O programa usa a API da Anthropic, cobrada por uso numa organização do [Claude Console](https://platform.claude.com) (conta separada do claude.ai). A credencial nunca vai no código:

```
ant auth login   # ou defina ANTHROPIC_API_KEY; o ant: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

O modelo padrão, `claude-opus-5-6`, exige que a organização aceite a retenção de dados de 30 dias. Com retenção zero, use `--modelo claude-opus-5-5`.

### Conversar

```
dotnet run --project src/AssistenteDoPorto.Terminal
```

Na conversa: `/nova` começa outra, `/raciocinio` mostra ou esconde o resumo do raciocínio, `/custo` mostra o gasto da sessão, `/sair` fecha. Ctrl+C interrompe a resposta que está chegando.

Da Parte 2: `/requisicao` lê um pedido de mão de obra escrito do seu jeito e pergunta o que faltar; `/esquema` mostra o esquema JSON que o modelo segue.

Da Parte 3: `/busca <texto>` mostra os trechos que a busca acha nas normas, com a posição em cada busca, sem custo; `/norma <pergunta>` responde com base nos trechos e lista as fontes citadas.

### As normas (Parte 3)

Uma vez, para preparar (nada disso chama a API):

```
docker compose up -d
powershell -ExecutionPolicy Bypass -File ferramentas/baixar-modelo.ps1
dotnet run --project src/AssistenteDoPorto.Terminal -- --indexar
```

O primeiro comando sobe o Postgres com pgvector em `127.0.0.1:5433`. O segundo baixa o `multilingual-e5-small` de um commit fixo e confere o SHA-256. O terceiro corta as normas em 411 trechos, faz os vetores (cerca de 30 s) e guarda tudo no banco. Rodar de novo não refaz nada se as normas e o modelo não mudaram.

```
dotnet run --project src/AssistenteDoPorto.Terminal -- --medir-busca
dotnet run --project src/AssistenteDoPorto.Terminal -- --busca "o vigia tem direito a uma cadeira?"
dotnet run --project src/AssistenteDoPorto.Terminal -- --norma "o vigia tem direito a uma cadeira?"
```

Só o último chama a API. Os textos das normas, e de onde vieram, estão em [fontes/](fontes/LEIA-ME.md).

Opções:

```
dotnet run --project src/AssistenteDoPorto.Terminal -- --esforco high --raciocinio
dotnet run --project src/AssistenteDoPorto.Terminal -- --pergunta "O que é o OGMO?"
dotnet run --project src/AssistenteDoPorto.Terminal -- --requisicao "2 ternos de estiva amanhã de manhã no Atlântico Sul, Cais Leste, berço 4, com 6 estivadores cada"
dotnet run --project src/AssistenteDoPorto.Terminal -- --ajuda
```

Depois de cada resposta aparecem o tempo até a primeira palavra, o tempo total, os tokens e o custo estimado. Uma pergunta simples custa por volta de um centavo de dólar; uma leitura de requisição, parecido.

### As avaliações (Parte 4)

Precisam do banco e do índice da Parte 3. Nada que custa roda sem `--confirmar`: sem ele, o programa mostra o plano e o custo medido.

```
dotnet run --project src/AssistenteDoPorto.Terminal -- --casos
dotnet run --project src/AssistenteDoPorto.Terminal -- --calibrar-juiz --limite 4 --confirmar
dotnet run --project src/AssistenteDoPorto.Terminal -- --avaliar --limite 8 --confirmar
dotnet run --project src/AssistenteDoPorto.Terminal -- --avaliar
dotnet run --project src/AssistenteDoPorto.Terminal -- --relatorio
dotnet run --project src/AssistenteDoPorto.Terminal -- --comparar baseline v1
```

O primeiro lista os 39 casos. O segundo põe o juiz (Claude Sonnet 5.6) para julgar 4 respostas rotuladas à mão. O terceiro é o piloto: um caso de cada tipo, para medir o custo. O quarto mostra o plano da rodada inteira com o custo medido. Os dois últimos leem os arquivos de `.claude/hillclimb/norma/` e não custam nada. O caminho completo está no [texto de estudo](docs/estudo/parte-4-avaliacoes-com-juiz.md#9-como-rodar).

### Testes

```
dotnet test --solution AssistenteDoPorto.slnx
```

Os testes não chamam a API: não precisam de credencial e não custam nada (ADR-0006). Os da Parte 3 que usam o modelo de embeddings ou o Postgres são pulados quando eles não estão na máquina, e falham no CI, que sobe os dois.

## Estrutura

```
src/
  AssistenteDoPorto.Nucleo/      a conversa, o caso de uso, o custo e o tempo; não conhece o SDK
    Requisicoes/                 Parte 2: o esquema, o rascunho, o validador e o leitor de requisições
    Normas/                      Parte 3: o corte, a busca, a fusão, a medição e a consulta com citação
    Avaliacoes/                  Parte 4: os casos, o juiz, a rodada, as contas e a calibração
  AssistenteDoPorto.Claude/      o adaptador: implementa a porta com o SDK oficial da Anthropic
  AssistenteDoPorto.Embeddings/  Parte 3: o multilingual-e5-small rodando com o ONNX Runtime
  AssistenteDoPorto.Postgres/    Parte 3: o índice no Postgres, com pgvector e a busca textual
  AssistenteDoPorto.Terminal/    o programa de linha de comando
tests/
  ...Nucleo.Testes/              com um modelo, um relógio e um gerador de vetores de mentira
  ...Claude.Testes/              com o SDK de verdade e uma API de mentira que toca gravações SSE
  ...Terminal.Testes/            com a entrada e a saída em memória
  ...Embeddings.Testes/          as contas do gerador e o modelo de verdade
  ...Postgres.Testes/            o índice num banco só dos testes, e a trava da medição
  Compartilhado/                 pular na máquina, falhar no CI
fontes/                          Parte 3: a Lei 12.815 e a NR-29 em texto, e de onde vieram
ferramentas/                     o extrator das fontes e o script que baixa o modelo
modelos/                         o modelo de embeddings (fora do git)
.claude/hillclimb/norma/         Parte 4: as rodadas de avaliação (só as notas vão para o Git)
docs/
  estudo/                        o texto de cada parte
  adr/                           as decisões
```

## Decisões

1. [O núcleo não conhece o modelo](docs/adr/0001-o-nucleo-nao-conhece-o-modelo.md)
2. [A conversa mora no cliente, e os blocos voltam como vieram](docs/adr/0002-a-conversa-mora-no-cliente.md)
3. [As instruções do sistema são um arquivo, e não mudam a cada pedido](docs/adr/0003-as-instrucoes-sao-um-arquivo.md)
4. [O modelo, o raciocínio, o esforço e a reserva](docs/adr/0004-modelo-raciocinio-esforco-e-reserva.md)
5. [O custo se calcula aqui, a partir do uso](docs/adr/0005-o-custo-se-calcula-aqui.md)
6. [Os testes não chamam a API](docs/adr/0006-testes-sem-rede.md)
7. [Saída estruturada: o esquema é a forma, o domínio é o sentido](docs/adr/0007-o-esquema-e-a-forma-o-dominio-e-o-sentido.md)
8. [Nulo em vez de inventar, e cada valor com o trecho de onde saiu](docs/adr/0008-nulo-em-vez-de-inventar.md)
9. [O que é do modelo e o que é do código](docs/adr/0009-o-que-e-do-modelo-e-o-que-e-do-codigo.md)
10. [O esquema nasce do domínio, e é conferido no build](docs/adr/0010-o-esquema-nasce-do-dominio.md)
11. [As normas entram como texto conferido e são cortadas pela estrutura delas](docs/adr/0011-as-normas-cortadas-pela-estrutura.md)
12. [Os vetores são feitos na máquina, por um modelo aberto, e o índice tem versão](docs/adr/0012-embeddings-na-maquina-e-a-versao-do-indice.md)
13. [O índice mora no Postgres, com pgvector e a busca textual do próprio banco](docs/adr/0013-postgres-com-pgvector-e-busca-textual.md)
14. [As duas buscas se juntam pela posição, e o que a pergunta cita vem primeiro](docs/adr/0014-fusao-pela-posicao-e-referencia-primeiro.md)
15. [Os trechos vão como resultados de busca com citação, e cada consulta vai sozinha](docs/adr/0015-citacoes-e-consulta-sem-historico.md)
16. [A busca se mede antes do modelo, de graça, com perguntas de referência](docs/adr/0016-medir-a-busca-de-graca.md)
17. [Cada nota mede uma coisa só, e o código dá as que sabe dar](docs/adr/0017-o-que-se-mede-e-quem-mede.md)
18. [O juiz é outro modelo, faz duas perguntas separadas e precisa provar o que diz](docs/adr/0018-o-juiz-e-outro-modelo-com-prova.md)
19. [O juiz só vale depois de concordar com uma pessoa em exemplos conhecidos](docs/adr/0019-calibrar-o-juiz.md)
20. [Os casos se dividem em ajuste e conferência uma vez, e não mudam de lado](docs/adr/0020-ajuste-e-conferencia.md)
21. [A rodada mostra o plano antes de gastar, grava cada caso e retoma de onde parou](docs/adr/0021-a-rodada-grava-e-retoma.md)
22. [Uma diferença só conta se passar do ruído, e a comparação é caso a caso](docs/adr/0022-ruido-e-comparacao-pareada.md)
