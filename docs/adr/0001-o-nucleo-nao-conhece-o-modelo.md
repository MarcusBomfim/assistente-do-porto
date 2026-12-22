# ADR-0001 — O núcleo não conhece o modelo

**Status:** aceita

## Contexto

O assistente vai crescer em oito partes: saída estruturada, busca nas normas (RAG), avaliações, ferramentas, agentes, segurança e produção. Em quase todas, o que muda é *o que fazemos com a resposta*, não *como falamos com a API*. E a API muda por conta própria: o SDK da Anthropic sai com versão nova quase toda semana, e os nomes dos tipos dele (`BetaMessage`, `BetaRawMessageStreamEvent`, `BetaContentBlockParam`) são dele, não do porto.

Se o caso de uso chamar o SDK direto, cada teste do caso de uso precisa de uma API (de verdade, que cobra, ou falsa, que dá trabalho), e cada atualização do SDK espalha mudança pelo código inteiro.

## Decisão

Portas e adaptadores (arquitetura hexagonal), em três projetos:

| Projeto | O que tem | Depende de |
|---|---|---|
| `AssistenteDoPorto.Nucleo` | A conversa, o caso de uso `Assistente`, o custo, o cronômetro e a porta `IModeloDeLinguagem` | Nada além do .NET |
| `AssistenteDoPorto.Claude` | `ModeloClaude`, o adaptador que implementa a porta com o SDK oficial | Núcleo e o pacote `Anthropic` |
| `AssistenteDoPorto.Terminal` | O programa: lê a pergunta, mostra a resposta | Núcleo e Claude |

A porta fala a língua do núcleo: um `PedidoAoModelo` entra, e saem `TrechoDeTexto`, `TrechoDeRaciocinio` e, por último, uma `RespostaCompleta`. Erros do SDK viram `FalhaDoModelo` com um `TipoDeFalha`.

O `Program.cs` do terminal é o único lugar onde as peças se conhecem (a *composition root*).

Um teste (`ArquiteturaTestes`) falha se o núcleo passar a referenciar qualquer assembly `Anthropic*`.

## Consequências

- O núcleo se testa com um modelo de mentira, em milissegundos e sem rede.
- Trocar o SDK, a versão dele ou até o fornecedor mexe num projeto só.
- Há uma camada a mais para manter: cada campo novo da API que o núcleo precise (na Parte 5, as chamadas de ferramenta) passa pela porta. É o preço de saber exatamente o que o núcleo usa.
- A porta guarda os blocos da resposta como `JsonElement`, sem interpretar (ADR-0002). É um vazamento consciente: o núcleo carrega o JSON, mas não o lê.
