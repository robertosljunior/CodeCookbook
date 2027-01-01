using System.Text.Json;
using System.Text.Json.Nodes;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>Leitura, validação e gravação do contrato v1.</summary>
public sealed class RecipeContractTests
{
    // O checkout no Windows grava este arquivo com CRLF. O exemplo não pode depender disso.
    private static readonly string Minimal = """
        {
          "schemaVersion": 1,
          "id": "pessoal.teste",
          "title": "Teste",
          "effect": "read",
          "parameters": [ { "id": "tabela", "label": "Tabela", "type": "table" } ],
          "variants": [
            { "output": "spark-sql", "targets": ["fabric.notebook"], "template": "SELECT 1 FROM {{tabela|sparkTable}}" },
            { "output": "python-sql", "targets": ["fabric.notebook"], "deriveFrom": "spark-sql", "wrapper": "sparkSqlPython", "binding": "df" }
          ]
        }
        """.ReplaceLineEndings("\n");

    /// <summary>O mesmo exemplo sem a saída derivada, que reclamaria antes de um destino trocado na origem.</summary>
    private static readonly string OneVariant = Minimal[..Minimal.IndexOf(",\n    { \"output\": \"python-sql\"", StringComparison.Ordinal)] + "\n  ]\n}";

    public static TheoryData<string> CatalogIds => [.. Repository.Catalog.Select(r => r.Id)];

    [Theory]
    [MemberData(nameof(CatalogIds))]
    public void Gravar_e_ler_de_novo_nao_perde_nada(string id)
    {
        var original = Repository.Recipe(id);
        var written = RecipeWriter.Write(original);
        var read = RecipeReader.Read(written, RecipeOrigin.Factory);
        Assert.Empty(read.Errors);
        Assert.Equal(written, RecipeWriter.Write(read.Recipe!));

        // Tudo que está no arquivo distribuído aparece no texto gravado, menos os dados de teste de autoria.
        var source = JsonNode.Parse(File.ReadAllText(Path.Combine(Repository.CatalogFolder, $"{id}.json")))!.AsObject();
        source.Remove("checks");
        source.Remove("reject");
        AssertContains(source, JsonNode.Parse(written)!, id);
    }

    [Theory]
    [InlineData("df = {{\"a\": 1}}")]
    [InlineData("{{ config(materialized='table') }}\nSELECT 1")]
    [InlineData("x = '{{tabela|sparkTable}}'")]
    [InlineData("\tcom tab, \"aspas\", \\barra\\ e acentuação ç\n\n  linha com espaços  \n")]
    [InlineData("emoji 🧪 e <tag> & 'aspas'")]
    public void Trecho_pessoal_literal_volta_identico_depois_de_salvo(string code)
    {
        var recipe = new Recipe
        {
            Id = "pessoal.0123456789ab",
            Title = "Trecho",
            Origin = RecipeOrigin.Personal,
            Variants = [new() { Output = Output.Text, Targets = [Target.Generic], Body = Template.Literal(code) }],
        };
        var read = RecipeReader.Read(RecipeWriter.Write(recipe), RecipeOrigin.Personal);
        Assert.Empty(read.Errors);
        var variant = Assert.Single(read.Recipe!.Variants);
        Assert.True(variant.Body.IsLiteral);
        Assert.Equal(code, RecipeRenderer.Render(read.Recipe, variant, Target.Generic).Code);
    }

    [Fact]
    public void Receita_pessoal_minima_dispensa_campos_opcionais()
    {
        var read = RecipeReader.Read(
            """{ "schemaVersion": 1, "id": "pessoal.x", "title": "X", "variants": [ { "output": "text", "targets": ["generic"], "template": "{{x|y}}" } ] }""",
            RecipeOrigin.Personal);
        Assert.Empty(read.Errors);
        Assert.Equal(Effect.Unknown, read.Recipe!.Effect);
        Assert.Equal("{{x|y}}", RecipeRenderer.Render(read.Recipe, read.Recipe.Variants[0], Target.Generic).Code);
    }

    [Fact]
    public void Exemplo_minimo_e_valido_e_a_saida_derivada_usa_o_mesmo_modelo()
    {
        var recipe = RecipeReader.Read(Minimal, RecipeOrigin.Factory).Recipe!;
        Assert.Same(recipe.Variants[0].Body, recipe.Variants[1].Body);
        var values = new Dictionary<string, string> { ["tabela"] = "a.b" };
        Assert.Equal("df = spark.sql(\"SELECT 1 FROM `a`.`b`\")", RecipeRenderer.Render(recipe, recipe.Variants[1], Target.FabricNotebook, values).Code);
    }

