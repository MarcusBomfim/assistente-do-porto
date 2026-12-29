# ADR-0010 — O esquema nasce do domínio, e é conferido no build

**Status:** aceita

## Contexto

O esquema JSON lista categorias, turnos e funções. O código também. Se os dois forem escritos à parte, um dia alguém acrescenta uma função no catálogo e esquece o esquema, ou o contrário, e o modelo devolve um valor que o código não conhece (ou nunca devolve um que o código espera).

E a API não aceita qualquer esquema: palavras como `minimum` e `maxLength` não são suportadas, e uma que nem é de JSON Schema, como `nullable`, dá erro 400 nos modelos atuais. Esse erro só apareceria quando alguém rodasse de verdade.

## Decisão

- `EsquemaDaRequisicao.Criar()` monta o esquema em C# a partir dos tipos: `Categoria`, `Turno` e `CatalogoDeFuncoes`. Os nomes no JSON saem da mesma política de nomes (`snake_case`) que o `RascunhoDeRequisicao` usa para ler a resposta.
- Os testes (`EsquemaDaRequisicaoTestes`) conferem:
  - que todo objeto tem `additionalProperties: false` e todos os campos em `required`;
  - que nenhuma palavra fora do que a API aceita aparece (`minimum`, `maximum`, `multipleOf`, `minLength`, `maxLength`, `nullable`);
  - que as listas do esquema são as do domínio;
  - que um JSON no formato do esquema vira um rascunho.
- O comando `/esquema` mostra o esquema gerado, para estudar.

## Consequências

- Acrescentar uma função ao catálogo atualiza o esquema sozinho.
- O esquema não é um arquivo para ler direto no repositório; quem quer vê-lo roda `/esquema` ou lê o texto de estudo.
- O catálogo de funções é de exemplo. Um catálogo de verdade viria da convenção coletiva, como dado, e o esquema continuaria nascendo dele.
