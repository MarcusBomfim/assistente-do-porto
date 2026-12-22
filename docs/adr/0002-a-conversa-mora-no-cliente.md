# ADR-0002 — A conversa mora no cliente, e os blocos voltam como vieram

**Status:** aceita

## Contexto

A API de Mensagens não tem estado: ela não lembra a pergunta anterior. Cada pedido precisa levar a conversa inteira (`messages`), e o modelo lê tudo de novo a cada vez. Quem guarda a conversa é o programa.

A resposta do `claude-opus-5-6` não é só texto. Ela vem em *blocos*: um bloco `thinking` (o raciocínio, com uma assinatura criptográfica) e um ou mais blocos `text`. A API exige que, na pergunta seguinte, os blocos de raciocínio voltem exatamente como saíram, com a assinatura. Se o histórico for editado (um bloco tirado, um texto mudado), o pedido é recusado com erro 400 ou o raciocínio anterior é descartado.

## Decisão

- `Conversa` guarda a alternância pergunta/resposta e não deixa duas perguntas seguidas.
- `MensagemDoAssistente` guarda dois campos: `Texto`, para mostrar e para as avaliações, e `BlocosOriginais`, os blocos como `JsonElement`, sem nenhuma mudança.
- O adaptador devolve esses blocos à API com `new BetaContentBlockParam(bloco)`, que reaproveita o JSON original.
- A conversa só cresce no fim (*append-only*). Quando a resposta não vem (falha, cancelamento, recusa), a última pergunta sai, para a próxima não ficar colada nela.

Um teste confere, bloco por bloco, que o JSON reenviado é igual ao recebido.

## Consequências

- O histórico sai fiel, e o cache de prompt (Parte 8) funciona: o prefixo da conversa não muda entre pedidos.
- O custo cresce com a conversa: a décima pergunta paga a leitura das nove anteriores. O `/nova` existe para isso; a Parte 8 traz o cache, que barateia essa releitura em 95%.
- A janela de contexto (1 milhão de tokens neste modelo) é o teto da conversa. Neste assistente, longe de chegar; nas partes com documentos, vamos medir.
