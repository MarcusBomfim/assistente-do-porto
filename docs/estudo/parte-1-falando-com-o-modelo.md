# Parte 1 — Falando com o modelo

Esta parte constrói a peça mais simples de uma aplicação com IA: um programa que manda uma pergunta para um modelo de linguagem e mostra a resposta. Parece pouco. Mas tudo o que vem depois (RAG, ferramentas, agentes) é esta mesma chamada, repetida e combinada. Quem entende bem esta chamada entende o resto.

O roteiro segue o caminho de uma pergunta, do teclado à tela, e para em cada conceito. Cada seção diz onde o conceito mora no código.

---

## 1. O que o modelo faz, visto de fora

Para o programa, um modelo de linguagem é uma função que recebe uma sequência de **tokens** e devolve outra sequência de tokens, um de cada vez. Cada token novo é escolhido olhando para tudo o que veio antes: as instruções, a conversa e os tokens que o próprio modelo já gerou.

Daí saem três consequências que guiam toda a arquitetura:

1. **O modelo só sabe o que está no pedido.** Não tem memória entre pedidos, não vê o banco de dados, não vê a escala de ninguém. Tudo o que ele deve considerar precisa ir no pedido. É por isso que existe RAG (Parte 3) e uso de ferramentas (Parte 5).
2. **A resposta sai aos poucos.** Como o modelo gera um token depois do outro, dá para mostrar a resposta enquanto ela é gerada. É o streaming (seção 6).
3. **Tudo é contado em tokens.** O tamanho máximo do pedido, o limite da resposta, o tempo e o preço.

## 2. Tokens

Token é o pedaço de texto com que o modelo trabalha: às vezes uma palavra inteira, às vezes parte de uma palavra, um espaço, uma pontuação. Palavras comuns costumam virar um token; palavras raras, com acento ou em português costumam virar mais de um.

O número de tokens de um texto depende do *tokenizador* do modelo. Não dá para calcular de cabeça com precisão: para saber, mede-se. A API tem um endpoint para contar tokens sem gerar resposta (`POST /v1/messages/count_tokens`), e toda resposta diz quantos tokens usou. Este programa mostra esses números depois de cada resposta.

Tokens aparecem em três lugares:

| Onde | O que limita | Neste projeto |
|---|---|---|
| Janela de contexto | Tudo o que o modelo lê de uma vez: instruções + conversa + resposta | 1 milhão de tokens no `claude-opus-5-6` |
| `max_tokens` | O teto da resposta, raciocínio incluído | 64 mil (`OpcoesDoClaude.MaxTokens`) |
| Preço | Cada token de entrada e de saída é cobrado | `TabelaDePrecos` |

## 3. O caminho de uma pergunta

```
 Você digita            Terminal                Núcleo                    Adaptador               API da Anthropic
 ─────────────          ────────                ──────                    ─────────               ────────────────
 "O que é o OGMO?" ──▶  SessaoNoTerminal  ──▶   Assistente.Perguntar ──▶  ModeloClaude      ──▶   POST /v1/messages
                        .Responder              · guarda a pergunta       · monta o JSON          · lê o pedido
                                                · liga o cronômetro       · abre o streaming      · raciocina
                                                                                                  · gera o texto
                        escreve cada  ◀──────   repassa os trechos ◀───   traduz os eventos ◀──   eventos SSE
                        trecho na tela          marca a 1ª palavra        SSE em TrechoDeTexto
                                                                                                  
                        mostra tempo, ◀──────   calcula o custo,   ◀───   RespostaCompleta  ◀──   message_stop
                        tokens e custo          guarda a resposta         (texto, blocos, uso)    (com o uso)
```

Três projetos, uma direção de dependência (ADR-0001). O **núcleo** decide o que fazer com a conversa e não sabe que a Anthropic existe. O **adaptador** sabe tudo sobre a API e nada sobre o porto. O **terminal** junta os dois.

Por que separar, se hoje só existe um modelo? Porque o núcleo vai crescer em todas as próximas partes, e cada pedaço dele precisa ser testado sem gastar dinheiro. A separação é o que deixa os testes rodarem em poucos segundos, de graça.

## 4. O pedido

Este é o JSON que o adaptador manda (é o que o teste `O_pedido_leva_o_modelo_o_esforco_o_raciocinio_adaptativo_e_a_reserva` confere):

