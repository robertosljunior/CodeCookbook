# Catálogo e referências

O catálogo reúne **30 tarefas e 51 variantes**. O lote de 18 tarefas abaixo é exclusivo do notebook PySpark no Fabric.

## P0 · 12 tarefas, 33 variantes de saída

Cada linha representa um resultado. As letras indicam as variantes, todas presentes em `catalog/`. A matriz reduz o trabalho de revisão e permite testar a troca de linguagem desde a primeira versão. O mesmo corpo compatível com dois destinos conta como uma variante.

| Sigla | Saída | Destinos do P0 |
| --- | --- | --- |
| P | PySpark DataFrame API | Notebook Spark do Fabric e notebook Databricks com PySpark |
| S | Spark SQL | Célula SQL no notebook Spark do Fabric ou no notebook Databricks |
| Q | SQL em Python, com `spark.sql(...)` | Célula PySpark em ambos os notebooks |
| C | Scala com Spark | Célula Scala em notebook com suporte a Scala |
| T | T-SQL de leitura | Fabric Warehouse e SQL analytics endpoint do Lakehouse |

A UI escreve os nomes por extenso. Por padrão, o código deve ser colado em célula com a linguagem correspondente. Não prefixar magias de outro ambiente. O catálogo marca onde a variante se destina a rodar e separa a validação feita em cada runtime. Em uma sessão gerenciada, usar o objeto `spark` existente.

| ID | Tarefa | Saídas | Entradas | Termos de busca a incluir |
| --- | --- | --- | --- | --- |
| `spark.version` | Ver a versão do Spark | P, C | Nenhum | spark.version, versão spark, spark version |
| `table.read` | Ler uma tabela | P, S, Q, C, T | Tabela, limite opcional | spark.table, carregar tabela, select, ler tabela |
| `file.parquet` | Ler arquivos Parquet | P, C | Caminho | parquet, arquivo parquet, ler parquet |
| `quality.duplicates` | Encontrar chaves duplicadas | P, S, Q, T | Tabela, chaves | duplicadas, duplicados, chaves repetidas, duplicidade, quais pedidos aparecem duas vezes, group by having, duplicate keys |
| `quality.nulls` | Contar nulos por coluna | P, S, T | Tabela, colunas | contar nulos, nulos, null count, isnull |
| `window.latest` | Manter a última versão por chave | P, S, Q | Tabela, chaves, ordem, desempate | último por chave, ultima versao por chave, pegar mais recente, dedup, deduplicar, row_number, row number, latest per key |
| `join.missing` | Encontrar chaves sem correspondência | P, S | Esquerda, direita, chaves | left anti, left_anti, anti join, faltando na direita, sem correspondência |
| `agg.daily` | Contar registros por dia | P, S, T | Tabela, coluna temporal | por dia, volume diário, daily counts, group by date |
| `agg.top` | Listar os valores mais frequentes | P, S | Tabela, coluna, N | top n, mais frequentes, top 5, ranking |
| `delta.history` | Consultar o histórico Delta | S, Q | Tabela Delta | historico delta, versões delta, describe history, time travel history |
| `delta.merge` | Atualizar e inserir por chave no Delta | S, Q | Origem, destino, chaves, colunas de atualização | merge, merge delta, upsert, atualizar e inserir, carga incremental |
| `schema.inspect` | Ver o esquema de uma tabela | P, C, S | Tabela | printSchema, schema, tipos das colunas, estrutura tabela |

## Fabric · 18 tarefas do dia a dia

Estas 18 variantes usam somente o destino `fabric.notebook`. Todas são de leitura. O aplicativo apenas gera o texto. Cada JSON traz exemplos com saída exata e entradas a rejeitar quando há campos. Para usar um caminho relativo, anexe o lakehouse padrão à sessão Spark. Para outro lakehouse, copie a URI ABFS completa no Fabric. Use a raiz da tabela para Delta e uma pasta de arquivos avulsos para Parquet.

