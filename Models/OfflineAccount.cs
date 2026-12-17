using System.Text.Json.Serialization;

namespace TorettoLauncher.Models;

public sealed class OfflineAccount
{
    public string Name { get; set; } = string.Empty;

    public string Uuid { get; set; } = string.Empty;

    [JsonIgnore]
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();

    [JsonIgnore]
    public string TypeLabel => "Sin conexión";
}
