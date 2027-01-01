# Busca local e filtros

## Como alguém encontra uma tarefa

A mesma receita precisa responder a “último por chave”, “dedup” e “row_number”. Outra receita deve vencer para “chaves repetidas”. Quem quer investigar uma duplicidade pode perder informação se receber uma deduplicação.

| Entrada | Resposta esperada |
| --- | --- |
| `ultimo por chave` | Manter a última versão por chave, mesmo sem o acento |
| `duplicdas` | Encontrar chaves duplicadas, apesar da letra ausente |
| `databricks spark sql historico delta` | Histórico em Spark SQL, com o destino Databricks visível |
| `pysql duplicadas` | Chaves duplicadas em uma chamada Python a `spark.sql(...)` |
| `merge` com endpoint SQL do Lakehouse fixado | Nenhum resultado. Exibir a restrição e oferecer mudar o destino para Notebook Spark |
| `spark.table` | Ler uma tabela, acima de receitas que apenas usam a função no corpo |

## Interação

1. Digitar já pesquisa. Oferecer filtros clicáveis com contagem, sem exigir operadores. Exibir plataforma, destino e linguagem. Colocar categoria, efeito, favoritos e biblioteca pessoal sob “Filtros”. Permitir desfazer uma restrição de cada vez.
2. **Foco persistente** é uma preferência de ordenação. Padrão Fabric, Notebook Spark, PySpark. Opções Fabric, Databricks e Todos. Mostrar a variante realmente selecionada. Se uma tarefa só existir em outra saída, identificar a saída antes de copiar.
3. **Filtros explícitos** são restrições. Reconhecer nomes completos ou aliases isolados, com a expressão mais longa primeiro, como `spark sql` antes de `sql`. Tornar o filtro detectado um chip removível por Backspace ou clique. `sql` sozinho abrange S, Q e T. `pysql` significa Q, interpretação inicial ajustável. Manter `spark.sql(...)` como termo técnico pesquisável. Respeitar aspas para pesquisar texto literal. Não interpretar partes de nomes como `sql_cliente` como filtro.
4. Combinar categorias de filtro por interseção. Dentro de uma seleção múltipla usar união. Aplicar todos os critérios sobre **a mesma variante** antes de agrupar os resultados por tarefa. Se dois filtros explícitos forem incompatíveis, mostrar o conflito e a opção para remover um deles. Não mudar de dialeto automaticamente.
5. Busca vazia sem filtros mostra favoritos, recentes por última cópia e sugestões, sem repetição. Com filtros, exibir todos os compatíveis. Não registrar o texto das buscas. Limpar filtros mantém o texto e a preferência global.

## Ordenação

- Montar um índice em memória ao carregar as receitas. Pré-calcular texto normalizado, tokens, sinônimos e nomes de API. Atualizar o item ao editar. Em português, ignorar caixa e acentos na busca. Preservar forma técnica e forma segmentada de `row_number`, `left_anti`, `spark.table` e `groupBy`. Manter o código original intacto.
- Consultar em ordem de relevância. Correspondência completa de título, alias ou função principal vem primeiro. Depois, todos os termos significativos presentes no título ou aliases, prefixos, tags, resumo e por último o corpo do código. Permitir termos em ordem diferente. Ignorar palavras de ligação na busca por tokens, mantendo frases completas para a comparação exata.
- Se faltarem resultados, tentar uma edição de distância para termos de pelo menos cinco caracteres, com candidatos limitados por tamanho. Não aplicar correção aproximada a filtros, parâmetros ou expressões literais. Exemplos de termos curtos exatos incluem `sql`, `lag` e `cdc`.
- Dentro da mesma faixa usar cobertura, proximidade, preferência de destino e linguagem, favorito, uso recente e ID estável. O histórico nunca deve tirar uma resposta exata do topo em favor de uma parcial.
- Não depender de embeddings, conexão, serviço de IA ou banco externo. Medir antes de introduzir outras dependências. A ação de copiar sempre corresponde à consulta e à seleção atuais. A busca roda por inteiro antes da próxima tecla, então não há resultado atrasado a descartar.

### Regras que os testes exigiram

Os 44 casos iniciais passavam antes destas regras. Frases naturais, escritas sem conhecer os apelidos do catálogo, mostraram o que faltava.

- **Palavra desconhecida pesa pouco.** Em `fornecedores duplicados`, nenhuma receita fala de fornecedores. A palavra não esconde a resposta, e a paleta informa que não a encontrou.
- **Resposta parcial é sugestão.** Um resultado que só combina com parte da busca, ou que só aparece no resumo ou no código, entra em **Parecidas**. Se alguma receita responde a tudo, as parciais saem.
- **Filtro que esconde a resposta leva à lista vazia.** `merge` com o endpoint SQL não mostra outra receita no lugar. A paleta explica e oferece mudar o destino.
- **Uma palavra solta não responde a uma pergunta inteira.** `pedidos` sozinho não vale como `quais pedidos aparecem duas vezes`, a menos que nada mais combine.
- **Erro de digitação também é corrigido nos sinônimos**, com a mesma letra inicial. `vizualizar tabela` leva a ler uma tabela.
- **Título digitado por inteiro encontra a receita**, mesmo que contenha o nome de um filtro, como `Listar arquivos no Databricks`.
- **Termo que só existe no código abre a linguagem que o contém.** `COUNT_BIG` mostra a versão T-SQL, mesmo com preferência por PySpark. Um filtro explícito continua mandando.