| ID | Tarefa | Saídas | Entradas | Termos de busca a incluir |
| --- | --- | --- | --- | --- |
| `fabric.context` | Ver o contexto da sessão | P | Nenhum | notebookutils.runtime.context, contexto da sessão |
| `onelake.abfss` | Montar o caminho ABFSS do lakehouse padrão | P | Nenhum | caminho abfs, montar abfss |
| `onelake.list` | Listar arquivos e pastas no OneLake | P | Pasta, Máximo de resultados | notebookutils.fs.ls, listar arquivos |
| `onelake.exists` | Verificar se um caminho existe | P | Arquivo ou pasta | notebookutils.fs.exists, arquivo existe |
| `onelake.head` | Espiar o início de um arquivo de texto | P | Arquivo de texto, Máximo de bytes | notebookutils.fs.head, ver cabeçalho |
| `onelake.size` | Medir o tamanho de uma pasta | P | Pasta | tamanho da pasta, volume em mib |
| `onelake.empty` | Localizar arquivos vazios | P | Pasta, Máximo de resultados | arquivos vazios, zero bytes |
| `onelake.extensions` | Resumir arquivos por extensão | P | Pasta, Máximo de resultados | arquivos por extensão, tipos de arquivo |
| `fabric.csv` | Ler arquivo CSV com cabeçalho | P | Arquivo ou pasta CSV, Máximo de resultados | ler arquivo csv, ler csv |
| `fabric.jsonl` | Ler JSON por linha | P | Arquivo ou pasta JSON Lines, Máximo de resultados | ler json, ler jsonl |
| `fabric.delta` | Ler Delta por caminho no OneLake | P | Raiz da tabela Delta, Máximo de resultados | ler delta por caminho, abrir delta |
| `fabric.parquetschema` | Inspecionar o esquema de arquivos Parquet | P | Pasta ou arquivo Parquet | schema parquet, esquema do parquet |
| `fabric.sourcefiles` | Contar linhas por arquivo Parquet | P | Pasta ou arquivo Parquet, Máximo de resultados | linhas por arquivo, registros por arquivo |
| `fabric.deltaversion` | Abrir uma versão Delta por caminho | P | Raiz da tabela Delta, Número da versão, Máximo de resultados | versionAsOf, ler versão delta |
| `fabric.distinct` | Contar valores distintos de uma coluna | P | Tabela, Coluna | contar distintos, quantos valores únicos |
| `fabric.dates` | Conferir o intervalo de datas | P | Tabela, Coluna de data ou hora | data mínima e máxima, menor e maior data |
| `fabric.blanks` | Contar textos em branco | P | Tabela, Coluna de texto | campos em branco, strings vazias |
| `fabric.numeric` | Resumir uma coluna numérica | P | Tabela, Coluna numérica | estatísticas descritivas, resumo numérico |

O limite de resultados controla o que é exibido. Listagens podem carregar todos os metadados do nível, e agregações podem ler o conjunto inteiro. As notas de cada variante descrevem essas diferenças.

