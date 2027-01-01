# CodeCookbook

Uma paleta de receitas de código para Windows. Abra pelo teclado, descreva a tarefa em português ou inglês, preencha os nomes do seu cenário e copie o resultado para o notebook ou editor.

**Estágio do projeto** · Planejamento da versão 0.1. Ainda não há executável publicado. O primeiro alvo é Windows x64, com Microsoft Fabric como preferência inicial e Databricks selecionável.

## Como deve funcionar

Imagine que você precisa manter o registro mais recente de cada pedido.

1. Pressione **Ctrl + Alt + Espaço**. A busca já está pronta para digitar.
2. Escreva `último por chave`, `dedup` ou `row_number`. A primeira opção mostra o que acontece em caso de empate.
3. Pressione **Enter**. Informe a tabela, as chaves, a coluna de ordenação e o desempate. Use **Tab** entre campos. Confira a prévia enquanto digita.
4. Troque entre PySpark e Spark SQL sem redigitar os nomes. **Ctrl + Enter** copia o código e oculta a janela. Cole no destino com **Ctrl + V**.

Se a receita já estiver pronta, **Enter** basta para copiá-la. O aplicativo continua na bandeja do sistema e funciona offline. Ele gera texto e não executa consultas.

## Decisões de produto

- **Uma tarefa por resultado.** As versões em PySpark, Spark SQL, SQL em Python, Scala ou T-SQL ficam dentro da receita, conforme o destino.
- **Busca primeiro.** Termos do dia a dia, funções, abreviações e filtros visíveis no mesmo lugar. Favoritos e recentes com a busca vazia.
- **Biblioteca pessoal.** Cole código próprio, dê um título e salve. Transforme trechos em parâmetros quando quiser. As receitas pessoais ficam separadas do catálogo distribuído.
- **Portátil.** Extraia o ZIP em uma pasta gravável. O pacote inclui o runtime. Preferências, favoritos e receitas pessoais viajam com a pasta.

## Guia do projeto

| Quero entender | Onde começar |
| --- | --- |
| Como é usar a paleta e como medir a facilidade | [Fluxos e interface](docs/EXPERIENCIA.md) |
| Como buscar por tarefa, função ou erro de digitação | [Busca e filtros](docs/BUSCA.md) · [Casos de aceitação](docs/exemplos/busca.json) |
| Quais receitas entram e quais referências consultar | [Catálogo inicial e pesquisa](docs/CATALOGO.md) |
| Como preencher campos e mudar a linguagem sem perder valores | [Contrato das receitas](docs/CONTRATO.md) · [Receita de referência](docs/exemplos/duplicadas.json) |
| Como construir e distribuir para Windows | [Arquitetura e portabilidade](docs/ARQUITETURA.md) |
| O que implementar agora e como verificar | [Plano de entregas e testes](docs/PLANO.md) |
| Como iniciar uma sessão de desenvolvimento | [Instruções para Claude Code](CLAUDE.md) |

Os exemplos em `docs/exemplos` são especificações de teste. A implementação deve registrar os resultados reais ao lado dos critérios de aceite.

[Licença MIT](LICENSE)
