using System.Text.RegularExpressions;
using CodeCookbook.Core.Rendering;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace CodeCookbook.Core.Tests;

/// <summary>Documentos que a pessoa segue ao pé da letra precisam acompanhar o código.</summary>
public sealed partial class DocumentationTests
{
    [Fact]
    public void Contrato_descreve_todos_os_formatos()
    {
        var contract = Read("CONTRATO.md");
        Assert.All(TemplateFormats.All, name => Assert.Contains($"| `{name}` |", contract, StringComparison.Ordinal));
    }

    [Fact]
    public void Roteiro_de_validacao_cita_todas_as_receitas_pelo_titulo()
    {
        var guide = Read("VALIDACAO.md");
        Assert.All(Repository.Catalog, recipe => Assert.Contains(recipe.Title, guide, StringComparison.Ordinal));
    }

    [Fact]
    public void T_SQL_do_roteiro_de_validacao_e_aceito_pelo_analisador_do_Fabric()
    {
        var blocks = SqlBlock().Matches(Read("VALIDACAO.md")).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(blocks);
        foreach (var block in blocks)
        {
            new TSqlFabricDWParser(initialQuotedIdentifiers: true).Parse(new StringReader(block), out var errors);
            Assert.True(errors.Count == 0, string.Join(" ", errors.Select(e => $"linha {e.Line}: {e.Message}")));
        }
    }

    private static string Read(string name) => File.ReadAllText(Path.Combine(Repository.Root, "docs", name)).ReplaceLineEndings("\n");

    [GeneratedRegex("```sql\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex SqlBlock();
}
