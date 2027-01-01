# Arquitetura para Windows

## Escolha inicial

**C# com .NET 10 LTS e WPF** para Windows x64. A necessidade central é uma janela acionada pelo teclado, integrada à bandeja e à área de transferência. WPF permite criar uma paleta nativa com suporte a foco, DPI e acessibilidade. Usar `System.Windows.Forms.NotifyIcon` para a bandeja e `RegisterHotKey` para o atalho. O núcleo pode ser testado sem carregar a interface.

O custo da escolha é restringir o cliente inicial ao Windows e incluir o runtime no pacote. Medir tamanho, memória e tempo de inicialização. Se surgir demanda por outra plataforma, preservar o núcleo e reavaliar a interface. Evitar um servidor local, WebView ou dependência de Python, Spark, Java e autenticação para o usuário final.

## Limites entre módulos

| Pasta | Responsabilidade |
| --- | --- |
| `src/CodeCookbook.Core` | Modelo de receita, leitura do contrato, compatibilidade, consulta, ranking, validação, renderização e casos de uso. Alvo `net10.0`. |
| `src/CodeCookbook.Windows` | Aplicação WPF `net10.0-windows` com suporte a Windows Forms, estado da paleta, editor, bandeja, atalho, área de transferência e persistência em disco. |
| `catalog/` | Receitas originais de fábrica em JSON versionado. Copiar como recursos de distribuição em `catalog/`. |
| `tests/` | `CodeCookbook.Core.Tests` cobre núcleo, contrato, catálogo e busca. `CodeCookbook.Windows.Tests` cobre armazenamento, paleta, editor e temas. `CodeCookbook.Acceptance` mede, gera imagens e percorre o aplicativo real. |
| `scripts/` | Publicação repetível e validação do ZIP. |
| `artifacts/` | Saída local ignorada pelo Git. Gerar o pacote de uma pasta de publicação limpa. |

Não criar um projeto por funcionalidade. Começar com os dois projetos de produção e testes. Dependências de infraestrutura entram por funções ou interfaces pequenas quando forem necessárias para testar falhas reais.

## Decisões da implementação

Nenhuma biblioteca externa vai no pacote. As dependências do NuGet são só de teste.

