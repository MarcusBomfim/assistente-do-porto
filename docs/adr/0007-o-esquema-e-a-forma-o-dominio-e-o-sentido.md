# ADR-0007 — Saída estruturada: o esquema é a forma, o domínio é o sentido

**Status:** aceita

## Contexto

Na Parte 2, o operador escreve a requisição do jeito dele ("2 ternos de estiva amanhã de manhã no Atlântico Sul, berço 4") e o sistema precisa de dados: categoria, dia, turno, navio, local, ternos e vagas.

Há três jeitos de tirar JSON de um modelo:

1. **Pedir nas instruções** ("responda só com JSON"). Funciona quase sempre, e "quase" é o problema: às vezes vem um texto antes, um bloco de código em volta, uma chave com outro nome ou um campo a menos.
2. **Uma ferramenta com `strict: true`**, cujo argumento é o objeto. Serve quando o modelo escolhe entre agir e responder; aqui não há escolha. E nestes modelos não dá para *obrigar* o uso da ferramenta (`tool_choice` forçado dá erro 400).
3. **Saída estruturada** (`output_config.format` com `json_schema`). O servidor compila o esquema numa gramática e, a cada token, só deixa o modelo escolher tokens que mantêm o JSON dentro do esquema. Se a resposta termina normalmente (`end_turn`), o JSON é válido e segue o esquema.

Mas o esquema que a API aceita é limitado: não tem `minimum`, `maximum`, `minLength`, `pattern` nem regras entre campos. Ele não consegue dizer que a quantidade é pelo menos 1, que o dia não passou ou que o pedido é de uma categoria só.

## Decisão

- Saída estruturada (opção 3), pelo `ResponderEmJson` da porta.
- Duas camadas, cada uma com o que sabe fazer:
  - **O esquema garante a forma**: os campos, os tipos, os valores possíveis de categoria, turno e função, o formato da data.
  - **O `ValidadorDeRequisicao` garante o sentido**: quantidades, datas, período já começado, categorias misturadas, função repetida e se cada valor está mesmo no texto (ADR-0008).
- O resultado é uma `RequisicaoLida` com `Pendencias`, todas de uma vez, cada uma escrita como pergunta para o operador.

## Consequências

- O código nunca recebe um JSON quebrado quando a resposta termina bem. O que sobra é verificar o que o JSON *diz*.
- As regras de negócio ficam em C#, testadas, e não no humor do modelo. Mudar uma regra é mudar o validador, sem mexer nas instruções.
- O primeiro pedido com um esquema novo demora mais (o servidor compila a gramática); os seguintes usam o cache de 24 horas.
- Quando a saída não consegue cumprir o esquema, a resposta vem com `stop_reason: "schema_enforcement_failed"`, é cobrada e não serve. O leitor joga fora e tenta mais uma vez (ADR-0009).
