# ADR-0008 — Nulo em vez de inventar, e cada valor com o trecho de onde saiu

**Status:** aceita

## Contexto

O modelo é treinado para ser útil, e um esquema com um campo `dia` obrigatório pede um dia. Se o operador não escreveu o dia, um modelo apertado tende a preencher algum: o de hoje, o de amanhã. Na escala do porto, uma requisição com o dia errado manda gente trabalhar no período errado.

A saída estruturada garante que o campo existe, não que ele é verdadeiro.

## Decisão

- **Todo campo é obrigatório e pode ser `null`.** Obrigatório para o modelo ter de dizer, campo por campo, o que achou. Anulável para "não está no texto" ter lugar no esquema. Sem esse lugar, a única saída que cumpre o esquema é inventar.
- **Todo valor vem com o `trecho`**, as palavras do texto de onde saiu, copiadas ao pé da letra.
- **O código confere o trecho** (`ValidadorDeRequisicao.Contem`): o trecho tem de estar no texto do operador. A comparação ignora caixa, acento, pontuação e espaços repetidos, porque o modelo às vezes arruma uma vírgula, mas não aceita uma palavra trocada. Trecho que não está no texto vira pendência: "Não achei 'navio Mar Azul' no texto."
- A normalização usa a forma Unicode KD, e não a D: a KD desfaz também "º" em "o" ("Nº 4" e "no 4" ficam iguais). Um teste pegou isso.
- **O que fica ambíguo vai em `duvidas`**, que o terminal mostra ao operador.
- **Função fora do catálogo vira `Outra`**, com o nome como escrito, e pendência. O catálogo não cresce por palpite do modelo.

## Consequências

- Uma invenção do modelo deixa de ser silenciosa: ou ela vem sem trecho que exista no texto, e o código pega, ou ela vem com um trecho que existe, e o operador vê de onde saiu.
- O trecho não pega tudo. "Amanhã" está no texto; se o modelo calcular a data errada a partir de "amanhã", o trecho confere e a data está errada. Por isso o terminal mostra o dia com o dia da semana, para o operador conferir, e a Parte 4 mede a taxa de datas erradas.
- O JSON fica maior (um trecho por campo), e saída custa caro. Para uma requisição, são umas dezenas de tokens a mais, e vale.
