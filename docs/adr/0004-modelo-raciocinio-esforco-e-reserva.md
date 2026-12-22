# ADR-0004 — O modelo, o raciocínio, o esforço e a reserva

**Status:** aceita

## Contexto

Quatro escolhas definem cada pedido:

1. **O modelo.** `claude-opus-5-6` é o mais capaz da família Opus atual. Custa US$ 4 por milhão de tokens de entrada e US$ 20 por milhão de saída. Exige que a organização no Console aceite a retenção de dados de 30 dias.
2. **O raciocínio.** Neste modelo o raciocínio não se desliga: `{"type":"disabled"}` dá erro 400. O modo é o adaptativo: o modelo decide quanto pensar. Por padrão o raciocínio vem *omitido* (o bloco `thinking` chega vazio), o que parece uma pausa antes do texto.
3. **O esforço** (`output_config.effort`: `low`, `medium`, `high`, `xhigh`, `max`). É a alavanca de quanto o modelo pensa e, portanto, de tempo e custo. O padrão deste modelo é `medium`.
4. **A recusa.** Os classificadores de segurança podem recusar um pedido: HTTP 200, `stop_reason: "refusal"`. Com o beta `server-side-fallback-2026-07-01` e `fallbacks: "default"`, a API passa o pedido recusado ao modelo indicado para aquela categoria, no mesmo pedido.

`temperature`, `top_p` e `top_k` foram retirados destes modelos: mandar qualquer um dá erro 400.

## Decisão

- Modelo `claude-opus-5-6`, trocável por `--modelo`.
- `thinking: {type: "adaptive"}`, com `display: "summarized"` quando o usuário pede (`--raciocinio` ou `/raciocinio`), para estudar como o modelo chegou à resposta.
- Esforço `medium` escrito no pedido, mesmo sendo o padrão: o pedido diz o que pede. Trocável por `--esforco`.
- `max_tokens` de 64 mil. É um teto, não uma cota: cobra-se o que for usado. Teto baixo corta a resposta (e o raciocínio conta dentro dele).
- Reserva ligada: `Betas = ["server-side-fallback-2026-07-01"]` e `Fallbacks = new Default()`. Por isso o adaptador usa o ponto beta do SDK (`client.Beta.Messages`).
- O fim da resposta diz quem respondeu (`ModeloQueRespondeu`); o terminal avisa quando foi a reserva, e o custo é calculado com o preço dela.
- Recusa sem reserva possível: o terminal mostra a explicação, a pergunta sai da conversa e o custo conta.

## Consequências

- Esforço e modelo viram variáveis de experimento. A Parte 4 mede qual combinação responde bem pelo menor custo; até lá, o padrão é o recomendado.
- O ponto beta pode mudar de forma; o adaptador isola isso (ADR-0001).
- Organizações com retenção zero de dados não usam este modelo: troque por `--modelo claude-opus-5-5`.