    [Theory]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 0", "schemaVersion")]
    [InlineData("\"id\": \"pessoal.teste\"", "\"id\": \"../../fora\"", "identificador da receita")]
    [InlineData("\"id\": \"pessoal.teste\"", "\"id\": \"Com Espaço\"", "identificador da receita")]
    [InlineData("\"title\": \"Teste\"", "\"title\": \" \"", "title")]
    [InlineData("\"title\": \"Teste\"", "\"title\": 5", "title precisa ser um texto")]
    [InlineData("\"effect\": \"read\"", "\"effect\": \"seguro\"", "efeito “seguro”")]
    [InlineData("\"type\": \"table\"", "\"type\": \"sql\"", "tipo de campo “sql”")]
    [InlineData("\"type\": \"table\"", "\"type\": \"integer\"", "não aceita o campo")]
    [InlineData("\"type\": \"table\"", "\"type\": \"table\", \"required\": false", "precisa de um formato que aceite ausência")]
    [InlineData("\"type\": \"table\"", "\"type\": \"table\", \"maxParts\": 0", "só vale para tabelas")]
    [InlineData("\"type\": \"table\"", "\"type\": \"table\", \"min\": 5, \"max\": 1", "invertidos")]
    [InlineData("\"type\": \"table\"", "\"type\": \"table\", \"distinctFrom\": [\"outro\"]", "precisa ser declarado antes")]
    [InlineData("\"type\": \"table\" }", "\"type\": \"table\" }, { \"id\": \"tabela\", \"type\": \"table\" }", "dois campos")]
    [InlineData("\"id\": \"tabela\"", "\"id\": \"tabéla\"", "identificador de campo")]
    [InlineData("{{tabela|sparkTable}}", "{{outra|sparkTable}}", "“outra”, que não foi declarado")]
    [InlineData("{{tabela|sparkTable}}", "{{tabela|naoExiste}}", "formato desconhecido")]
    [InlineData("{{tabela|sparkTable}}", "{{tabela|tsqlTable}}", "não serve para Spark SQL")]
    [InlineData("{{tabela|sparkTable}}", "{{tabela|sparkTable}} {{ tabela }}", "chaves duplas")]
    [InlineData("SELECT 1 FROM {{tabela|sparkTable}}", "", "Falta o campo template")]
    [InlineData("\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\"]", "\"output\": \"spark-sql\", \"targets\": [\"fabric.warehouse\"]", "não roda em")]
    [InlineData("\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\"]", "\"output\": \"spark-sql\", \"targets\": [\"synapse\"]", "destino “synapse”")]
    [InlineData("\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\"]", "\"output\": \"spark-sql\", \"targets\": []", "ao menos um destino")]
    [InlineData("\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\"]", "\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\", \"fabric.notebook\"]", "Há duas saídas")]
    [InlineData("\"output\": \"spark-sql\"", "\"output\": \"hive\"", "saída “hive”")]
    [InlineData("\"deriveFrom\": \"spark-sql\"", "\"deriveFrom\": \"python-sql\"", "único invólucro permitido")]
    [InlineData("\"wrapper\": \"sparkSqlPython\"", "\"wrapper\": \"eval\"", "único invólucro permitido")]
    [InlineData("\"binding\": \"df\"", "\"binding\": \"df; import os\"", "não serve como nome de variável")]
    [InlineData("\"binding\": \"df\"", "\"binding\": \"spark\"", "não serve como nome de variável")]
    [InlineData("\"binding\": \"df\"", "\"binding\": \"df\\n\"", "não serve como nome de variável")]
    [InlineData("\"id\": \"pessoal.teste\"", "\"id\": \"pessoal.teste\\n\"", "identificador da receita")]
    [InlineData("\"title\": \"Teste\"", "\"title\": \"Teste \\ud83d\"", "caractere danificado")]
    [InlineData("\"type\": \"table\" }", "\"type\": \"table\" }, { \"id\": \"dias\", \"type\": \"integer\", \"max\": 0 }", "Informe min")]
    [InlineData("\"effect\": \"read\"", "\"effect\": \"write\"", "precondições")]
    [InlineData("\"effect\": \"read\"", "\"effect\": \"unknown\"", "precisa declarar o efeito")]
    public void Problema_no_arquivo_e_explicado_sem_derrubar_a_leitura(string from, string to, string expected)
    {
        var json = from.Contains("targets", StringComparison.Ordinal) ? OneVariant : Minimal;
        Assert.Contains(from, json, StringComparison.Ordinal);
        var at = json.IndexOf(from, StringComparison.Ordinal);
        var read = RecipeReader.Read(string.Concat(json.AsSpan(0, at), to, json.AsSpan(at + from.Length)), RecipeOrigin.Factory);
        Assert.Null(read.Recipe);
        Assert.Contains(read.Errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Campo_opcional_nulo_conta_como_ausente()
    {
        var json = Minimal
            .Replace("\"template\": \"SELECT", "\"deriveFrom\": null, \"template\": \"SELECT", StringComparison.Ordinal)
            .Replace("\"deriveFrom\": \"spark-sql\"", "\"template\": null, \"deriveFrom\": \"spark-sql\"", StringComparison.Ordinal);
        Assert.Empty(RecipeReader.Read(json, RecipeOrigin.Factory).Errors);
    }

    /// <summary>Sem isso, a receita pessoal copiaria o marcador como se fosse código.</summary>
    [Theory]
    [InlineData("{{ tabela|sparkTable }}", false)]
    [InlineData("{{tabela}}", false)]
    [InlineData("{{tabela|spark_table}}", false)]
    [InlineData("{{tabela|sparkTable}", false)]
    [InlineData("{{!tabela|sparkTable}}", true)]
    [InlineData("{{ outra }}", true)]
    [InlineData("{{ config(materialized='table') }}", true)]
    public void Marcador_quase_certo_e_recusado_em_receita_pessoal(string text, bool isAccepted)
    {
        var json = OneVariant.Replace("{{tabela|sparkTable}}", "{{tabela|sparkTable}} " + text, StringComparison.Ordinal);
        var errors = RecipeReader.Read(json, RecipeOrigin.Personal).Errors;
        Assert.Equal(isAccepted, errors.Count == 0);
        Assert.All(errors, e => Assert.Contains("sairia como texto", e, StringComparison.Ordinal));
    }

    /// <summary>O Python consome a barra que o formato coloca para o SQL, e o valor escaparia das aspas.</summary>
    [Fact]
    public void Texto_de_Spark_SQL_nao_entra_em_um_modelo_em_Python()
    {
        const string Json = """
            { "schemaVersion": 1, "id": "x.y", "title": "X", "parameters": [ { "id": "t", "type": "text" } ],
              "variants": [ { "output": "python-sql", "targets": ["generic"], "template": "spark.sql(\"SELECT 1 WHERE c = {{t|sparkString}}\")" } ] }
            """;
        Assert.Contains("não serve para", Assert.Single(RecipeReader.Read(Json, RecipeOrigin.Personal).Errors), StringComparison.Ordinal);
        Assert.Empty(RecipeReader.Read(Json.Replace("python-sql", "spark-sql", StringComparison.Ordinal), RecipeOrigin.Personal).Errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{ \"schemaVersion\": 1, \"id\": \"a\", \"title\": \"b\", \"variants\": {} }")]
    [InlineData("{ \"schemaVersion\": 1, \"id\": \"a\", \"title\": \"b\", \"variants\": [1] }")]
    public void Json_danificado_ou_de_outro_formato_vira_erro(string json) =>
        Assert.NotEmpty(RecipeReader.Read(json, RecipeOrigin.Personal).Errors);

    [Fact]
    public void Formato_mais_novo_e_reconhecido_para_ser_preservado()
    {
        var read = RecipeReader.Read(Minimal.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal), RecipeOrigin.Personal);
        Assert.True(read.IsNewerVersion);
        Assert.Null(read.Recipe);
    }

    [Fact]
    public void Escrita_nunca_e_oferecida_no_endpoint_somente_leitura()
    {
        var json = OneVariant
            .Replace("\"read\"", "\"write\"", StringComparison.Ordinal)
            .Replace("\"output\": \"spark-sql\", \"targets\": [\"fabric.notebook\"], \"template\": \"SELECT 1 FROM {{tabela|sparkTable}}\"", "\"output\": \"tsql\", \"targets\": [\"fabric.endpoint\"], \"template\": \"DELETE {{tabela|tsqlTable}}\"", StringComparison.Ordinal);
        Assert.Contains(RecipeReader.Read(json, RecipeOrigin.Personal).Errors, e => e.Contains("somente leitura", StringComparison.Ordinal));
    }

    [Fact]
    public void Texto_livre_e_outra_linguagem_so_valem_em_receita_pessoal()
    {
        const string Json = """
            { "schemaVersion": 1, "id": "x.y", "title": "X", "effect": "read",
              "parameters": [ { "id": "a", "type": "text" } ],
              "variants": [ { "output": "text", "targets": ["generic"], "template": "{{a|plain}}" } ] }
            """;
        Assert.Empty(RecipeReader.Read(Json, RecipeOrigin.Personal).Errors);
        Assert.Equal(3, RecipeReader.Read(Json, RecipeOrigin.Factory).Errors.Count);
    }

    private static void AssertContains(JsonNode? expected, JsonNode? actual, string path)
    {
        switch (expected)
        {
            case JsonObject source:
                foreach (var (name, value) in source)
                {
                    AssertContains(value, actual?[name], $"{path}.{name}");
                }

                break;
            case JsonArray source:
                var items = Assert.IsType<JsonArray>(actual);
                Assert.True(source.Count == items.Count, $"{path}: {source.Count} itens viraram {items.Count}");
                for (var i = 0; i < source.Count; i++)
                {
                    AssertContains(source[i], items[i], $"{path}[{i}]");
                }

                break;
            default:
                Assert.True(actual is not null && expected!.GetValueKind() == actual.GetValueKind() && JsonNode.DeepEquals(expected, actual), $"{path} mudou ao gravar");
                break;
        }
    }
}