```json
{
  "model": "claude-opus-5-6",
  "max_tokens": 64000,
  "system": "Você é o Assistente do Porto, que tira dúvidas de ...",
  "messages": [
    { "role": "user", "content": "O que é o OGMO?" }
  ],
  "thinking": { "type": "adaptive", "display": "omitted" },
  "output_config": { "effort": "medium" },
  "fallbacks": "default",
  "stream": true
}
```

Mais os cabeçalhos: a credencial, `anthropic-version` (a versão da API, que o SDK põe sozinho) e `anthropic-beta: server-side-fallback-2026-07-01`.

Campo por campo:

- **`model`**: qual modelo responde. Ver ADR-0004.
- **`system`**: as instruções do sistema. Elas não são uma mensagem da conversa: valem para a conversa inteira e pesam mais que o que o usuário escreve. Moram num arquivo (ADR-0003): [instrucoes-do-sistema.md](../../src/AssistenteDoPorto.Nucleo/instrucoes-do-sistema.md).
- **`messages`**: a conversa, alternando `user` e `assistant`, terminando numa pergunta do usuário.
- **`thinking`** e **`output_config.effort`**: o raciocínio (seção 7).
- **`fallbacks`**: o que fazer se o modelo recusar (seção 10).
- **`stream`**: o SDK põe `true` porque chamamos `CreateStreaming`.

Repare no que **não** está lá: `temperature`. Nos modelos atuais ela foi retirada e dá erro 400. Quem vem de tutoriais antigos estranha.

## 5. A API não tem memória

Na segunda pergunta, o pedido leva a conversa inteira:

```json
"messages": [
  { "role": "user", "content": "O que é o OGMO?" },
  { "role": "assistant", "content": [
      { "type": "thinking", "thinking": "", "signature": "..." },
      { "type": "text", "text": "O OGMO é o Órgão Gestor de Mão de Obra..." }
  ]},
  { "role": "user", "content": "E quem paga o avulso?" }
]
```

Quem guarda isso é a `Conversa`, no núcleo (ADR-0002). Dois detalhes que derrubam muita implementação:

1. **A resposta do assistente volta em blocos, não só o texto.** O bloco `thinking` tem uma assinatura, e a API exige que ele volte exatamente como saiu. Por isso `MensagemDoAssistente` guarda `BlocosOriginais` além do `Texto`, e o adaptador os devolve com `new BetaContentBlockParam(bloco)`, sem tocar no JSON.
2. **A conversa só cresce no fim.** Quando uma resposta não vem (recusa, queda, Ctrl+C), a pergunta sai do histórico (`DesfazerPerguntaSemResposta`). Senão a próxima pergunta ficaria colada nela, duas falas `user` seguidas.

E a consequência no bolso: **cada pergunta paga a leitura de toda a conversa anterior**. A seção 9 faz a conta.

## 6. Streaming: a resposta chegando pela rede

Sem streaming, o programa espera a resposta inteira, que pode levar dezenas de segundos, e a conexão corre risco de cair por tempo. Com streaming, a API manda **eventos** (Server-Sent Events, SSE) conforme gera.

Abra [resposta-normal.sse](../../tests/AssistenteDoPorto.Claude.Testes/gravacoes/resposta-normal.sse). É exatamente o que passa pela rede (com dados inventados):

```
event: message_start          ← abre a mensagem: id, modelo, tokens de entrada
event: content_block_start    ← abre o bloco 0, de raciocínio
event: content_block_delta    ← a assinatura do raciocínio (signature_delta)
event: content_block_stop
event: content_block_start    ← abre o bloco 1, de texto
event: content_block_delta    ← "O OGMO é o Órgão Gestor de Mão de Obra. "   (text_delta)
event: ping                   ← só para manter a conexão viva
event: content_block_delta    ← "Ele organiza a escala dos avulsos."
event: content_block_stop
event: message_delta          ← o motivo da parada (end_turn) e os tokens de saída
event: message_stop
```

No código ([ModeloClaude.cs](../../src/AssistenteDoPorto.Claude/ModeloClaude.cs)):

- `client.Beta.Messages.CreateStreaming(parametros)` abre o streaming.
- `.CollectAsync(new BetaMessageContentAggregator())` deixa cada evento passar e, ao mesmo tempo, monta a mensagem final. No fim, `agregador.Message()` devolve a mensagem inteira, com blocos e uso, sem precisarmos juntar os pedaços à mão.
- Para cada evento, `TryPickContentBlockDelta` e `TryPickText` / `TryPickThinking` dizem se é um pedaço de texto ou de raciocínio. O resto (`ping`, `content_block_start`) o adaptador ignora.

