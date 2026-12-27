using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Services;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>The payload examples drawn from an OpenAPI document: given examples, schema samples, references and cycles.</summary>
public sealed class OpenApiExamplesTests
{
    private const string Document = """
        {
          "openapi": "3.1.0",
          "paths": {
            "/api/orders": {
              "get": {
                "tags": ["Orders"], "summary": "List orders",
                "responses": {
                  "200": { "description": "The orders", "content": { "application/json": { "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Order" } } } } },
                  "404": { "description": "None" }
                }
              },
              "post": {
                "tags": ["Orders"], "operationId": "Orders_Create",
                "requestBody": { "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Order" },
                    "example": { "customer": "اسم العميل", "total": 12.5 } } } },
                "responses": { "201": { "description": "Created", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Order" } } } } }
              }
            },
            "/api/files": {
              "post": { "requestBody": { "content": { "multipart/form-data": { "schema": { "type": "object" } } } }, "responses": { "204": { "description": "Done" } } }
            }
          },
          "components": { "schemas": {
            "Status": { "type": "string", "enum": ["Open", "Closed"] },
            "Order": { "type": "object", "properties": {
              "id": { "type": "string", "format": "uuid" },
              "placed": { "type": "string", "format": "date-time" },
              "count": { "type": "integer" },
              "note": { "type": ["string", "null"] },
              "status": { "$ref": "#/components/schemas/Status" },
              "lines": { "type": "array", "items": { "$ref": "#/components/schemas/Line" } },
              "parent": { "$ref": "#/components/schemas/Order" } } },
            "Line": { "type": "object", "properties": { "sku": { "type": "string", "example": "A-100" }, "tags": { "type": "object", "additionalProperties": { "type": "boolean" } } } }
          } }
        }
        """;

    private static IReadOnlyList<OpenApiExamples.Operation> Operations() => OpenApiExamples.Read(JsonDocument.Parse(Document).RootElement);

    [Fact]
    public void It_lists_the_operations_in_the_documents_order_with_their_tag_and_summary()
    {
        var operations = Operations();
        operations.Select(o => o.Id).ShouldBe(["GET /api/orders", "POST /api/orders", "POST /api/files"]);
        operations[0].Tag.ShouldBe("Orders");
        operations[0].Summary.ShouldBe("List orders");
        operations[1].Summary.ShouldBe("Orders_Create"); // no summary: the operation id
    }

    [Fact]
    public void A_given_example_is_used_as_it_is_with_Arabic_unescaped()
    {
        var create = Operations()[1];
        create.RequestJson.ShouldNotBeNull();
        create.RequestJson.ShouldContain("اسم العميل");
        JsonDocument.Parse(create.RequestJson).RootElement.GetProperty("total").GetDecimal().ShouldBe(12.5m);
    }

    [Fact]
    public void A_schema_sample_follows_references_formats_enums_and_additional_properties()
    {
        var list = Operations()[0].Responses.Single(r => r.Status == "200").Json;
        var order = JsonDocument.Parse(list!).RootElement[0];
        order.GetProperty("id").GetString().ShouldBe("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        order.GetProperty("placed").GetString().ShouldBe("2026-01-01T09:30:00Z");
        order.GetProperty("count").GetInt32().ShouldBe(0);
        order.GetProperty("note").GetString().ShouldBe("string"); // the first type that is not null
        order.GetProperty("status").GetString().ShouldBe("Open");
        var line = order.GetProperty("lines")[0];
        line.GetProperty("sku").GetString().ShouldBe("A-100");
        line.GetProperty("tags").GetProperty("key").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void A_schema_that_contains_itself_ends_instead_of_looping()
    {
        var created = Operations()[1].Responses.Single().Json;
        JsonDocument.Parse(created!).RootElement.GetProperty("parent").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Bodies_that_are_not_JSON_have_no_payload()
    {
        var upload = Operations()[2];
        upload.RequestJson.ShouldBeNull();
        upload.Responses.Single().Json.ShouldBeNull();
        upload.HasPayload.ShouldBeFalse();
        Operations()[0].Responses.Single(r => r.Status == "404").Json.ShouldBeNull();
    }

    [Fact]
    public void Anything_that_is_not_a_document_gives_nothing()
    {
        OpenApiExamples.Read(JsonDocument.Parse("[]").RootElement).ShouldBeEmpty();
        OpenApiExamples.Read(JsonDocument.Parse("""{"paths": 3}""").RootElement).ShouldBeEmpty();
        OpenApiExamples.Read(default).ShouldBeEmpty();
    }
}
