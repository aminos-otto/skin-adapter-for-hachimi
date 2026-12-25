using System;
using System.Text.Json;
namespace SkinAdapter {
 public static class Util { public static JsonElement Parse(string text) { return JsonSerializer.Deserialize<JsonElement>(text); } }
}