Um detalhe de C#: não se pode usar `yield return` dentro de um `try` que tem `catch`. Como o adaptador precisa traduzir os erros do SDK *e* repassar os eventos, ele move o enumerador à mão (`Proximo`), com o `try` só em volta do `MoveNextAsync`.

### Erro no meio do caminho

Veja [erro-no-meio.sse](../../tests/AssistenteDoPorto.Claude.Testes/gravacoes/erro-no-meio.sse): o texto começou a chegar e veio um `event: error` (`overloaded_error`). O status HTTP já era 200, porque o cabeçalho saiu antes. O SDK não tenta de novo nesse caso: o erro vira `AnthropicSseException`, e o adaptador olha o *tipo* do erro para saber o que dizer. O teste `Um_erro_no_meio_do_streaming_vira_falha_depois_do_texto_que_ja_chegou` cobre isso.

## 7. Raciocínio e esforço

O `claude-opus-5-6` sempre raciocina antes de responder. O modo é **adaptativo**: o modelo decide quanto pensar, conforme a dificuldade. Você controla a intensidade pelo **esforço**: `low`, `medium` (o padrão deste modelo), `high`, `xhigh` e `max`.

Mais esforço quer dizer mais tokens de raciocínio, e portanto:

- mais **tempo** até a primeira palavra (o raciocínio vem antes do texto);
- mais **custo** (raciocínio é cobrado como saída, US$ 20 por milhão);
- respostas melhores **em problemas difíceis**. Numa pergunta simples, esforço alto quase sempre é dinheiro jogado fora.

Por padrão o raciocínio vem **omitido**: o bloco `thinking` chega vazio, só com a assinatura. Você paga por ele mesmo sem ver. Com `--raciocinio` (ou `/raciocinio` no meio da conversa), o pedido leva `display: "summarized"` e o modelo devolve um resumo do que pensou. Compare [raciocinio-resumido.sse](../../tests/AssistenteDoPorto.Claude.Testes/gravacoes/raciocinio-resumido.sse) com a gravação normal: só muda o `thinking_delta`.

## 8. Latência: os dois números

Depois de cada resposta, o terminal mostra algo assim:

```
[4,2 s até a primeira palavra, 9,8 s no total. 812 tokens de entrada, 240 de saída. US$ 0,0080; na sessão, US$ 0,0080.]
```

São dois tempos diferentes, e cada um responde a uma pergunta:

- **Até a primeira palavra** (*time to first token*): quanto a pessoa espera olhando para a tela vazia. É o que ela *sente*. O raciocínio pesa aqui.
- **Total**: quanto a resposta inteira leva. Importa para quem processa em lote, ou quando a resposta é longa.

O `Cronometro` mede os dois com um `TimeProvider`. Em produção é o relógio do sistema; no teste é o `RelogioDeTeste`, que só anda quando o teste manda. Assim o teste afirma "a primeira palavra chegou em 2 segundos" sem esperar 2 segundos.

O `TokensPorSegundo` usa o tempo total e os tokens de saída *incluindo o raciocínio*. Ele mede a vazão do pedido inteiro, não a velocidade de leitura.

## 9. Custo

A API não diz quanto custou. Ela diz quantos tokens de cada tipo usou, e o programa faz a conta (ADR-0005):

```
custo = (entrada × 4 + saída × 20 + lidos do cache × 0,20 + gravados no cache × 5) / 1.000.000   [US$, claude-opus-5-6]
```

Exemplo: uma pergunta com 800 tokens de entrada e 300 de saída custa `(800 × 4 + 300 × 20) / 1.000.000 = US$ 0,0092`. Quase um centavo de dólar. A saída pesa mais: 300 tokens de saída custam quase o dobro de 800 de entrada.

Agora a conversa. Suponha que cada pergunta acrescente uns 330 tokens ao histórico (a pergunta e a resposta). A décima pergunta leva os 800 do começo mais 9 × 330 do histórico:

| | Entrada total | Saída total | Custo |
|---|---|---|---|
| 10 perguntas numa conversa só | 800 × 10 + 330 × (0 + 1 + … + 9) = 22.850 | 3.000 | ≈ US$ 0,151 |
| 10 conversas de uma pergunta (`/nova` a cada uma) | 8.000 | 3.000 | ≈ US$ 0,092 |

A conversa longa custa 65% a mais, e a diferença cresce com o quadrado do número de perguntas. Duas saídas, que vêm nas próximas partes: o **cache de prompt** (Parte 8), que cobra 5% do preço pela parte repetida, e **mandar menos contexto** (Parte 3, que manda só os trechos certos da norma).

