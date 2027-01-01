# Validar as receitas no Fabric e no Databricks

Nenhuma receita foi executada em Spark, Fabric ou Databricks até agora. O que existe é revisão com a documentação oficial, teste do texto gerado e análise de sintaxe. Este roteiro leva cada receita ao nível “executado no runtime”, com dados fictícios. Ele também ainda não foi executado.

Use um ambiente de teste. Os comandos abaixo substituem e depois apagam somente tabelas e pastas com o prefixo `cc_`.

## 1 · Criar os dados

**Notebook Spark, no Fabric ou no Databricks.** No Fabric, anexe um Lakehouse de teste como padrão. No Databricks, escolha antes o catálogo e o schema de teste. Cole em uma célula Python e ajuste `pasta`.

```python
from datetime import datetime

# No Databricks: "/Volumes/<catálogo>/<schema>/<volume>/cc_pedidos_parquet"
pasta = "Files/cc_pedidos_parquet"

def criar(nome, colunas, linhas):
    spark.createDataFrame(linhas, colunas).write.mode("overwrite").saveAsTable(nome)

criar("cc_pedidos", "loja_id INT, pedido_id INT, valor INT, status STRING, criado_em TIMESTAMP", [
    (1, 17, 10, "aberto", datetime(2024, 1, 1, 9, 0)),
    (1, 17, 12, "pago", datetime(2024, 1, 2, 9, 0)),
    (2, 17, 15, "aberto", datetime(2024, 1, 2, 10, 0)),
    (2, None, 3, "pago", None),
    (2, None, 4, None, datetime(2024, 1, 3, 11, 0)),
])
criar("cc_lojas", "loja_id INT, nome STRING", [(1, "Centro")])
criar("cc_acentos", "`região` STRING, `número` INT", [("Sul", 1), ("Sul", 2), ("Norte", 3)])
criar("cc_origem", "loja_id INT, pedido_id INT, status STRING, total INT", [(1, 17, "pago", 12), (3, 19, "aberto", 30)])
criar("cc_destino", "loja_id INT, pedido_id INT, status STRING, total INT", [(1, 17, "aberto", 10), (2, 18, "pago", 20)])
spark.table("cc_pedidos").write.mode("overwrite").parquet(pasta)
```

**SQL analytics endpoint.** Ele enxerga as tabelas que o notebook criou no Lakehouse. A atualização pode levar alguns minutos.

**Fabric Warehouse.** Crie a tabela no editor SQL do Warehouse.

```sql
CREATE TABLE dbo.cc_pedidos (loja_id INT, pedido_id INT, valor INT, status VARCHAR(20), criado_em DATETIME2(6));

INSERT INTO dbo.cc_pedidos (loja_id, pedido_id, valor, status, criado_em) VALUES
  (1, 17, 10, 'aberto', '2024-01-01T09:00:00'),
  (1, 17, 12, 'pago', '2024-01-02T09:00:00'),
  (2, 17, 15, 'aberto', '2024-01-02T10:00:00'),
  (2, NULL, 3, 'pago', NULL),
  (2, NULL, 4, NULL, '2024-01-03T11:00:00');
```

## 2 · Gerar, colar e comparar

Gere cada código no próprio aplicativo, com os valores da tabela, e cole no tipo de célula que a prévia indica. Em T-SQL, use `dbo.cc_pedidos`. Repita para cada linguagem que a receita oferece no destino. A ordem das linhas só importa onde está escrito.

| Receita | Valores | Resultado esperado |
| --- | --- | --- |
| Ver a versão do Spark | Nenhum | O número do Spark da sessão |
| Ler uma tabela | `cc_pedidos`, sem limite e depois com limite 2 | 5 linhas. Depois, 2 |
| Ler arquivos Parquet | O texto de `pasta` | 5 linhas |
| Ver o esquema de uma tabela | `cc_pedidos` | As 5 colunas com os tipos criados acima |
| Contar nulos por coluna | `pedido_id, status, criado_em` | 2, 1 e 1 |
| Encontrar chaves duplicadas | Chaves `loja_id, pedido_id` | (1, 17) com 2 linhas e (2, nulo) com 2 linhas |
| Encontrar chaves duplicadas | Chave `pedido_id` | 17 com 3 linhas e nulo com 2 linhas |
| Encontrar chaves duplicadas | `cc_acentos`, chave `região` | Sul com 2 linhas |
| Manter a última versão por chave | Chaves `loja_id, pedido_id`, ordem `criado_em`, desempate `valor` | 3 linhas, com valor 12, 15 e 4, sem coluna auxiliar |
| Encontrar chaves sem correspondência | Esquerda `cc_pedidos`, direita `cc_lojas`, chave `loja_id` | As 3 linhas da loja 2 |
| Contar registros por dia | Coluna `criado_em` | 1, 2 e 1 linhas de 1º a 3 de janeiro de 2024 e 1 linha sem data |
| Listar os valores mais frequentes | Coluna `loja_id`, 5 valores | Primeiro a loja 2 com 3 linhas, depois a loja 1 com 2 |
| Consultar o histórico Delta | `cc_pedidos` | Ao menos a versão 0, com a criação da tabela |

### MERGE

Na receita **Atualizar e inserir por chave no Delta**, use origem `cc_origem`, destino `cc_destino`, chaves `loja_id, pedido_id` e campos `status, total`.

