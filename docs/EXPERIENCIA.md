# A experiência de copiar uma receita

## A paleta

Abra o aplicativo uma vez. Na primeira execução, mostre a busca com o atalho visível e deixe o ícone na bandeja. Nas próximas inicializações, entre pela bandeja com indicação discreta do atalho. Um clique no ícone ou o atalho global traz a paleta ao monitor ativo com a caixa de busca focada. Nada de assistente de configuração.

Esboço com valores fictícios já preenchidos, antes de copiar.

```text
  Encontrar chaves duplicadas                                 ☆
  [duplicadas__________________________________________]   Esc
  [Fabric ▾] [Notebook Spark ▾] [PySpark ▾] [Filtros]  Limpar

  Resultados                  | PySpark    Spark SQL    SQL em Python
  › Encontrar chaves          | Tabela    [bronze.pedidos            ]
    duplicadas                | Chaves    [loja_id, pedido_id        ]
  · Manter a última versão    | from pyspark.sql import functions as F
    por chave                 |
                              | duplicadas = (
                              |     spark.table("`bronze`.`pedidos`")
                              |     .groupBy("loja_id", "pedido_id")
                              |     .agg(F.count(F.lit(1)).alias("qtd_linhas"))
                              |     .where(F.col("qtd_linhas") > 1)
                              | )
                              |
  ↑ ↓ Selecionar    Tab Próximo campo     [Copiar  Ctrl + Enter]
```

A prévia acima ilustra a disposição. O [exemplo de referência](exemplos/duplicadas.json) define a saída exata para os testes, incluindo o nome da coluna de contagem.

- **Em repouso** mostre favoritos e recentes, sem repetir itens. No primeiro uso, ofereça três tarefas úteis, como ler tabela, localizar duplicados e ver a versão do Spark.
- **Ao digitar** selecione o primeiro resultado, destaque os termos e mostre prévia de leitura. Reserve a primeira linha para a busca. Mantenha visíveis o destino, o formato de saída e filtros ativos. A informação de risco deve vir por texto, além da cor.
- **Ao escolher** expanda os campos na própria janela. Mostre uma linha de ajuda somente se ela mudar a decisão, como a exigência de desempate único. Oculte opcionais sob “Mais opções”. Sem campos obrigatórios, copie diretamente na ação principal, salvo nas escritas.
- **Ao copiar** grave apenas o texto exibido, com indentação e quebras de linha, sem Markdown. Confirme discretamente e devolva o foco ao aplicativo anterior quando o Windows permitir. Se a área de transferência estiver ocupada, mantenha a paleta aberta com os valores e a ação “Tentar novamente”. Nunca cole ou execute automaticamente.
- **Quando não houver resultado** diferencie ausência no catálogo de restrição de filtro. Ofereça “Limpar filtros” preservando a consulta ou “Criar receita”. Não substitua a consulta silenciosamente.

## Teclado e mouse

| Ação | Tecla | Alternativa visível |
| --- | --- | --- |
| Abrir e focar a busca | Ctrl + Alt + Espaço, configurável | Clique no ícone da bandeja |
| Voltar à busca e selecionar o texto | Ctrl + K | Clique no campo de busca |
| Selecionar receita mantendo a digitação | ↑ ou ↓ na busca | Clique na linha |
| Usar a seleção | Enter na busca | Botão Ajustar, Copiar ou Revisar, conforme o caso |
| Avançar ou voltar nos campos | Tab ou Shift + Tab | Clique no campo |
| Copiar saída válida | Ctrl + Enter | Botão Copiar |
| Alternar entre variantes compatíveis | Ctrl + Tab | Abas de linguagem |
| Ver o resto de um código longo | Ctrl + Page Down na busca, Page Down nos campos | Roda do mouse e barra de rolagem |
| Favoritar ou desfavoritar | Ctrl + D | Estrela com nome acessível |
| Criar receita pessoal | Ctrl + N | Nova receita |
| Editar a própria receita ou criar uma cópia da receita do catálogo | Ctrl + E | Lápis ou cópia, ao lado da estrela |
| Voltar ou ocultar | Esc | Voltar ou fechar |

**Esc** fecha primeiro a lista suspensa, depois volta à busca se estiver ajustando uma receita e, na busca, oculta a paleta. Preservar um rascunho de parâmetros apenas enquanto a janela estiver aberta. Proteger edições pessoais não salvas. **Ctrl + C** continua copiando a seleção normal em campos de texto. Não capturar as demais teclas quando a paleta estiver oculta.