Referências da Microsoft para [arquivos e diretórios](https://learn.microsoft.com/fabric/data-engineering/notebookutils/notebookutils-file-system), [contexto da sessão](https://learn.microsoft.com/fabric/data-engineering/notebookutils/notebookutils-runtime) e [endereços do OneLake](https://learn.microsoft.com/fabric/onelake/onelake-access-api).

## Resultado esperado e cuidados do P0

- **spark.version** — Valor da versão na sessão atual. Copiar sem formulário.
- **table.read** — Selecionar dados. Não presumir ordem das linhas. Limite válido e próprio de cada dialeto.
- **file.parquet** — Caminho tratado como string. Depende de acesso ao caminho pelo notebook.
- **quality.duplicates** — Uma linha por combinação repetida com a quantidade. Incluir grupos com nulos.
- **quality.nulls** — Uma contagem por coluna. Em tabela vazia retornar zero.
- **window.latest** — Ordem e desempate decrescentes, nulos por último. Explicitar a necessidade de ordem total. Evitar colisão de coluna auxiliar e removê-la da saída.
- **join.missing** — Retornar linhas da esquerda sem par. Declarar comportamento de NULL com igualdade comum.
- **agg.daily** — No Spark, agrupar pela data no fuso da sessão. Em T-SQL, usar a data gravada, sem conversão de fuso. Datas nulas formam um grupo próprio e dias sem registro não aparecem.
- **agg.top** — Contar e ordenar por frequência desc e valor asc para desempatar. Definir o tratamento dos nulos.
- **delta.history** — Mostrar operações e versões. Requer Delta.
- **delta.merge** — Escrita. Exigir revisão de chaves, colunas e compatibilidade antes de copiar.
- **schema.inspect** — Mostrar nomes e tipos. Usar o comando nativo do formato selecionado.

### Cuidados por destino

- **Nomes de tabelas** — No Spark do Fabric, `bronze.pedidos` pode ser `schema.tabela` ou `lakehouse.tabela`. Em T-SQL é sempre `schema.tabela`, e um Lakehouse sem schemas usa `dbo`. No Fabric, escrever o nome com as mesmas maiúsculas que o Explorer mostra. No Databricks, preferir `catálogo.schema.tabela`.
- **SQL analytics endpoint** — Somente leitura. Colunas de tipos sem suporte não aparecem, textos longos podem vir cortados em 8 KB e uma gravação recente no Lakehouse pode demorar a aparecer.
- **Databricks** — Scala não roda em serverless. Um notebook ligado a um SQL warehouse só executa células SQL e Markdown, então vale a saída Spark SQL.
- **Parquet** — `Files/...` é do Fabric e `/Volumes/...` é do Databricks. Os sinais `* ? [ ] { }` funcionam como curingas. Arquivos dentro de subpastas comuns ficam de fora.
- **Texto no lugar de data** — No Spark, um texto que não é data vira nulo ou erro, conforme o modo ANSI da sessão. Em T-SQL o comando falha, e um texto vazio conta como 1900-01-01.
- **MERGE no Fabric Warehouse** — A plataforma oferece o comando. Esta versão não inclui a variante por escopo. A interface não pode dizer que o Warehouse não suporta MERGE.

### Regras específicas de MERGE

Incluir uma receita de upsert simples para uma tabela Delta já existente. Só gerar código Spark SQL ou a chamada desse SQL pelo Python. Marcar o efeito `write` em ambas. Os campos de atualização são uma lista explícita, disjunta das chaves. Montar ON com todas as chaves e AND, UPDATE apenas dos campos informados e INSERT com as chaves e esses campos. Proibir origem igual ao destino após normalização. Nenhum DELETE, alteração de esquema automática ou curinga.

Na revisão, mostrar que a origem e o destino precisam ter no máximo uma linha por chave, chaves não nulas, tipos compatíveis e todos os campos obrigatórios do INSERT atendidos. Expor consulta de diagnóstico de chaves repetidas ou nulas, separada da escrita. Cópia do diagnóstico nunca deve carregar o MERGE junto. O programa não inspeciona tabelas. Não afirmar que a origem está validada. Explicar que atualizar por chave não resolve a ordem de eventos CDC.

Duas situações não geram erro e por isso precisam estar na revisão. Uma chave repetida na origem que ainda não existe no destino é inserida mais de uma vez, o que também vale para a primeira carga em uma tabela vazia. Uma chave nula é inserida de novo a cada execução. A comparação entre origem e destino usa só os nomes, então outro nome ou um atalho do OneLake ainda pode apontar para a mesma tabela.

Teste com origem `stg.pedidos`, destino `curado.pedidos`, chaves `loja_id, pedido_id` e campos `status, total`. Checar as duas condições de igualdade, ordem estável de quatro colunas no INSERT, só duas atribuições no UPDATE e nenhuma operação sobre linhas ausentes. Incluir teste com entradas iguais, lista vazia, chave repetida e campo também presente nas chaves. Bloquear cópia nesses casos.

## Curadoria

| Fonte | O que investigar | Aplicação no CodeCookbook |
| --- | --- | --- |
| [PySpark Cookbook de Isabekov](https://isabekov.github.io/pyspark-cookbook/) | O índice cobre desde operações de colunas até arrays, estruturas, junções, agregações, pivôs e janelas. Há exemplos com entrada e saída. | **Alta prioridade** para mapear tarefas e nomes de funções. Agrupar alternativas sob a mesma intenção. Escrever exemplos originais com antes e depois. Adaptar o uso da sessão Spark ao notebook gerenciado. |
| [Leonardo Afonso Amorim, Introdução ao Spark com Pyspark, Minicursos da ERAD-CO 2021, cap. 2](https://books-sol.sbc.org.br/index.php/sbc/catalog/download/80/346/605?inline=1) | A seção 6, pp. 32–35, propõe um laboratório de logs HTTP em Colab com RDDs, contagens de hosts, erros por dia e rankings de URLs. | **Alta utilidade para as perguntas em português.** Projetar um conjunto fictício de eventos, perguntar quais rotas concentram falhas e mostrar contagem, agrupamento e ranking com DataFrames e SQL. Deixar a instalação do Colab e a criação de contexto local fora dos snippets gerenciados. |

As fontes orientam a escolha de tarefas e a explicação. Criar código, textos, entradas e saídas próprios. Não raspar ou redistribuir os materiais. Registrar a origem de contribuições e conferir a licença antes de incorporar material de terceiros.

### Exemplo para expandir o catálogo

Dado um conjunto fictício com os campos `instante`, `rota`, `codigo` e `duracao_ms`, perguntar “quais rotas mais falharam ontem?”. A receita futura combina filtro de dia em fuso explícito, definição de falha, contagem e ordenação com desempate. Uma boa busca aceita também `top erros por rota`. Não prometer essa combinação quando só estiver implementado o ranking genérico.

## Fila posterior

| Grupo | Próximas tarefas candidatas |
| --- | --- |
| Fabric | Ler Files e Tables, listar diretórios com NotebookUtils, obter contexto de execução, acessar outro Lakehouse, distinguir Lakehouse com e sem schemas |
| Databricks | Identificadores de três níveis, Volumes, parâmetros de notebook e histórico no ambiente selecionado |
| Engenharia | Janela incremental semiaberta, desempate de CDC, comparação por chave, detecção de mudança de schema, validação de cardinalidade antes de join |
| PySpark e Scala | Explodir arrays, achatar struct, renomear várias colunas, pivot, lag, acumulado, calcular percentuais |
| SQL | Expandir o dialeto T-SQL de Warehouse, avaliar Databricks SQL Warehouse separadamente, manter a matriz de compatibilidade por operação |
| Desempenho | Ler plano, identificar shuffle, inspecionar partições, explicar quando persistir e como liberar cache |

## Conferência técnica por variante

Em 1º de janeiro de 2027, o código e os avisos das 33 variantes foram conferidos com a documentação oficial e, quando ela não bastava, com o código-fonte do Spark e do Delta Lake. As versões consideradas foram Fabric Runtime 1.3, com Spark 3.5, e 2.0, com Spark 4.1, e Databricks Runtime de 14.3 LTS a 18 LTS. Nenhuma variante foi executada nesses ambientes. O [roteiro de validação](VALIDACAO.md) descreve como fazer isso.

- [Notebooks Spark do Fabric](https://learn.microsoft.com/en-us/fabric/data-engineering/author-execute-notebook) e [kernels do Fabric](https://learn.microsoft.com/en-us/fabric/data-engineering/fabric-notebook-selection-guide). Distinguir Python puro de PySpark.
- [Lakehouse e endpoint SQL](https://learn.microsoft.com/en-us/fabric/data-engineering/lakehouse-overview) e [Delta no Fabric](https://learn.microsoft.com/en-us/fabric/data-engineering/lakehouse-and-delta-tables). Restringir o endpoint à leitura de dados.
- [Linguagens no notebook Databricks](https://docs.databricks.com/aws/en/notebooks/notebooks-code) e [MERGE no Databricks](https://docs.databricks.com/aws/en/delta/merge). Especificar o recurso de compute necessário e a versão testada antes de marcar como verificado.
- [Identificadores do Spark SQL](https://spark.apache.org/docs/latest/sql-ref-identifier.html), [SparkSession.sql](https://spark.apache.org/docs/latest/api/python/reference/pyspark.sql/api/pyspark.sql.SparkSession.sql.html) e [Delta Lake](https://docs.delta.io/delta-update/). Conferir a versão do ambiente de destino. Uma referência à versão mais recente não comprova compatibilidade com todos os runtimes.
