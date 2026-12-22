# Assistente do Porto

Um assistente que tira dúvidas do trabalhador portuário avulso, feito em C# para estudar a arquitetura de aplicações com modelos de linguagem, uma camada por vez.

Ele usa só informação pública (a NR-29, a Lei dos Portos, a documentação do projeto Escala dos Avulsos) e dados inventados. Nenhum dado de trabalhador de verdade.

## As oito partes

| Parte | O que se aprende | Situação |
|---|---|---|
| 1. Falando com o modelo | O pedido, as instruções do sistema, o histórico, o streaming, o raciocínio e o esforço, os tokens, o tempo, o custo e os erros | **Feita** |
| 2. Saída estruturada | Transformar a requisição escrita do jeito do trabalhador em dados validados por esquema | |
| 3. RAG nas normas | Dividir as normas em trechos, embeddings abertos rodando local, busca híbrida no PostgreSQL com pgvector, resposta com citação | |
| 4. Avaliações | Um conjunto de perguntas, um modelo juiz, regressões medidas a cada mudança | |
| 5. Ferramentas | O modelo consulta a API da Escala dos Avulsos, só leitura, com as entradas validadas | |
| 6. Agentes | Trabalho em vários passos, aprovação humana para escrever, limite de passos | |
| 7. Segurança | Injeção de prompt, LGPD, limites de uso | |
| 8. Produção | Cache de prompt, custo por pergunta, OpenTelemetry, Docker, CI rodando as avaliações | |

Cada parte tem código, testes, decisões registradas (ADRs) e um texto de estudo.

**Comece pelo estudo da Parte 1: [docs/estudo/parte-1-falando-com-o-modelo.md](docs/estudo/parte-1-falando-com-o-modelo.md).**

## Como rodar

Precisa do .NET 10.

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

Opções:

```
dotnet run --project src/AssistenteDoPorto.Terminal -- --esforco high --raciocinio
dotnet run --project src/AssistenteDoPorto.Terminal -- --pergunta "O que é o OGMO?"
dotnet run --project src/AssistenteDoPorto.Terminal -- --ajuda
```

Depois de cada resposta aparecem o tempo até a primeira palavra, o tempo total, os tokens e o custo estimado. Uma pergunta simples custa por volta de um centavo de dólar.

### Testes

```
dotnet test --solution AssistenteDoPorto.slnx
```

Os testes não chamam a API: não precisam de credencial e não custam nada (ADR-0006).

## Estrutura

```
src/
  AssistenteDoPorto.Nucleo/      a conversa, o caso de uso, o custo e o tempo; não conhece o SDK
  AssistenteDoPorto.Claude/      o adaptador: implementa a porta com o SDK oficial da Anthropic
  AssistenteDoPorto.Terminal/    o programa de linha de comando
tests/
  ...Nucleo.Testes/              com um modelo e um relógio de mentira
  ...Claude.Testes/              com o SDK de verdade e uma API de mentira que toca gravações SSE
  ...Terminal.Testes/            com a entrada e a saída em memória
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
