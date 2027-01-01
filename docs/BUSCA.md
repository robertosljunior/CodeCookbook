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

## Ordenação proposta

- Montar um índice em memória ao carregar as receitas. Pré-calcular texto normalizado, tokens, sinônimos e nomes de API. Atualizar o item ao editar. Em português, ignorar caixa e acentos na busca. Preservar forma técnica e forma segmentada de `row_number`, `left_anti`, `spark.table` e `groupBy`. Manter o código original intacto.
- Consultar em ordem de relevância. Correspondência completa de título, alias ou função principal vem primeiro. Depois, todos os termos significativos presentes no título ou aliases, prefixos, tags, resumo e por último o corpo do código. Permitir termos em ordem diferente. Ignorar palavras de ligação na busca por tokens, mantendo frases completas para a comparação exata.
- Se faltarem resultados, tentar uma edição de distância para termos de pelo menos cinco caracteres, com candidatos limitados por tamanho. Não aplicar correção aproximada a filtros, parâmetros ou expressões literais. Exemplos de termos curtos exatos incluem `sql`, `lag` e `cdc`.
- Dentro da mesma faixa usar cobertura, proximidade, preferência de destino e linguagem, favorito, uso recente e ID estável. O histórico nunca deve tirar uma resposta exata do topo em favor de uma parcial.
- Não depender de embeddings, conexão, serviço de IA ou banco externo. Medir antes de introduzir outras dependências. Usar cancelamento ou número de geração para descartar resultados atrasados. A ação de copiar sempre corresponde à consulta e à seleção atuais.

## Prova reproduzível

[busca.json](exemplos/busca.json) contém 30 consultas de ordenação e 14 cenários de filtros, preferência ou ausência. Usar o catálogo real do P0, sem receitas artificiais no teste de relevância. Cada `first` indica o primeiro ID esperado e implica presença no top 3. Verificar também a saída e os demais critérios quando especificados. Nunca codificar exceções por consulta no motor.

- Aceite de relevância proposto para as 30 consultas iniciais — pelo menos 27 em primeiro lugar e todas entre as três primeiras. Os 14 cenários adicionais devem passar integralmente, inclusive a exclusão de escritas. Relatar IDs e ordem observada nas falhas. Ampliar com perguntas inéditas após o primeiro uso.
- Desempenho proposto — aplicação já aberta na bandeja, p95 de até 150 ms do atalho ao foco. Busca com 5.000 tarefas sintéticas em Release, p95 de até 50 ms no motor e até 100 ms da tecla à lista renderizada. São metas a medir. Não há medição nesta fase.
- Para medir, usar 10 aquecimentos e pelo menos 100 consultas, incluindo curtas, longas, erros e filtro sem resultado. Registrar máquina, versão, modo, corpus, p50, p95 e pior caso. Medir abertura fria à parte. Testar digitação rápida, apagar e alternar filtros enquanto uma consulta ainda está rodando.
