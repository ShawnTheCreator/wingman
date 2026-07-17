using System.Text.Json.Serialization;

namespace Wingman.Models;

[JsonSerializable(typeof(ContextPayload))]
public partial class WingmanJsonContext : JsonSerializerContext
{
}
