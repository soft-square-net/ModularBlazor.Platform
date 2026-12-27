using System.Text.Json;
using System.Text.Json.Nodes;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// Reads an OpenAPI document (the WebApi host's <c>/openapi/*.json</c>) and writes, for each operation, the JSON a request
/// body and each response would carry: the document's own example where it has one, else a sample built from the schema
/// (first enum value, a typical value per format, one item per array). No DOM, no network.
/// </summary>
public static class OpenApiExamples
{
  /// <summary>A response of an operation.</summary>
  public sealed record ResponseExample(string Status, string? Description, string? Json);

  /// <summary>One operation with its request body and responses; <c>Json</c> is null where the body is not JSON.</summary>
  public sealed record Operation(string Id, string Method, string Path, string? Summary, string Tag, string? RequestJson, IReadOnlyList<ResponseExample> Responses)
  {
    public bool HasPayload => RequestJson is not null || Responses.Any(r => r.Json is not null);
  }

  private const int MaxDepth = 6;
  private const int MaxProperties = 40;
  private static readonly string[] Methods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];
  private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

  /// <summary>The operations of a document, in the document's order.</summary>
  public static IReadOnlyList<Operation> Read(JsonElement document)
  {
    var list = new List<Operation>();
    if (document.ValueKind != JsonValueKind.Object || !document.TryGetProperty("paths", out var paths) || paths.ValueKind != JsonValueKind.Object)
      return list;

    foreach (var path in paths.EnumerateObject())
    {
      if (path.Value.ValueKind != JsonValueKind.Object) continue;
      foreach (var method in Methods)
      {
        if (!path.Value.TryGetProperty(method, out var op) || op.ValueKind != JsonValueKind.Object) continue;
        var tag = op.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array && tags.GetArrayLength() > 0
            ? tags[0].GetString() ?? "" : "";
        var request = op.TryGetProperty("requestBody", out var body) ? Content(Resolve(body, document), document) : null;
        var responses = new List<ResponseExample>();
        if (op.TryGetProperty("responses", out var map) && map.ValueKind == JsonValueKind.Object)
        {
          foreach (var response in map.EnumerateObject())
          {
            var r = Resolve(response.Value, document);
            responses.Add(new ResponseExample(response.Name, Text(r, "description"), Content(r, document)));
          }
        }
        list.Add(new Operation($"{method.ToUpperInvariant()} {path.Name}", method.ToUpperInvariant(), path.Name, Text(op, "summary") ?? Text(op, "operationId"), tag, request, responses));
      }
    }
    return list;
  }

  private static string? Text(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

  /// <summary>The example of a body or response object ("content" → a JSON media type), as indented JSON text.</summary>
  private static string? Content(JsonElement holder, JsonElement root)
  {
    if (holder.ValueKind != JsonValueKind.Object || !holder.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
      return null;
    JsonElement? media = null;
    foreach (var entry in content.EnumerateObject())
    {
      var type = entry.Name.Split(';')[0].Trim().ToLowerInvariant();
      if (type == "application/json" || type.EndsWith("+json", StringComparison.Ordinal) || type == "text/json") { media = entry.Value; break; }
    }
    if (media is not { } m || m.ValueKind != JsonValueKind.Object) return null;

    if (m.TryGetProperty("example", out var example)) return Write(JsonNode.Parse(example.GetRawText()));
    if (m.TryGetProperty("examples", out var examples) && examples.ValueKind == JsonValueKind.Object)
    {
      foreach (var named in examples.EnumerateObject())
      {
        var resolved = Resolve(named.Value, root);
        if (resolved.ValueKind == JsonValueKind.Object && resolved.TryGetProperty("value", out var value)) return Write(JsonNode.Parse(value.GetRawText()));
      }
    }
    return m.TryGetProperty("schema", out var schema) ? Write(Sample(schema, root, 0, [])) : null;
  }

  private static string Write(JsonNode? node) => node is null ? "null" : node.ToJsonString(Pretty);

  /// <summary>Follows a local <c>$ref</c> ("#/components/…"); anything else is returned as it is.</summary>
  private static JsonElement Resolve(JsonElement element, JsonElement root, int hops = 0)
  {
    while (hops++ < 16 && element.ValueKind == JsonValueKind.Object && element.TryGetProperty("$ref", out var r) && r.ValueKind == JsonValueKind.String
           && r.GetString() is { } pointer && pointer.StartsWith("#/", StringComparison.Ordinal))
    {
      var current = root;
      foreach (var part in pointer[2..].Split('/'))
      {
        var name = part.Replace("~1", "/").Replace("~0", "~").Replace("%20", " ");
        if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current)) return default;
      }
      element = current;
    }
    return element;
  }

  /// <summary>A sample value for a schema; <paramref name="seen"/> are the schemas being drawn, so a cycle ends.</summary>
  public static JsonNode? Sample(JsonElement schema, JsonElement root, int depth, HashSet<string> seen)
  {
    string? pointer = schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("$ref", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
    if (pointer is not null && !seen.Add(pointer)) return null; // a schema that contains itself
    try
    {
      schema = Resolve(schema, root);
      if (schema.ValueKind != JsonValueKind.Object || depth > MaxDepth) return null;

      if (schema.TryGetProperty("example", out var example)) return JsonNode.Parse(example.GetRawText());
      if (schema.TryGetProperty("examples", out var examples) && examples.ValueKind == JsonValueKind.Array && examples.GetArrayLength() > 0)
        return JsonNode.Parse(examples[0].GetRawText());
      if (schema.TryGetProperty("default", out var def) && def.ValueKind != JsonValueKind.Null) return JsonNode.Parse(def.GetRawText());
      if (schema.TryGetProperty("const", out var constant)) return JsonNode.Parse(constant.GetRawText());
      if (schema.TryGetProperty("enum", out var values) && values.ValueKind == JsonValueKind.Array && values.GetArrayLength() > 0)
        return JsonNode.Parse(values[0].GetRawText());

      if (schema.TryGetProperty("allOf", out var all) && all.ValueKind == JsonValueKind.Array)
      {
        var merged = new JsonObject();
        foreach (var part in all.EnumerateArray())
          if (Sample(part, root, depth + 1, seen) is JsonObject o) foreach (var p in o.ToList()) { o.Remove(p.Key); merged[p.Key] = p.Value; }
        if (merged.Count > 0 || !schema.TryGetProperty("properties", out _)) return merged;
      }
      foreach (var choice in new[] { "oneOf", "anyOf" })
      {
        if (!schema.TryGetProperty(choice, out var options) || options.ValueKind != JsonValueKind.Array) continue;
        foreach (var option in options.EnumerateArray())
          if (!(option.ValueKind == JsonValueKind.Object && option.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "null"))
            return Sample(option, root, depth + 1, seen);
      }

      var type = TypeOf(schema);
      if (type is null && schema.TryGetProperty("properties", out _)) type = "object";
      switch (type)
      {
        case "object":
          var result = new JsonObject();
          if (schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
            foreach (var prop in props.EnumerateObject().Take(MaxProperties))
              result[prop.Name] = Sample(prop.Value, root, depth + 1, seen);
          else if (schema.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.Object)
            result["key"] = Sample(extra, root, depth + 1, seen);
          return result;
        case "array":
          var items = new JsonArray();
          if (schema.TryGetProperty("items", out var item) && Sample(item, root, depth + 1, seen) is { } one) items.Add(one);
          return items;
        case "integer": return 0;
        case "number": return 0.0;
        case "boolean": return false;
        case "string": return ForFormat(Text(schema, "format"));
        default: return null;
      }
    }
    finally
    {
      if (pointer is not null) seen.Remove(pointer);
    }
  }

  /// <summary>The first non-null type of "type": "string" or ["string", "null"].</summary>
  private static string? TypeOf(JsonElement schema)
  {
    if (!schema.TryGetProperty("type", out var type)) return null;
    if (type.ValueKind == JsonValueKind.String) return type.GetString();
    if (type.ValueKind == JsonValueKind.Array)
      foreach (var t in type.EnumerateArray()) if (t.ValueKind == JsonValueKind.String && t.GetString() != "null") return t.GetString();
    return null;
  }

  private static JsonNode ForFormat(string? format) => format switch
  {
    "date-time" => "2026-01-01T09:30:00Z",
    "date" => "2026-01-01",
    "time" => "09:30:00",
    "uuid" => "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "email" => "name@example.com",
    "uri" or "url" => "https://example.com",
    "byte" => "AAECAw==",
    "binary" => "",
    _ => "string"
  };
}
