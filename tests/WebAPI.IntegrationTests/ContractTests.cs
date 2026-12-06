using System.Net;
using System.Text.Json.Nodes;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests;

/// <summary>
/// Sözleşme testi: backend'in ürettiği OpenAPI, <c>contracts/openapi.json</c>'ı kapsamalıdır (⊇). Her
/// sözleşme yolu/metodu, operationId'si, yanıt kodu, içerik tipi ve şeması ($ref'ler çözülerek) üretilen
/// belgede karşılanır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ContractTests(ApiFactory factory)
{
    private static readonly string[] Methods = ["get", "post", "put", "patch", "delete"];

    [Fact]
    public async Task GeneratedOpenApi_CoversContract()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var generated = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        var contract = JsonNode
            .Parse(
                await File.ReadAllTextAsync(
                    Path.Combine(AppContext.BaseDirectory, "contracts", "openapi.json")
                )
            )!
            .AsObject();

        var problems = new List<string>();
        var contractPaths = contract["paths"]!.AsObject();
        contractPaths.Count.ShouldBeGreaterThan(0);
        foreach (var (path, contractPathItem) in contractPaths)
        {
            var generatedPathItem = generated["paths"]?[path];
            if (generatedPathItem is null)
            {
                problems.Add($"yol yok: {path}");
                continue;
            }

            foreach (var method in Methods.Where(m => contractPathItem![m] is not null))
            {
                CompareOperation(
                    $"{method.ToUpperInvariant()} {path}",
                    contract,
                    contractPathItem![method]!,
                    generated,
                    generatedPathItem[method],
                    problems
                );
            }
        }

        problems.ShouldBeEmpty();
    }

    private static void CompareOperation(
        string where,
        JsonObject contract,
        JsonNode contractOp,
        JsonObject generated,
        JsonNode? generatedOp,
        List<string> problems
    )
    {
        if (generatedOp is null)
        {
            problems.Add($"{where}: operasyon yok");
            return;
        }

        if (
            (string?)contractOp["operationId"] is { } operationId
            && (string?)generatedOp["operationId"] != operationId
        )
        {
            problems.Add(
                $"{where}: operationId '{(string?)generatedOp["operationId"]}' ≠ '{operationId}'"
            );
        }

        if (contractOp["requestBody"] is { } contractBody)
        {
            var generatedBody = Resolve(generated, generatedOp["requestBody"]);
            if (generatedBody is null)
            {
                problems.Add($"{where}: requestBody yok");
            }
            else
            {
                if (
                    (bool?)contractBody["required"] == true
                    && (bool?)generatedBody["required"] != true
                )
                {
                    problems.Add($"{where}: requestBody zorunlu değil");
                }

                CompareContent(
                    $"{where} requestBody",
                    contract,
                    contractBody["content"],
                    generated,
                    generatedBody["content"],
                    problems
                );
            }
        }

        foreach (var (status, contractResponse) in contractOp["responses"]!.AsObject())
        {
            var generatedResponse = Resolve(generated, generatedOp["responses"]?[status]);
            if (generatedResponse is null)
            {
                problems.Add($"{where}: {status} yanıtı yok");
                continue;
            }

            CompareContent(
                $"{where} {status}",
                contract,
                contractResponse!["content"],
                generated,
                generatedResponse["content"],
                problems
            );
        }

        if (contractOp["security"] is JsonArray contractSecurity)
        {
            foreach (
                var schemeName in contractSecurity.SelectMany(s =>
                    s!.AsObject().Select(kv => kv.Key)
                )
            )
            {
                var hasRequirement =
                    generatedOp["security"] is JsonArray security
                    && security.Any(s => s!.AsObject().ContainsKey(schemeName));
                if (!hasRequirement)
                {
                    problems.Add($"{where}: güvenlik gereksinimi '{schemeName}' yok");
                }

                var contractScheme = contract["components"]!["securitySchemes"]![schemeName]!;
                var generatedScheme = generated["components"]?["securitySchemes"]?[schemeName];
                if (
                    generatedScheme is null
                    || (string?)generatedScheme["type"] != (string?)contractScheme["type"]
                    || !string.Equals(
                        (string?)generatedScheme["scheme"],
                        (string?)contractScheme["scheme"],
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    problems.Add($"{where}: güvenlik şeması '{schemeName}' uyumsuz");
                }
            }
        }
    }

    private static void CompareContent(
        string where,
        JsonObject contract,
        JsonNode? contractContent,
        JsonObject generated,
        JsonNode? generatedContent,
        List<string> problems
    )
    {
        if (contractContent is null)
        {
            return;
        }

        foreach (var (mediaType, contractMedia) in contractContent.AsObject())
        {
            var generatedMedia = generatedContent?[mediaType];
            if (generatedMedia is null)
            {
                problems.Add($"{where}: içerik tipi '{mediaType}' yok");
                continue;
            }

            CompareSchema(
                $"{where} {mediaType}",
                contract,
                contractMedia!["schema"],
                generated,
                generatedMedia["schema"],
                required: true,
                problems
            );
        }
    }

    private static void CompareSchema(
        string where,
        JsonObject contract,
        JsonNode? contractSchemaNode,
        JsonObject generated,
        JsonNode? generatedSchemaNode,
        bool required,
        List<string> problems
    )
    {
        var contractSchema = Resolve(contract, contractSchemaNode);
        var generatedSchema = Resolve(generated, generatedSchemaNode);
        if (contractSchema is null)
        {
            return;
        }

        if (generatedSchema is null)
        {
            problems.Add($"{where}: şema yok");
            return;
        }

        var contractTypes = Types(contractSchema);
        var generatedTypes = Types(generatedSchema);
        if (!required)
        {
            // Zorunlu olmayan alan üretilen belgede null'a izin verebilir; null olan alan yanıtta yazılmaz.
            generatedTypes.Remove("null");
        }

        if (contractTypes.Count > 0 && !generatedTypes.SetEquals(contractTypes))
        {
            problems.Add(
                $"{where}: tip [{string.Join(",", generatedTypes)}] ≠ [{string.Join(",", contractTypes)}]"
            );
        }

        if (
            (string?)contractSchema["format"] is { } format
            && (string?)generatedSchema["format"] != format
        )
        {
            problems.Add($"{where}: format '{(string?)generatedSchema["format"]}' ≠ '{format}'");
        }

        if (contractSchema["enum"] is JsonArray contractEnum)
        {
            var expected = contractEnum
                .Select(e => e!.ToString())
                .ToHashSet(StringComparer.Ordinal);
            var actual = (generatedSchema["enum"] as JsonArray)
                ?.Select(e => e!.ToString())
                .ToHashSet(StringComparer.Ordinal)
                ?? [];
            if (!actual.SetEquals(expected))
            {
                problems.Add(
                    $"{where}: enum [{string.Join(",", actual)}] ≠ [{string.Join(",", expected)}]"
                );
            }
        }

        var generatedRequired = (generatedSchema["required"] as JsonArray)
            ?.Select(r => (string)r!)
            .ToHashSet(StringComparer.Ordinal)
            ?? [];
        var contractRequired = (contractSchema["required"] as JsonArray)
            ?.Select(r => (string)r!)
            .ToHashSet(StringComparer.Ordinal)
            ?? [];
        foreach (var name in contractRequired.Where(n => !generatedRequired.Contains(n)))
        {
            problems.Add($"{where}: '{name}' zorunlu değil");
        }

        if (contractSchema["properties"] is JsonObject contractProperties)
        {
            foreach (var (name, contractProperty) in contractProperties)
            {
                var generatedProperty = generatedSchema["properties"]?[name];
                if (generatedProperty is null)
                {
                    problems.Add($"{where}: '{name}' alanı yok");
                    continue;
                }

                CompareSchema(
                    $"{where}.{name}",
                    contract,
                    contractProperty,
                    generated,
                    generatedProperty,
                    contractRequired.Contains(name),
                    problems
                );
            }
        }
    }

    private static HashSet<string> Types(JsonNode schema) =>
        schema["type"] switch
        {
            JsonArray array => array.Select(t => (string)t!).ToHashSet(StringComparer.Ordinal),
            JsonValue value => [(string)value!],
            _ => [],
        };

    /// <summary>"#/components/…" $ref'lerini (iç içe) çözer.</summary>
    private static JsonNode? Resolve(JsonObject document, JsonNode? node)
    {
        for (
            var depth = 0;
            node is JsonObject obj && obj["$ref"] is JsonValue reference && depth < 16;
            depth++
        )
        {
            var pointer = ((string)reference!).TrimStart('#').Trim('/').Split('/');
            JsonNode? target = document;
            foreach (var segment in pointer)
            {
                target = target?[
                    segment
                        .Replace("~1", "/", StringComparison.Ordinal)
                        .Replace("~0", "~", StringComparison.Ordinal)
                ];
            }

            node = target;
        }

        return node;
    }
}