1. Copie e execute o diagnóstico. Ele deve voltar vazio.
2. Copie e execute o código de escrita. O destino deve ficar com (1, 17, pago, 12), (2, 18, pago, 20) e (3, 19, aberto, 30).
3. Execute de novo. As linhas continuam iguais.
4. Repita uma chave na origem com `spark.table("cc_origem").limit(1).write.mode("append").saveAsTable("cc_origem")`. O diagnóstico deve mostrar essa chave do lado da origem, e o MERGE deve falhar sem mudar o destino.

## 2.1 · Lote Fabric e OneLake

Em um notebook PySpark de teste do Fabric, use a tabela `cc_pedidos` e a pasta Parquet preparadas no passo 1. Para os testes de arquivos, crie uma pasta nova em Files e uma subpasta vazia dentro dela. Na raiz dessa pasta nova, envie estes três arquivos de teste em UTF-8 sem BOM. Use o caminho real dos arquivos nos campos do aplicativo.

- `vazio.txt` com zero bytes.
- `vendas.csv` com as duas linhas abaixo.

```csv
id;cidade
001;Recife
```

- `eventos.jsonl` com um objeto por linha.

```json
{"valor":7}
{"valor":9}
```

| Tarefa | Entrada | Resultado esperado |
| --- | --- | --- |
| Ver o contexto da sessão | Sem parâmetros | Workspace atual, lakehouse e respectivo workspace. Em outra sessão sem vínculo, os dois últimos campos indicam ausência. |
| Montar o caminho ABFSS do lakehouse padrão | Sem parâmetros | As duas URIs usam os IDs do workspace do lakehouse e do item. Compare com o caminho copiado no portal. Sem vínculo, espere a mensagem de erro. |
| Listar arquivos e pastas no OneLake | Pasta de teste, limite 10 | Os três arquivos e a subpasta. Repetir com caminho ABFSS e com limite 1. |
| Verificar se um caminho existe | Arquivo CSV, depois um nome inexistente | Existe no primeiro caso. No segundo, não encontrado com acesso normal à pasta. |
| Espiar o início de um arquivo de texto | Arquivo CSV, 9 bytes | O cabeçalho `id;cidade`. |
| Medir o tamanho de uma pasta | Pasta de teste | Três arquivos e uma subpasta. A soma em bytes deve bater com os três arquivos locais. |
| Localizar arquivos vazios | Pasta de teste, limite 10 | Um único resultado, `vazio.txt`. |
| Resumir arquivos por extensão | Pasta de teste, limite 10 | Um arquivo de cada extensão .csv, .jsonl e .txt. A extensão .txt soma zero bytes. |
| Ler arquivo CSV com cabeçalho | Arquivo CSV, limite 10 | Uma linha com `001` preservado e cidade `Recife`. |
| Ler JSON por linha | Arquivo JSONL, limite 10 | Dois registros com valores 7 e 9. |
| Ler Delta por caminho no OneLake | Raiz Delta de `cc_pedidos`, limite 10 | As cinco linhas da tabela. Copie o caminho ABFS no portal sem presumir o schema. |
| Inspecionar o esquema de arquivos Parquet | `Files/cc_pedidos_parquet` | Cinco campos, incluindo `criado_em` do tipo timestamp. |
| Contar linhas por arquivo Parquet | `Files/cc_pedidos_parquet`, limite 1000 | A soma das contagens é cinco. Os nomes e a quantidade de arquivos podem variar. |
| Abrir uma versão Delta por caminho | Raiz Delta de `cc_pedidos`, versão mais recente do histórico, limite 10 | As mesmas cinco linhas se não houve outra gravação. |
| Contar valores distintos de uma coluna | `cc_pedidos`, `pedido_id` | Cinco linhas, três valores não nulos e dois distintos. |
| Conferir o intervalo de datas | `cc_pedidos`, `criado_em` | De 01/01/2024 09h a 03/01/2024 11h no fuso da sessão de criação. |
| Contar textos em branco | `cc_pedidos`, `status` | Um nulo e nenhum texto em branco. |
| Resumir uma coluna numérica | `cc_pedidos`, `valor` | Cinco valores, mínimo 3, máximo 15 e média 8,8. |

Confira também se os caminhos exibidos correspondem ao item correto ao usar outro workspace de teste autorizado. Não publique saídas da sessão ou URIs reais. Depois de registrar os resultados, remova apenas os três arquivos e a pasta de teste recém-criada.

## 3 · Registrar

Uma linha por combinação executada. Não registre nomes de workspace, endereços, e-mails nem dados reais.

| Data | Plataforma e runtime | Receita | Saída | Resultado |
| --- | --- | --- | --- | --- |
| | | | | |

Só a combinação executada muda de nível. Um resultado no Fabric não vale para o Databricks, nem uma versão do runtime vale para outra.

## 4 · Apagar os dados de teste

```python
for nome in ["cc_pedidos", "cc_lojas", "cc_acentos", "cc_origem", "cc_destino"]:
    spark.sql(f"DROP TABLE IF EXISTS {nome}")

notebookutils.fs.rm(pasta, True)  # No Databricks: dbutils.fs.rm(pasta, True)
```

No Warehouse, execute `DROP TABLE IF EXISTS dbo.cc_pedidos;`.