| Decisão | Motivo |
| --- | --- |
| A busca roda na própria thread da interface, sem cancelamento nem número de geração. | O índice fica em memória e a resposta vem antes da próxima tecla, como mostram as [medições](BUSCA.md#resultado-medido). Sem trabalho em paralelo, a lista, a prévia e a cópia sempre correspondem ao que está digitado. |
| O formulário e a prévia são desenhados logo depois da lista. | A lista é o que a pessoa acompanha enquanto digita. As ações usam sempre a seleção atual, mesmo que a prévia ainda vá ser desenhada. |
| Objetos COM sem uso são liberados quando a janela fica ociosa. | O serviço de texto do Windows cria alguns deles a cada tecla, e o .NET espera a liberação na hora. Com 5.000 receitas, isso somava cerca de 120 ms por tecla. |
| A paleta é criada e desenhada na abertura do aplicativo, sem aparecer. | O atalho só precisa mostrar uma janela pronta. |
| Os menus são desenhados dentro da janela. | Uma segunda janela tiraria o foco da paleta, e sair dela é o que a oculta. |
| A prévia é uma caixa de texto comum, com as cores desenhadas atrás. | Mantém seleção, Ctrl + C e leitor de tela. Um `RichTextBox` encerra o processo quando a janela passa para um monitor com outra escala. |
| Criar um campo no editor analisa o trecho antes de trocá-lo. | O mesmo nome pode estar entre aspas, entre crases, em um texto ou ser uma palavra reservada. A análise escolhe o formato que mantém o sentido do código e explica quando a troca não cabe. |
| Um texto que muda avisa o leitor de tela pelo próprio aplicativo. | No WPF, marcar a região como viva não basta para o anúncio acontecer. |
| A cópia usa a área de transferência do Win32 diretamente. | Permite saber se cada etapa funcionou e manter o texto disponível depois de sair do aplicativo. |
| A segunda execução avisa a primeira por dois eventos nomeados, restritos à sessão. | Não transportam texto nem argumentos. |
| A versão do runtime é fixa em `Directory.Build.props`, e a publicação a confere. | O runtime vai dentro do pacote, então cada correção de segurança do .NET pede uma publicação nova. |
| `InvariantGlobalization` fica desligado. | A busca sem acentos depende dos dados de idioma do Windows. |
| O pacote leva as licenças do .NET em `licencas/`. | Alguns arquivos do runtime não usam a licença MIT. |

## Ciclo de vida

1. Resolver a raiz pelo diretório do executável, sem depender do diretório atual do terminal ou de um atalho. Determinar modo de escrita e inicializar configuração, catálogo e índice local.
2. Manter uma instância por sessão do usuário. Segunda execução solicita abertura da existente por canal local limitado ao usuário, sem repassar código ou argumentos arbitrários. Testar duas inicializações simultâneas.
3. Registrar o atalho em uma janela com identificador estável, suportar conflito e desfazer o registro ao sair. Não instalar captura global de teclado. Manter um caminho de abertura pela bandeja quando o atalho falhar. Evitar repetição ao manter a tecla pressionada.
4. Abrir a janela sem console, limitar à área útil do monitor ativo e garantir foco no campo. Não encerrar o aplicativo ao ocultá-la. Tratar retomada, mudança de monitor e reinício do Explorer.
5. Escrever texto Unicode na área de transferência por ação explícita na thread de UI apropriada. Em caso de ocupação, tentar novamente por intervalo breve e limitado. Ocultar somente após confirmar sucesso. Registrar apenas o ID no histórico.
6. Em Sair, liberar ícone, atalho e mecanismo de instância única. Garantir que seja possível reabrir o aplicativo imediatamente.

## Pasta distribuída

```text
CodeCookbook/
  CodeCookbook.exe
  ... bibliotecas e runtime do publish ...
  LICENSE
  licencas/                   licenças do runtime do .NET
  catalog/                    receitas distribuídas
  data/                       criado no primeiro uso com escrita
    settings.json             preferências e atalho
    favorites.json            IDs
    recent.json               IDs de até 20 cópias, sem parâmetros
    recipes/                  um JSON por receita pessoal
```

- Publicar uma **pasta autocontida em ZIP**, sem instalador, elevação ou runtime à parte. O usuário move a pasta inteira. Não prometer executável único. Não gravar preferências da aplicação no Registro ou em AppData em modo portátil. Não criar inicialização automática por padrão.
- Usar UTF-8, IDs próprios para receitas pessoais e escrita com temporário e substituição na mesma pasta. Evitar perda em falha de gravação e manter cópia anterior na migração de formato. Uma receita alterada em outro programa ganha uma cópia `.anterior-1` antes de ser substituída, e um arquivo ilegível ganha uma cópia `.ilegivel-1`. Um arquivo bloqueado na abertura é lido de novo antes da primeira gravação. Se a versão for mais nova que a suportada, não regravar o arquivo.
- Catálogo de fábrica somente para leitura na UI. Personalizar cria cópia independente. Se um JSON estiver corrompido, isolar o item, manter o original e indicar como localizar o arquivo. Deduplicar IDs. Proteger os demais itens da falha.
- Se a pasta for somente leitura, permitir pesquisa e cópia e indicar que alterações não serão salvas. Oferecer mover a pasta para local gravável. Nunca fingir que salvou.
- Atualização manual — fechar o app, extrair a versão nova em pasta limpa, copiar `data/` da anterior e testar abertura. Manter a cópia antiga até confirmar. Não incluir `data/` no pacote de release, nem em commits, anexos ou diagnósticos.
- Dados locais são texto legível. Não guardar segredos em receitas. Sem sincronização, telemetria, monitoramento de clipboard ou log de código, consultas e parâmetros. O histórico do Windows pode reter o conteúdo copiado conforme as preferências do usuário.

## Construção e publicação

Na raiz do repositório, com o SDK do .NET 10 no Windows.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
```

`publicar.ps1` testa o núcleo, publica em uma pasta limpa, inclui as licenças, confere a versão do runtime e as receitas, recusa dados pessoais e compacta em `artifacts/CodeCookbook-win-x64.zip`. Depois extrai o ZIP em um caminho com espaço e acento e compara arquivo por arquivo. O pacote anterior só é trocado se tudo passar. A máquina de desenvolvimento precisa de SDK. Para a máquina de uso, validar a execução offline sem SDK nem runtime global em uma instalação limpa do Windows. O executável ainda não tem assinatura digital.

## Referências

[Suporte do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Publicação do .NET](https://learn.microsoft.com/en-us/dotnet/core/deploying/) · [NotifyIcon](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon) · [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
