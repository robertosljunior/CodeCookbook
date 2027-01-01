# CodeCookbook

Uma paleta de receitas de código para Windows. Abra pelo teclado, descreva a tarefa em português ou inglês, preencha os nomes do seu cenário e copie o resultado para o notebook ou editor.

![Paleta com a receita de chaves duplicadas preenchida e o código pronto para copiar](docs/imagens/paleta-escuro.png)

**Estágio do projeto** · A versão 0.1 funciona em Windows x64. Ainda não há release publicada, então é preciso [gerar o aplicativo](#gerar-o-aplicativo) com um comando. O código das receitas foi conferido com a documentação oficial e com analisadores de sintaxe, mas ainda não foi executado em Spark, Fabric ou Databricks. Veja [o que foi testado e o que falta](docs/PROGRESSO.md).

## A primeira cópia

1. Abra `CodeCookbook.exe`. Na primeira vez a busca já aparece. Depois, o aplicativo fica na bandeja, perto do relógio, atrás da seta.
2. Em qualquer programa, pressione **Ctrl + Alt + Espaço**.
3. Digite `versao spark` e pressione **Enter**. A janela some e `spark.version` está copiado. Cole com **Ctrl + V**.

Quando a receita precisa dos nomes do seu cenário:

1. Digite `duplicadas` e pressione **Enter** para ir ao primeiro campo.
2. Informe a tabela, pressione **Tab** e informe as chaves. Uma linha copiada do Excel também serve. O código muda enquanto você digita.
3. Pressione **Ctrl + Tab** para trocar de linguagem. Os campos continuam preenchidos.
4. Pressione **Ctrl + Enter** para copiar.

O aplicativo gera texto. Ele não se conecta aos seus dados, não executa nada e funciona sem internet.

## Buscar

- Use as palavras do dia a dia, em português ou inglês, o nome de uma função ou uma abreviação. `último por chave`, `latest per key`, `dedup` e `row_number` levam à mesma receita. Um erro de digitação como `duplicdas` também funciona.
- Escreva a plataforma, o destino ou a linguagem junto, como `databricks scala parquet`. Essas palavras viram filtros, que saem com **Backspace** ou com um clique. Os mesmos filtros estão nos botões abaixo da busca.
- Em **Mostrar primeiro**, escolha Fabric, Databricks ou todos, e a sua linguagem. Isso muda só a ordem e a sugestão. Nada fica escondido.
- Com a busca vazia aparecem os favoritos, as últimas receitas copiadas e algumas sugestões.

| Ação | Tecla |
| --- | --- |
| Abrir a paleta | Ctrl + Alt + Espaço, configurável |
| Usar a receita selecionada | Enter |
| Mudar de receita sem sair da busca | ↑ e ↓ |
| Ir para o próximo campo ou voltar | Tab e Shift + Tab |
| Copiar o código | Ctrl + Enter |
| Trocar de linguagem | Ctrl + Tab |
| Ver o resto de um código longo | Ctrl + Page Down |
| Voltar à busca | Ctrl + K |
| Favoritar | Ctrl + D |
| Criar uma receita | Ctrl + N |
| Editar a sua receita ou criar uma cópia de uma receita do catálogo | Ctrl + E |
| Voltar um passo ou ocultar a paleta | Esc |

Uma receita que altera dados, como o MERGE, mostra antes os pontos a conferir e uma consulta de diagnóstico. O código só é copiado quando você confirma em **Copiar código de escrita**.

## Guardar suas receitas

Pressione **Ctrl + N**, cole o código, dê um título e salve com **Ctrl + S**. A receita já aparece na busca. Para reaproveitar o trecho com outros nomes, selecione uma parte dele e use **Transformar em parâmetro**. O aplicativo cria o campo e pode trocar todas as ocorrências de uma vez.

As receitas do catálogo não mudam. Ao editar uma delas, você cria uma cópia sua. Não guarde senhas nem chaves em receitas, porque os arquivos são texto legível.

## Primeira abertura no Windows

O executável ainda não tem assinatura digital. Por isso, o Windows pode avisar que protegeu o computador.

1. Use somente um ZIP gerado por você ou baixado da página deste projeto.
2. Confira o SHA-256 e compare com o arquivo `.sha256` que acompanha o ZIP.

   ```powershell
   Get-FileHash .\CodeCookbook-win-x64.zip -Algorithm SHA256
   ```

3. Se os valores forem iguais, extraia a pasta e abra `CodeCookbook.exe`. No aviso, use **Mais informações**, se aparecer, e depois **Executar assim mesmo**.
4. Se forem diferentes, apague o arquivo e não o execute.

Se a opção de executar não aparecer, a sua empresa pode ter bloqueado esse tipo de programa. Fale com a equipe de TI. Com o Controle Inteligente de Aplicativos ligado, o Windows pode impedir a abertura sem oferecer exceção. Não desligue essas proteções para usar o CodeCookbook.

## Atalho, dados e atualização

**Outro programa já usa o atalho.** O Claude para Windows, por exemplo, também vem com Ctrl + Alt + Espaço. Nesse caso, a paleta avisa e oferece combinações livres em **Preferências**. O ícone da bandeja continua funcionando.

**Onde ficam os dados.** Tudo está na pasta `data`, ao lado do executável: preferências, favoritos, as últimas 20 receitas copiadas e as suas receitas. As buscas, os valores digitados e o código gerado não são gravados. Para levar o aplicativo a outro lugar, use **Sair** na bandeja e mova a pasta inteira. Escolha um local em que você possa gravar. O histórico da área de transferência do Windows, se estiver ligado, guarda o que você copia.

**Como atualizar.**

1. Use **Sair** no ícone da bandeja.
2. Extraia a versão nova em outra pasta.
3. Copie a pasta `data` da versão antiga para a nova e abra o `CodeCookbook.exe` novo.
4. Confira suas receitas antes de apagar a pasta antiga.

## Limites da versão 0.1

- São 12 tarefas e 33 variantes, para notebooks do Fabric e do Databricks, Fabric Warehouse e SQL analytics endpoint.
- Os nomes de tabelas e colunas usam letras, com ou sem acento, números e sublinhado. Nomes com espaço, hífen ou ponto dentro de uma parte ainda não são aceitos.
- Em T-SQL, a tabela tem até duas partes: `schema.tabela`.
- O aplicativo não consulta o seu ambiente. Ele não sabe se a tabela existe nem se as chaves são únicas.
- Só há versão para Windows x64, com a interface em português.

## Gerar o aplicativo

Você precisa do Windows x64 e do [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). A primeira execução baixa o runtime do NuGet.

```powershell
git clone https://github.com/robertosljunior/CodeCookbook.git
cd CodeCookbook
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
```

O script testa o núcleo e as receitas, gera o pacote, confere o conteúdo e testa a extração. O resultado fica em `artifacts`:

- `artifacts\publish\CodeCookbook\CodeCookbook.exe`, pronto para abrir. Uma pasta `data` que já exista ali é preservada.
- `artifacts\CodeCookbook-win-x64.zip` e o `.sha256`, para levar a outro computador. Ele não precisa ter o .NET instalado.

## Desenvolver e testar

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
```

O roteiro de ponta a ponta abre o aplicativo real, usa o teclado, confere a área de transferência e grava imagens de cada etapa. Ele leva cerca de um minuto. Feche o CodeCookbook antes e não mexa no computador enquanto ele roda.

```powershell
dotnet run --project tests\CodeCookbook.Acceptance -c Release -- interface artifacts\publish\CodeCookbook artifacts\evidencias
```

Os outros comandos de medição e conferência estão em [Progresso](docs/PROGRESSO.md#como-repetir).

## Guia do projeto

| Quero entender | Onde começar |
| --- | --- |
| Como é usar a paleta e como medir a facilidade | [Fluxos e interface](docs/EXPERIENCIA.md) |
| Como buscar por tarefa, função ou erro de digitação | [Busca e filtros](docs/BUSCA.md) · [Casos de aceitação](docs/exemplos/busca.json) |
| Quais receitas existem e quais referências consultar | [Catálogo e pesquisa](docs/CATALOGO.md) |
| Como preencher campos e mudar a linguagem sem perder valores | [Contrato das receitas](docs/CONTRATO.md) · [Receita de referência](docs/exemplos/duplicadas.json) |
| Como o aplicativo é construído e distribuído | [Arquitetura e portabilidade](docs/ARQUITETURA.md) |
| O que já foi entregue e testado | [Progresso](docs/PROGRESSO.md) · [Plano de entregas](docs/PLANO.md) |
| Como validar as receitas no Fabric e no Databricks | [Roteiro de validação](docs/VALIDACAO.md) |
| Como iniciar uma sessão de desenvolvimento | [Instruções para Claude Code](CLAUDE.md) |

Os exemplos em `docs/exemplos` são especificações de teste.

[Licença MIT](LICENSE). O pacote leva junto o runtime do .NET, com as licenças na pasta `licencas`.