## Como ficou na versão 0.1

- **Enter** sempre dá o próximo passo. Copia uma receita sem campos obrigatórios. Nas demais, leva ao primeiro campo, de um campo ao seguinte e do último ao botão principal.
- **Em uma escrita**, Enter leva aos campos e a ação principal passa a ser **Revisar**. A revisão mostra origem, destino, chaves, precondições e o diagnóstico. Só **Copiar código de escrita** copia. Manter a tecla pressionada não atravessa a revisão, e voltar para a busca encerra a revisão sem copiar.
- **Clicar em outra janela** oculta a paleta, menos quando há um campo preenchido. Essa opção pode ser desligada nas preferências.
- **Ocultar** limpa a busca, os filtros e os valores. Abrir o editor ou as preferências não limpa nada.
- **Um clique** escolhe a linha e devolve o teclado à busca. Dois cliques fazem o mesmo que Enter naquela linha.
- **Quando só parte da busca combina**, a lista aparece sob o título **Parecidas**, com uma frase que cita a palavra que nenhuma receita menciona. Sem nenhuma combinação, a paleta oferece ver todas as receitas ou criar uma com o título já digitado.
- **O foco** aparece na tela como **Mostrar primeiro**, para não ser confundido com um filtro.
- **A janela** abre com 980 × 620, lembra o tamanho escolhido e cabe na área útil do monitor. Com menos de 760 de largura, lista e detalhe se alternam e o botão principal continua visível.
- **Em telas baixas**, como um notebook de 1366 × 768 com a escala em 150% ou 200%, a janela mostra uma etapa por vez. Ao preencher, a lista e os filtros saem, e os campos ficam ao lado do código. Esc ou a seta ao lado da busca traz a lista de volta.
- **Nas próximas inicializações**, um aviso discreto no canto da tela mostra o atalho por cerca de dois segundos.
- **O atalho** já usado por outro programa não impede a abertura. A paleta avisa, sugere combinações livres e continua acessível pela bandeja.
- **Sair com uma receita não salva** pergunta antes. Depois de salvar ou descartar, o aplicativo termina de sair. Voltar cancela a saída.

## Três percursos para testar com alguém

1. **Quem sabe o comando.** Com um notebook aberto, chamar a paleta, digitar `versao spark` e pressionar Enter. Colar somente `spark.version` em PySpark. Nenhum diálogo.
2. **Quem sabe o problema.** Digitar `quais pedidos aparecem duas vezes`. Escolher chaves duplicadas. Informar a tabela e colar duas colunas separadas por tabulação. Alternar PySpark → Spark SQL → PySpark. Os dois valores permanecem e cada versão reflete a mesma tarefa.
3. **Quem reutiliza código.** Criar “Contar por filial” colando um trecho. Salvar e buscar pelo título imediatamente. Duplicar, selecionar o nome da tabela e usar “Transformar em parâmetro”. A cópia original deve permanecer intacta. Testar o mesmo fluxo após mover a pasta.

## Comportamentos que evitam erros

- A opção de **foco** favorece uma plataforma. Um **filtro** explícito restringe os resultados. Diferenciar visualmente os dois. **Limpar filtros** remove as restrições sem apagar os termos. **Todos**, na preferência, só deixa de favorecer uma plataforma.
- Um botão de escrita deve dizer **Copiar código de escrita**. Exibir origem, destino, chaves, precondições e efeito. Na lista, Enter ou Ctrl + Enter abre a revisão. Só uma segunda ação explícita na revisão copia. O app não tem conexão com o ambiente para verificar os dados.
- Salvar em **Minhas receitas** abre um editor separado do fluxo de consulta. Exigir somente título, linguagem e código para trechos simples. Deixar destino, aliases, tags e parâmetros como opcionais. Ação de excluir somente em receitas pessoais, com desfazer ou confirmação.
- Bandeja com Abrir, Nova receita, Preferências e Sair. Fechar a paleta preserva o processo. Sair libera atalho e ícone. Detectar conflito de atalho e permitir troca pela bandeja.
- Testar navegação sem mouse, foco visível, contraste, leitor de tela, escalas de 100%, 150% e 200% e monitor secundário. Em largura pequena, alternar lista e detalhe sem esconder a ação de copiar.
