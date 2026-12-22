# ADR-0006 — Os testes não chamam a API

**Status:** aceita

## Contexto

Cada chamada à API custa dinheiro, demora segundos e responde diferente a cada vez. Teste que depende disso é caro, lento e instável, e não roda no CI sem uma chave.

Ao mesmo tempo, o adaptador precisa ser testado contra o formato real: os eventos do streaming, o JSON do pedido, os códigos de erro.

## Decisão

Três níveis, nenhum com rede:

1. **Núcleo**: um `ModeloDeMentira` segue um roteiro de eventos, e um `RelogioDeTeste` (um `TimeProvider`) só anda quando o teste manda. Assim dá para afirmar "a primeira palavra chegou em 2 segundos" sem esperar 2 segundos.
2. **Adaptador**: o `AnthropicClient` de verdade recebe um `HttpClient` com a `ApiDeMentira`, um `HttpMessageHandler` que guarda cada pedido e responde com uma gravação SSE de `tests/AssistenteDoPorto.Claude.Testes/gravacoes/`. O teste confere o JSON que o SDK montou (modelo, esforço, raciocínio, reserva, histórico) e o que o adaptador fez com cada evento.
3. **Terminal**: a sessão lê de um `StringReader` e escreve num `StringWriter`.

As gravações seguem o formato documentado dos eventos (`message_start`, `content_block_start`, `content_block_delta`, `message_delta`, `message_stop`, `ping`, `error`). Elas foram escritas à mão, com dados inventados.

## Consequências

- Os 50 testes rodam em uns 3 segundos, de graça, no CI.
- Uma gravação pode ficar velha se a API mudar o formato. A defesa é rodar o programa de verdade de vez em quando; na Parte 4, as avaliações fazem isso de forma organizada, com custo medido.
- Ler as gravações é a melhor forma de entender o streaming: elas são o que passa pela rede.