Os números da tabela são um exemplo. Os de verdade aparecem no `/custo`.

## 10. Quando a resposta não vem

| O que houve | Como chega | O que o programa faz |
|---|---|---|
| Sem credencial | HTTP 401 | Diz para entrar com `ant auth login` ou definir `ANTHROPIC_API_KEY` |
| Sem créditos | Erro com "credit balance" na mensagem | Diz para comprar créditos no Console |
| Muitos pedidos | HTTP 429 | O SDK tenta de novo sozinho, esperando entre as tentativas. Se ainda falhar, pede para esperar |
| API sobrecarregada | HTTP 529 ou 5xx | O SDK tenta de novo. Se ainda falhar, pede para tentar depois |
| Erro no meio do streaming | `event: error`, HTTP 200 | Sem nova tentativa; o texto que chegou fica na tela, a pergunta sai da conversa |
| Pedido malformado | HTTP 400 | É erro do código, não do usuário: mostra a mensagem da API |
| Sem rede | Exceção de rede | Pede para conferir a internet |
| Ctrl+C | Cancelamento | Para a resposta; a pergunta sai da conversa; o programa continua |
| Recusa | HTTP 200, `stop_reason: "refusal"` | Com a reserva ligada, outro modelo tenta antes. Se ainda recusar, mostra a explicação |
| Resposta cortada | `stop_reason: "max_tokens"` | Avisa que cortou |

Repare: **recusa e corte não são erros HTTP**. A resposta vem com 200, e só o `stop_reason` diz o que houve. Ler o texto sem olhar o motivo é um erro clássico.

O adaptador traduz tudo isso para `FalhaDoModelo` com um `TipoDeFalha`, da exceção mais específica para a mais geral (`ModeloClaude.Traduzir`). O núcleo e o terminal nunca veem uma exceção da Anthropic.

### A reserva (fallback)

Com `fallbacks: "default"` e o beta `server-side-fallback-2026-07-01`, se o `claude-opus-5-6` recusar, a própria API passa o pedido ao modelo indicado para aquela categoria de recusa, dentro do mesmo pedido. A resposta diz quem respondeu (`model`), e o terminal avisa quando foi outro. Veja [modelo-de-reserva.sse](../../tests/AssistenteDoPorto.Claude.Testes/gravacoes/modelo-de-reserva.sse).

## 11. Credenciais

A chave nunca aparece no código. `new AnthropicClient()` procura a credencial sozinho, nesta ordem: `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, um perfil do `ant` e, por fim, o login feito com `ant auth login`. Ver o [README](../../README.md#credenciais).

---

## Exercícios

Cada um custa centavos. Rode o `/custo` antes e depois.

1. **Esforço.** Faça a mesma pergunta com `--esforco low` e com `--esforco high`. Compare o tempo até a primeira palavra, os tokens de saída e a qualidade. Para uma pergunta simples, valeu?
2. **Raciocínio.** Ligue o `/raciocinio` e faça uma pergunta ambígua ("posso trocar de turno?"). O que o modelo considerou?
3. **O preço da memória.** Faça cinco perguntas seguidas e anote os tokens de entrada de cada uma. Depois faça as mesmas com `/nova` entre elas. Confira com a tabela da seção 9.
4. **Interromper.** Peça uma resposta longa ("explique a NR-29 inteira") e aperte Ctrl+C no meio. Faça outra pergunta: a conversa continua?
5. **Ler o fio.** Abra as cinco gravações em `tests/AssistenteDoPorto.Claude.Testes/gravacoes/` e diga, para cada uma, o que o assistente vai mostrar. Depois rode `dotnet test` e confira.
6. **Código: `--max-tokens`.** Adicione a opção em [Argumentos.cs](../../src/AssistenteDoPorto.Terminal/Argumentos.cs), com teste. Rode com `--max-tokens 200` numa pergunta difícil. O que acontece, e por quê? (Dica: o raciocínio conta dentro do teto.)
7. **Código: uma gravação nova.** Escreva `cortada.sse`, uma resposta que para com `"stop_reason":"max_tokens"`, e um teste no adaptador que confira o `MotivoDeParada.LimiteDeTokens`.

## O que vem na Parte 2

Hoje a resposta é texto livre, bom para gente ler e ruim para programa usar. Na Parte 2, o trabalhador escreve uma requisição do jeito dele ("preciso de 2 ternos de estiva no 35 amanhã de manhã") e o assistente devolve dados validados: categoria, quantidade, cais, período. Saída estruturada com esquema JSON, e o que fazer quando o modelo não cumpre o esquema.