## Prova reproduzível

[busca-ampliada.json](exemplos/busca-ampliada.json) guarda as consultas naturais usadas nos ajustes e nas medições abaixo, mais 45 tarefas que o catálogo não tem. O teste automático exige 95% em primeiro lugar e nenhuma resposta afirmativa para as ausentes.

[busca.json](exemplos/busca.json) contém 30 consultas de ordenação e 14 cenários de filtros, preferência ou ausência. Usar o catálogo real do P0, sem receitas artificiais no teste de relevância. Cada `first` indica o primeiro ID esperado e implica presença no top 3. Verificar também a saída e os demais critérios quando especificados. Nunca codificar exceções por consulta no motor.

- Aceite de relevância proposto para as 30 consultas iniciais — pelo menos 27 em primeiro lugar e todas entre as três primeiras. Os 14 cenários adicionais devem passar integralmente, inclusive a exclusão de escritas. Relatar IDs e ordem observada nas falhas. Ampliar com perguntas inéditas após o primeiro uso.
- Desempenho proposto — aplicação já aberta na bandeja, p95 de até 150 ms do atalho ao foco. Busca com 5.000 tarefas sintéticas em Release, p95 de até 50 ms no motor e até 100 ms da tecla à lista renderizada. Com o computador ocupado por outros programas, até 100 ms no motor também é aceitável, por decisão do responsável pelo projeto em 1º de janeiro de 2027. As medições estão em [Resultado medido](#resultado-medido).
- Para medir, usar 10 aquecimentos e pelo menos 100 consultas, incluindo curtas, longas, erros e filtro sem resultado. Registrar máquina, versão, modo, corpus, p50, p95 e pior caso. Medir abertura fria à parte. Testar digitação rápida, apagar e alternar filtros enquanto uma consulta ainda está rodando.

## Resultado medido

### Relevância

A busca foi medida com frases escritas por agentes de IA que não viram os apelidos do catálogo. Elas ainda não substituem perguntas de pessoas reais. O motor anterior é o que já passava nos 44 casos iniciais. Um acerto é a receita esperada em primeiro lugar.

| Conjunto | Motor anterior | Motor atual |
| --- | --- | --- |
| 30 casos de `busca.json` | 30 | 30 |
| 14 cenários de filtro de `busca.json` | 14 | 14 |
| 96 perguntas às cegas, usadas nos ajustes | 77 | 96 |
| **48 perguntas às cegas, reservadas e medidas uma única vez** | 37 | **43** |
| 55 perguntas com nomes de negócio, como “fornecedores” | 49 | 55 |
| 45 tarefas que o catálogo não tem | 1 resposta afirmativa | 0 respostas afirmativas |

A linha das 48 reservadas é a melhor estimativa para perguntas novas. Entre as três primeiras posições, foram 45 de 48. Em duas das cinco que não ficaram em primeiro lugar, a regra dos filtros exige esse resultado: a pessoa escreveu `pyspark` ou `tsql`, e a receita não tem essa saída. Depois da medição, essas perguntas entraram no conjunto de regressão e deixaram de ser inéditas.

Ao digitar letra por letra todas as consultas, 273 de 4.967 estados ficam sem resultado. Antes eram 845.

### Desempenho

Medido em Release em 1º de janeiro de 2027, em um notebook com Core i5-7200U de 2 núcleos e 32 GB, Windows 11 e .NET 10.0.16, com as 12 receitas reais e 5.000 sintéticas.

| Medida | Condição | p50 | p95 | Pior | Meta de p95 |
| --- | --- | --- | --- | --- | --- |
| Motor, por consulta | Outros programas usando 84% do processador | 8 ms | 46 ms | 90 ms | 50 ms, cumprida |
| Da tecla à lista desenhada | Outros programas usando 95% do processador | 231 ms | 1.026 ms | 2.410 ms | 100 ms, **não cumprida** |
| A mesma medida, com 200 receitas em vez de 5.000 | Outros programas usando 96% do processador | 206 ms | 1.091 ms | 3.200 ms | Não se aplica |
| A mesma medida, em uma versão anterior | Carga de 15% a 21% no início, que subiu durante a medida | 32 ms | 105 ms | 164 ms | 100 ms, **não cumprida** |
| A mesma medida, antes das regras para frases naturais | Computador livre | 22 ms | 90 ms | 165 ms | 100 ms, cumprida |

A versão final não foi medida na janela com o computador livre, então a meta de 100 ms da tecla à lista não está comprovada. Com 200 ou 5.000 receitas o tempo foi parecido, o que indica que a demora veio da disputa pelo processador e não do tamanho da biblioteca. A medição usa uma janela oculta, sem a prioridade que o Windows dá à janela em uso.

Para repetir, feche os outros programas e rode o comando `desempenho` descrito em [Progresso](PROGRESSO.md#como-repetir).
