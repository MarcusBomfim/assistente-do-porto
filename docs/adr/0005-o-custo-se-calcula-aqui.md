# ADR-0005 — O custo se calcula aqui, a partir do uso

**Status:** aceita

## Contexto

A API não devolve quanto o pedido custou. Ela devolve o *uso*: `input_tokens`, `output_tokens`, `cache_read_input_tokens` e `cache_creation_input_tokens`. Cada tipo tem um preço, e os preços mudam com o tempo e com o modelo. O raciocínio é cobrado como saída, mesmo quando vem omitido.

Saber o custo de cada pergunta é parte de projetar com IA: é ele que decide se uma ideia cabe no orçamento.

## Decisão

- `TabelaDePrecos` guarda os preços por milhão de tokens de cada modelo, com a data em que foram conferidos na página oficial (`ConferidaEm`).
- O custo é `Σ tokens × preço / 1.000.000`, em `decimal` (dinheiro não vai em `double`).
- O Haiku 5.5 tem dois preços: até 100 mil tokens de prompt e acima disso. O tamanho do prompt soma a entrada normal e a do cache, como a página de preços manda.
- Modelo fora da tabela dá custo desconhecido (`null`), não zero. A sessão marca que o total está incompleto.
- A sessão soma todos os pedidos, inclusive os recusados: eles também são cobrados.

## Consequências

- O custo mostrado é uma estimativa fiel ao uso, não a fatura. A fatura do Console é a fonte da verdade; a diferença aparece se o preço mudar e a tabela não.
- Preço muda: quem atualiza a tabela atualiza a data junto.
- Na Parte 8, o mesmo cálculo vai para a telemetria (custo por pergunta, por dia).
